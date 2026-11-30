using ImGuiNET;
using Microsoft.Extensions.Logging;
using NativeFileDialogSharp;
using RCT3D.Configuration;
using RCT3D.Interop.Models;
using System.Numerics;

namespace RCT3D.Render;

internal sealed class ViewerUiController
{
    private readonly ILogger logger;
    private readonly ViewerCommandQueue commands;
    private readonly ControlsSettingsStore controlsSettingsStore;
    private string? controlsSaveError;

    public bool UseArrowKeys { get; private set; }
    public bool ToggleMouseLook { get; private set; }
    public bool AltToStrafe { get; private set; }

    private string? _loadedParkPath;
    private string? _parkLoadError;
    private string? _loadingParkPath;
    private string _parkLoadStatus = string.Empty;
    private bool _isParkLoading;
    private bool _showSkyModal;
    private bool _showGraphicsOptions;
    private bool _showDebug;
    private bool _debugTrackPaths;
    private bool _showParkLoadError;
    private bool _useGameTime = false;
    private float _timeOfDayHours = 9.0f;
    private float _azimuthDegrees = 25.0f;
    private float _zenithDegrees = 18.0f;
    private float? _gameTimeOfDayHours;
    private float _displayedFps;
    private double _displayedFrameTimeMilliseconds;
    private double _fpsTextUpdateTimer = 0.5;
    private string _fpsText = string.Empty;
    private bool _wireframeEnabled;
    private bool _taaEnabled = false;
    private int _debugView;
    private float _fieldOfView = 45.0f;
    private float _lookAheadDistance;
    private float _sharpening = 0.5f;
    private float _mipBias = -1.0f;
    private float _ridesRenderDistance;
    private float _supportsRenderDistance;
    private float _sceneryRenderDistance;
    private bool _shadowMappingEnabled = true;
    private float _shadowRadius;// = ShadowRenderTargets.DefaultRadius;
    private uint _appliedShadowResolution;// = ShadowRenderTargets.DefaultResolution;
    private uint _selectedShadowResolution;// = ShadowRenderTargets.DefaultResolution;
    private string? _graphicsOptionsSaveError;
    private GraphicsOptionsSettings _appliedGraphicsOptions;// = GraphicsOptionsSettings.Defaults;
    private bool _editingGraphicsOptions;

    //public float TimeOfDayHours => _timeOfDayHours;
    public float EffectiveTimeOfDayHours => _useGameTime && _gameTimeOfDayHours is float gameTime
        ? gameTime : _timeOfDayHours;

    public float AzimuthDegrees => _azimuthDegrees;
    public float ZenithDegrees => _zenithDegrees;
    public bool WireframeEnabled => _wireframeEnabled;
    public bool TaaEnabled => _taaEnabled;
    public uint DebugView => (uint)_debugView;
    public bool DebugTrackPaths => _debugTrackPaths;
    public float LookAheadDistance => _lookAheadDistance;
    public float Sharpening => _sharpening;
    public float MipBias => _mipBias;
    public float RidesRenderDistance => _ridesRenderDistance;
    public float SupportsRenderDistance => _supportsRenderDistance;
    public float SceneryRenderDistance => _sceneryRenderDistance;
    public bool ShadowMappingEnabled => _appliedGraphicsOptions.ShadowMappingEnabled;
    public float ShadowRadius => _shadowRadius;
    public uint ShadowResolution => _appliedShadowResolution;
    //public string? LoadedParkPath => _loadedParkPath;
    //public bool HasParkLoadError => _parkLoadError is not null;
    public bool IsParkLoading => _isParkLoading;
    public GraphicsOptionsSettings AppliedGraphicsOptions => _appliedGraphicsOptions;

    private bool HasPendingGraphicsOptions => CaptureGraphicsOptions() != _appliedGraphicsOptions
                                              || _selectedShadowResolution != _appliedShadowResolution
                                              || _graphicsOptionsSaveError is not null;

    private static readonly string[] DebugViewOptions = {
        "None", "Albedo", "Geometry Normal", "Texture Normal", "Specular Roughness", "Specular Metalness", "Specular SSS", "Specular Emission"
    };

    private static readonly string[] ShadowResolutionOptions = { "512", "1024", "2048", "4096" };


    public ViewerUiController(
        ILogger<ViewerUiController> logger,
        GraphicsOptionsStore graphicsOptionsStore,
        ViewerCommandQueue commands,
        ControlsSettingsStore controlsSettingsStore)
    {
        this.logger = logger;
        this.commands = commands;
        this.controlsSettingsStore = controlsSettingsStore;
        var controls = controlsSettingsStore.Load();
        UseArrowKeys = controls.UseArrowKeys;
        ToggleMouseLook = controls.ToggleMouseLook;
        AltToStrafe = controls.AltToStrafe;

        var settings = graphicsOptionsStore.Load();

        _taaEnabled = settings.TaaEnabled;
        _debugView = settings.DebugView;
        _fieldOfView = settings.FieldOfView;
        _lookAheadDistance = settings.LookAheadDistance;
        _sharpening = settings.Sharpening;
        _mipBias = settings.MipBias;
        _ridesRenderDistance = settings.RidesRenderDistance;
        _supportsRenderDistance = settings.SupportsRenderDistance;
        _sceneryRenderDistance = settings.SceneryRenderDistance;
        _shadowMappingEnabled = settings.ShadowMappingEnabled;
        _shadowRadius = settings.ShadowRadius;
        _appliedShadowResolution = settings.ShadowResolution;
        _selectedShadowResolution = settings.ShadowResolution;
        _appliedGraphicsOptions = settings;
    }

    private void SetControls(bool useArrowKeys, bool toggleMouseLook, bool altToStrafe)
    {
        UseArrowKeys = useArrowKeys;
        ToggleMouseLook = toggleMouseLook;
        AltToStrafe = altToStrafe;
        // The in-session selection takes effect even if persisting it fails.
        try {
            controlsSettingsStore.Save(new ControlsSettings(useArrowKeys, toggleMouseLook, altToStrafe));
            controlsSaveError = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.LogError(error, "Could not save movement controls");
            controlsSaveError = "Controls changed, but could not be saved for next time.";
        }
    }

    private void BeginGraphicsOptionsEdit()
    {
        _selectedShadowResolution = _appliedShadowResolution;
        _editingGraphicsOptions = true;
    }

    private void CancelGraphicsOptionsEdit(Action<float> applyFieldOfView)
    {
        _taaEnabled = _appliedGraphicsOptions.TaaEnabled;
        _debugView = _appliedGraphicsOptions.DebugView;
        _fieldOfView = _appliedGraphicsOptions.FieldOfView;
        applyFieldOfView(_fieldOfView);
        _lookAheadDistance = _appliedGraphicsOptions.LookAheadDistance;
        _sharpening = _appliedGraphicsOptions.Sharpening;
        _mipBias = _appliedGraphicsOptions.MipBias;
        _ridesRenderDistance = _appliedGraphicsOptions.RidesRenderDistance;
        _supportsRenderDistance = _appliedGraphicsOptions.SupportsRenderDistance;
        _sceneryRenderDistance = _appliedGraphicsOptions.SceneryRenderDistance;
        _shadowMappingEnabled = _appliedGraphicsOptions.ShadowMappingEnabled;
        _shadowRadius = _appliedGraphicsOptions.ShadowRadius;
        _selectedShadowResolution = _appliedShadowResolution;
        _editingGraphicsOptions = false;
    }

    private void ApplyGraphicsOptions(Action<uint, float> applyShadowSettings, Action<float> applyFieldOfView,
        Action<GraphicsOptionsSettings> saveGraphicsOptions)
    {
        applyShadowSettings(_selectedShadowResolution, _shadowRadius);
        applyFieldOfView(_fieldOfView);

        _appliedShadowResolution = _selectedShadowResolution;
        _appliedGraphicsOptions = CaptureGraphicsOptions();
        _editingGraphicsOptions = false;

        try {
            saveGraphicsOptions(_appliedGraphicsOptions);
            _graphicsOptionsSaveError = null;
        }
        catch (Exception ex) {
            logger.LogError(ex, "Failed to save graphics options");
            _graphicsOptionsSaveError = ex.Message;
        }
    }

    private GraphicsOptionsSettings CaptureGraphicsOptions() => new() {
        TaaEnabled = _taaEnabled,
        DebugView = _debugView,
        FieldOfView = _fieldOfView,
        LookAheadDistance = _lookAheadDistance,
        Sharpening = _sharpening,
        MipBias = _mipBias,
        RidesRenderDistance = _ridesRenderDistance,
        SupportsRenderDistance = _supportsRenderDistance,
        SceneryRenderDistance = _sceneryRenderDistance,
        ShadowMappingEnabled = _shadowMappingEnabled,
        ShadowResolution = _selectedShadowResolution,
        ShadowRadius = _shadowRadius
    };

    public void ToggleDebug() => _showDebug = !_showDebug;

    public void CloseScreenWindows(Action<float> applyFieldOfView)
    {
        CancelGraphicsOptionsEdit(applyFieldOfView);
        _showGraphicsOptions = false;
        _showDebug = false;
        _showSkyModal = false;
        _gameTimeOfDayHours = null;
    }

    public void UnloadPark()
    {
        _loadedParkPath = null;
        _loadingParkPath = null;
        _isParkLoading = false;
        _parkLoadStatus = string.Empty;
    }

    public void BeginParkLoad(string parkPath)
    {
        _isParkLoading = true;
        _loadingParkPath = parkPath;
        _parkLoadStatus = "Loading park file...";
        _parkLoadError = null;
        _showParkLoadError = false;
    }

    public void SetParkLoadStatus(string status) => _parkLoadStatus = status;

    public void CompleteParkLoad(string parkPath)
    {
        _loadedParkPath = parkPath;
        _loadingParkPath = null;
        _isParkLoading = false;
        _parkLoadStatus = string.Empty;
    }

    public void ShowParkLoadError(string? message)
    {
        logger.LogError("Viewer operation failed: {Message}", message);

        _isParkLoading = false;
        _loadingParkPath = null;
        _parkLoadStatus = string.Empty;
        _parkLoadError = message;
        _showParkLoadError = true;
    }

    public void ClearParkAfterLoadFailure(string? message)
    {
        _loadedParkPath = null;
        ShowParkLoadError(message);
    }

    //public void ClearParkLoadError()
    //{
    //    _parkLoadError = null;
    //    _showParkLoadError = false;
    //}

    public void BuildFrameUi(double deltaTime, double activeFrameTimeMilliseconds, float? gameTimeOfDayHours, bool? isPaused, int cameraTileX, int cameraTileY,
        int visibleSections, int totalSections,
        VisibilityQueryMetrics cameraVisibility, ReadOnlySpan<VisibilityQueryMetrics> shadowVisibility,
        IReadOnlyList<RCTTrackElementData> cameraTileTrackElements, Action togglePause,
        bool peepModeEnabled, string? peepModeStatus, Action togglePeepMode, Action<uint, float> applyShadowSettings,
        Action<float> applyFieldOfView, Action<GraphicsOptionsSettings> saveGraphicsOptions, bool wireframeAvailable = true)
    {
        _gameTimeOfDayHours = gameTimeOfDayHours;
        var instantFps = deltaTime > 0.0 ? (float)(1.0 / deltaTime) : 0.0f;
        var smoothing = 1.0f - MathF.Exp(-Math.Max((float)deltaTime, 0.0f) * 5.0f);
        _displayedFps = _displayedFps <= 0.0f ? instantFps : float.Lerp(_displayedFps, instantFps, smoothing);
        if (activeFrameTimeMilliseconds > 0.0)
            _displayedFrameTimeMilliseconds = _displayedFrameTimeMilliseconds <= 0.0
                ? activeFrameTimeMilliseconds
                : _displayedFrameTimeMilliseconds + (activeFrameTimeMilliseconds - _displayedFrameTimeMilliseconds) * smoothing;

        _fpsTextUpdateTimer += Math.Max(deltaTime, 0.0);
        if (_fpsTextUpdateTimer >= 0.5) {
            _fpsTextUpdateTimer %= 0.5;
            _fpsText = $"FPS: {_displayedFps:0} | Frame: {_displayedFrameTimeMilliseconds:0.00} ms";
        }

        if (ImGui.BeginMainMenuBar()) {
            if (ImGui.BeginMenu("Park")) {
                if (ImGui.MenuItem("Load", string.Empty, false, !_isParkLoading))
                    OpenParkPicker(commands.LoadPark);
                if (ImGui.MenuItem("Pause", string.Empty, isPaused == true, isPaused.HasValue))
                    togglePause();
                if (ImGui.MenuItem("Return to Menu", string.Empty, false, !_isParkLoading))
                    commands.ReturnToMenu();
                if (ImGui.MenuItem("Exit"))
                    commands.Exit();
                ImGui.EndMenu();
            }

            if (ImGui.BeginMenu("View")) {
                if (ImGui.MenuItem("Wireframe", string.Empty, _wireframeEnabled, wireframeAvailable))
                    _wireframeEnabled = !_wireframeEnabled;
                if (ImGui.MenuItem("Peep Mode", "P", peepModeEnabled))
                    togglePeepMode();
                var graphicsOptionsWereOpen = _showGraphicsOptions;
                ImGui.MenuItem("Graphics Options", string.Empty, ref _showGraphicsOptions);
                if (!graphicsOptionsWereOpen && _showGraphicsOptions)
                    BeginGraphicsOptionsEdit();
                else if (graphicsOptionsWereOpen && !_showGraphicsOptions)
                    CancelGraphicsOptionsEdit(applyFieldOfView);
                ImGui.MenuItem("Debug", string.Empty, ref _showDebug);
                ImGui.MenuItem("Debug track paths", string.Empty, ref _debugTrackPaths);
                ImGui.EndMenu();
            }

            if (ImGui.BeginMenu("World")) {
                if (ImGui.MenuItem("Sky"))
                    _showSkyModal = true;
                ImGui.EndMenu();
            }

            if (ImGui.BeginMenu("Settings")) {
                if (ImGui.BeginMenu("Controls")) {
                    if (ImGui.MenuItem("WASD", string.Empty, !UseArrowKeys)) SetControls(false, ToggleMouseLook, AltToStrafe);
                    if (ImGui.MenuItem("Up / Down / Left / Right", string.Empty, UseArrowKeys)) SetControls(true, ToggleMouseLook, AltToStrafe);
                    ImGui.Separator();
                    if (ImGui.MenuItem("Right-click toggles mouse look", string.Empty, ToggleMouseLook))
                        SetControls(UseArrowKeys, !ToggleMouseLook, AltToStrafe);
                    if (ToggleMouseLook) ImGui.TextDisabled("Right-click again or press Esc to release.");
                    ImGui.Separator();
                    if (ImGui.MenuItem("Peep Mode: left/right turns, Alt strafes", string.Empty, AltToStrafe))
                        SetControls(UseArrowKeys, ToggleMouseLook, !AltToStrafe);
                    if (controlsSaveError is not null) ImGui.TextWrapped(controlsSaveError);
                    ImGui.EndMenu();
                }
                ImGui.EndMenu();
            }

            // Open the modal from the main-menu-bar window, not the nested World
            // menu window. Popup IDs are scoped to the current ImGui window.
            if (_showSkyModal) {
                ImGui.OpenPopup("Sky settings");
                _showSkyModal = false;
            }

            ImGui.PushStyleColor(ImGuiCol.ModalWindowDimBg, new Vector4(0.0f, 0.0f, 0.0f, 0.0f));
            var skyModalVisible = ImGui.BeginPopupModal("Sky settings", ImGuiWindowFlags.AlwaysAutoResize);
            ImGui.PopStyleColor();
            if (skyModalVisible) {
                ImGui.Checkbox("Use game time", ref _useGameTime);
                ImGui.BeginDisabled(_useGameTime);
                ImGui.SliderFloat("Time of day", ref _timeOfDayHours, 0.0f, 24.0f, "%.1f h");
                ImGui.EndDisabled();
                ImGui.SliderFloat("Azimuth", ref _azimuthDegrees, 0.0f, 360.0f, "%.0f°");
                ImGui.SliderFloat("Zenith", ref _zenithDegrees, 0.0f, 90.0f, "%.0f°");
                if (ImGui.Button("Close"))
                    ImGui.CloseCurrentPopup();
                ImGui.EndPopup();
            }

            ImGui.SetCursorPosX(Math.Max(ImGui.GetCursorPosX(), ImGui.GetWindowWidth() - ImGui.CalcTextSize(_fpsText).X - ImGui.GetStyle().WindowPadding.X));
            ImGui.TextUnformatted(_fpsText);
            ImGui.EndMainMenuBar();
        }

        if (_showDebug)
            DrawDebugOverlay(cameraTileX, cameraTileY, visibleSections, totalSections, cameraVisibility, shadowVisibility,
                cameraTileTrackElements);

        if (peepModeEnabled || peepModeStatus is not null)
            DrawPeepModeOverlay(peepModeEnabled, peepModeStatus);

        DrawCommonWindows(applyShadowSettings, applyFieldOfView, saveGraphicsOptions);
    }

    public void BuildMenuUi(Action showConfiguration,
        Action<uint, float> applyShadowSettings, Action<float> applyFieldOfView,
        Action<GraphicsOptionsSettings> saveGraphicsOptions)
    {
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.GetCenter(), ImGuiCond.Always, new Vector2(0.5f, 0.5f));
        if (ImGui.Begin("RCT3DViewer", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse)) {
            ImGui.BeginDisabled(_isParkLoading);
            if (ImGui.Button("Load Park", new Vector2(240.0f, 0.0f)))
                OpenParkPicker(commands.LoadPark);
            if (ImGui.Button("Graphics Options", new Vector2(240.0f, 0.0f))) {
                if (!_showGraphicsOptions)
                    BeginGraphicsOptionsEdit();
                _showGraphicsOptions = true;
            }
            if (ImGui.Button("Configuration", new Vector2(240.0f, 0.0f)))
                showConfiguration();
            ImGui.EndDisabled();
            if (ImGui.Button("Exit", new Vector2(240.0f, 0.0f)))
                commands.Exit();
        }
        ImGui.End();
        DrawCommonWindows(applyShadowSettings, applyFieldOfView, saveGraphicsOptions);
    }

    private void DrawCommonWindows(Action<uint, float> applyShadowSettings, Action<float> applyFieldOfView,
        Action<GraphicsOptionsSettings> saveGraphicsOptions)
    {
        if (_showParkLoadError) {
            var errorWindowVisible = ImGui.Begin("Viewer error", ref _showParkLoadError, ImGuiWindowFlags.AlwaysAutoResize);
            if (errorWindowVisible) {
                ImGui.TextWrapped(_parkLoadError ?? "The park could not be loaded.");
                if (ImGui.Button("OK"))
                    _showParkLoadError = false;
            }
            ImGui.End();
        }

        if (_showGraphicsOptions) {
            if (!_editingGraphicsOptions)
                BeginGraphicsOptionsEdit();
            var graphicsOptionsWereOpen = _showGraphicsOptions;
            var graphicsOptionsVisible = ImGui.Begin("Graphics Options", ref _showGraphicsOptions, ImGuiWindowFlags.AlwaysAutoResize);
            if (graphicsOptionsVisible) {
                ImGui.Checkbox("TAA", ref _taaEnabled);
                ImGui.Combo("Debug View", ref _debugView, DebugViewOptions, DebugViewOptions.Length);
                if (ImGui.SliderFloat("FOV", ref _fieldOfView, 30.0f, 120.0f, "%.0f°"))
                    applyFieldOfView(_fieldOfView);
                ImGui.SliderFloat("Look-Ahead Distance", ref _lookAheadDistance, 0.0f, 12.0f, "%.1f", ImGuiSliderFlags.AlwaysClamp);
                ImGui.SliderFloat("Sharpening", ref _sharpening, 0.0f, 1.0f, "%.2f");
                ImGui.SliderFloat("Mip Bias", ref _mipBias, -2.0f, 0.0f, "%.2f");
                ImGui.SeparatorText("Render Distance");
                ImGui.SliderFloat("Rides", ref _ridesRenderDistance, 0.0f, 400.0f, "%.1f", ImGuiSliderFlags.AlwaysClamp);
                ImGui.SliderFloat("Supports", ref _supportsRenderDistance, 0.0f, 400.0f, "%.1f", ImGuiSliderFlags.AlwaysClamp);
                ImGui.SliderFloat("Scenery", ref _sceneryRenderDistance, 0.0f, 400.0f, "%.1f", ImGuiSliderFlags.AlwaysClamp);
                ImGui.TextDisabled("World-space units; 0.0 = unlimited. Supports includes path supports.");
                ImGui.SeparatorText("Shadows");
                ImGui.Checkbox("Shadow Mapping", ref _shadowMappingEnabled);
                var shadowResolutionIndex = _selectedShadowResolution switch {
                    512 => 0,
                    1024 => 1,
                    2048 => 2,
                    4096 => 3,
                    _ => 2
                };
                if (ImGui.Combo("Resolution", ref shadowResolutionIndex, ShadowResolutionOptions, ShadowResolutionOptions.Length))
                    _selectedShadowResolution = (uint)(512 << shadowResolutionIndex);
                ImGui.SliderFloat("Radius", ref _shadowRadius, 16.0f, 512.0f, "%.0f");
                if (_graphicsOptionsSaveError is not null)
                    ImGui.TextWrapped($"Settings are active but could not be saved: {_graphicsOptionsSaveError}");
                ImGui.Separator();
                ImGui.BeginDisabled(!HasPendingGraphicsOptions);
                if (ImGui.Button("Apply"))
                    ApplyGraphicsOptions(applyShadowSettings, applyFieldOfView, saveGraphicsOptions);
                ImGui.EndDisabled();
                ImGui.SameLine();
                if (ImGui.Button("Cancel")) {
                    CancelGraphicsOptionsEdit(applyFieldOfView);
                    _showGraphicsOptions = false;
                }
            }
            ImGui.End();
            if (graphicsOptionsWereOpen && !_showGraphicsOptions)
                CancelGraphicsOptionsEdit(applyFieldOfView);
        }

        if (_isParkLoading)
            DrawParkLoadingPanel();
    }

    private void DrawPeepModeOverlay(bool enabled, string? status)
    {
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.WorkPos + new Vector2(10.0f, viewport.WorkSize.Y - 10.0f), ImGuiCond.Always, new Vector2(0.0f, 1.0f));
        ImGui.SetNextWindowBgAlpha(0.75f);

        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings
            | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.AlwaysAutoResize;
        if (ImGui.Begin("Peep Mode status", flags)) {
            if (status is not null)
                ImGui.TextWrapped(status);
            else if (enabled) {
                var keys = UseArrowKeys ? "Arrow keys" : "WASD";
                var movement = AltToStrafe ? "move/turn | Alt strafe" : "walk";
                ImGui.TextUnformatted($"Peep Mode | {keys} {movement} | Shift run | E ride | P exit");
            }
        }
        ImGui.End();
    }

    private static void DrawDebugOverlay(int tileX, int tileY, int visibleSections, int totalSections,
        VisibilityQueryMetrics cameraVisibility, ReadOnlySpan<VisibilityQueryMetrics> shadowVisibility,
        IReadOnlyList<RCTTrackElementData> trackElements)
    {
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.WorkPos + new Vector2(10.0f, 10.0f), ImGuiCond.Always);
        ImGui.SetNextWindowBgAlpha(0.75f);

        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings
            | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.AlwaysAutoResize;
        if (ImGui.Begin("Debug overlay", flags)) {
            ImGui.TextUnformatted($"Tile: {tileX}, {tileY}");
            ImGui.TextUnformatted($"Sections: {visibleSections} / {totalSections}");
            ImGui.TextUnformatted("Quadtree: parent / leaf AABB tests | planes | accepted / rejected subtrees");
            DrawVisibilityMetrics("Camera", cameraVisibility);
            for (var cascade = 0; cascade < shadowVisibility.Length; cascade++)
                DrawVisibilityMetrics($"Shadow {cascade + 1}", shadowVisibility[cascade]);
            if (trackElements.Count == 0) {
                ImGui.TextUnformatted("No ride track at this tile");
            }
            else {
                foreach (var track in trackElements) {
                    ImGui.TextUnformatted($"{track.Part} | sequence {track.Sequence}/{track.SequenceCount} | direction {track.Direction} | height {track.BaseHeight} | ride {track.RideId} ({track.RideType})");
                }
            }
        }
        ImGui.End();
    }

    private static void DrawVisibilityMetrics(string label, VisibilityQueryMetrics metrics) =>
        ImGui.TextUnformatted($"{label}: {metrics.NodeTests} / {metrics.LeafTests} | {metrics.PlaneTests} | {metrics.AcceptedSubtrees} / {metrics.RejectedSubtrees}");

    private void DrawParkLoadingPanel()
    {
        var viewport = ImGui.GetMainViewport();

        ImGui.SetNextWindowPos(viewport.GetCenter(), ImGuiCond.Always, new Vector2(0.5f, 0.5f));
        ImGui.SetNextWindowBgAlpha(0.94f);
        if (ImGui.Begin("Loading park", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoInputs)) {
            ImGui.TextUnformatted("Loading park");
            ImGui.Separator();
            ImGui.TextWrapped(_parkLoadStatus);
            if (_loadingParkPath is not null)
                ImGui.TextDisabled(Path.GetFileName(_loadingParkPath));
        }
        ImGui.End();
    }

    private void OpenParkPicker(Action<string> loadPark)
    {
        if (_isParkLoading) return;

        // Use the scenario directory from the launcher until a park has been opened.
        var defaultPath = _loadedParkPath is null
            ? Environment.GetEnvironmentVariable("RCT3D_PARK_DIRECTORY") ?? string.Empty
            : Path.GetDirectoryName(_loadedParkPath) ?? string.Empty;

        try {
            var result = Dialog.FileOpen("park,sv6,sc6,sv4,sc4,SC6,SV6,SC4,SV4", defaultPath);

            if (result.IsError) {
                ShowParkLoadError(result.ErrorMessage);
            }
            else if (result.IsOk) {
                loadPark(result.Path);
            }
        }
        catch (Exception ex) {
            ShowParkLoadError(ex.Message);
        }
    }
}
