using Silk.NET.Input;
using System.Numerics;
using System;
using System.Linq;
using Silk.NET.Windowing;

namespace RCT3D.Render.Park;

internal sealed class ParkInputController : IDisposable
{
    private readonly IInputContext input;
    private readonly FlightCamera camera;
    private readonly PeepModeController peepMode;
    private readonly ImGuiVulkanRenderer imgui;
    private readonly Action togglePause;
    private readonly Action toggleDebug;

    private bool f9WasPressed;
    private bool f3WasPressed;
    private bool pWasPressed;
    private bool eWasPressed;
    private bool fWasPressed;
    private bool waitForRelease = true;
    private readonly IWindow window;
    private bool windowFocused = true;
    private bool toggleMouseLook;
    private bool mouseLookLatched;


    public ParkInputController(IInputContext input, FlightCamera camera, PeepModeController peepMode,
        ImGuiVulkanRenderer imgui, Action togglePause, Action toggleDebug, IWindow window)
    {
        this.input = input;
        this.camera = camera;
        this.peepMode = peepMode;
        this.imgui = imgui;
        this.togglePause = togglePause;
        this.toggleDebug = toggleDebug;
        this.window = window;
        window.FocusChanged += OnFocusChanged;

        foreach (var mouse in input.Mice) {
            mouse.MouseDown += OnMouseDown;
            mouse.MouseUp += OnMouseUp;
            mouse.MouseMove += OnMouseMove;
            mouse.Scroll += OnScroll;
        }
    }

    private void OnMouseMove(IMouse mouse, Vector2 position)
    {
        if (UpdateMouseCapture(mouse)) camera.HandleMouse(position);
    }

    private void OnScroll(IMouse mouse, ScrollWheel scroll)
    {
        if (CanCaptureMouse)
            camera.HandleScroll(scroll.Y);
    }

    public void Update(double deltaTime)
    {
        if (input.Keyboards.Count == 0) return;

        var keyboard = input.Keyboards[0];
        var f9 = keyboard.IsKeyPressed(Key.F9);
        var f3 = keyboard.IsKeyPressed(Key.F3);
        var p = keyboard.IsKeyPressed(Key.P);
        var e = keyboard.IsKeyPressed(Key.E);
        var f = keyboard.IsKeyPressed(Key.F);
        var escape = keyboard.IsKeyPressed(Key.Escape);
        if (escape) {
            ReleaseMouseLook();
            waitForRelease = true;
        }

        if (waitForRelease)
            waitForRelease = f9 || f3 || p || e || f || escape || MovementKeys.For(camera.UseArrowKeys).AnyPressed(keyboard)
                || keyboard.IsKeyPressed(Key.Space) || keyboard.IsKeyPressed(Key.ControlLeft)
                || input.Mice.Any(mouse => mouse.IsButtonPressed(MouseButton.Right));

        // Release the cursor even without motion when ImGui claims input or the window loses focus.
        if (imgui.WantCaptureMouse || !windowFocused) ReleaseMouseLook();
        foreach (var mouse in input.Mice) UpdateMouseCapture(mouse);
        var allowMovement = !waitForRelease && windowFocused && !imgui.WantCaptureKeyboard;
        if (allowMovement) {
            if (f9 && !f9WasPressed) togglePause();
            if (f3 && !f3WasPressed) toggleDebug();
            if (p && !pWasPressed) peepMode.Toggle();
            if (e && !eWasPressed) peepMode.Interact();
            // Switch viewpoints once per key press.
            if (f && !fWasPressed) peepMode.ToggleFrontCarCamera();
        }

        f9WasPressed = f9;
        f3WasPressed = f3;
        pWasPressed = p;
        eWasPressed = e;
        fWasPressed = f;

        peepMode.Update(keyboard, (float)deltaTime, allowMovement);
        if (allowMovement && !peepMode.IsEnabled && !peepMode.IsEntering)
            camera.HandleKeyboard(keyboard, (float)deltaTime);
    }

    public void Dispose()
    {
        window.FocusChanged -= OnFocusChanged;
        ReleaseMouseLook();
        foreach (var mouse in input.Mice) {
            mouse.MouseDown -= OnMouseDown;
            mouse.MouseUp -= OnMouseUp;
            mouse.MouseMove -= OnMouseMove;
            mouse.Scroll -= OnScroll;
        }

        camera.ResetMouseTracking();
    }

    public bool ToggleMouseLook
    {
        get => toggleMouseLook;
        set
        {
            if (toggleMouseLook == value)
                return;
            toggleMouseLook = value;
            ReleaseMouseLook();
        }
    }

    // Change the latch on a fresh right click while the park owns mouse input.
    private void OnMouseDown(IMouse mouse, MouseButton button)
    {
        if (button == MouseButton.Right)
        {
            camera.ResetMouseTracking();
            if (toggleMouseLook && CanCaptureMouse)
                mouseLookLatched = !mouseLookLatched;
            UpdateMouseCapture(mouse);
        }
    }

    // Refresh capture on release so hold mode ends without waiting for motion.
    private void OnMouseUp(IMouse mouse, MouseButton button)
    {
        if (button != MouseButton.Right)
            return;
        if (!toggleMouseLook)
            camera.ResetMouseTracking();
        UpdateMouseCapture(mouse);
    }

    private bool CanCaptureMouse => !waitForRelease && windowFocused && !imgui.WantCaptureMouse;

    private bool UpdateMouseCapture(IMouse mouse)
    {
        // Cursor access requires a live native window.
        if (!window.IsInitialized || window.IsClosing) return false;
        bool active = CanCaptureMouse && (toggleMouseLook ? mouseLookLatched : mouse.IsButtonPressed(MouseButton.Right));
        CursorMode mode = active ? CursorMode.Raw : CursorMode.Normal;
        if (mouse.Cursor.CursorMode != mode)
        {
            // Changing cursor mode can change the coordinate stream.
            camera.ResetMouseTracking();
            mouse.Cursor.CursorMode = mode;
        }

        return active;
    }

    // Clear the latch and restore normal cursor behavior when leaving mouse look.
    private void ReleaseMouseLook()
    {
        mouseLookLatched = false;
        if (window.IsInitialized && !window.IsClosing)
            foreach (IMouse mouse in input.Mice) mouse.Cursor.CursorMode = CursorMode.Normal;
        camera.ResetMouseTracking();
    }

    // Require inputs to be released before accepting them again after focus loss.
    private void OnFocusChanged(bool focused)
    {
        windowFocused = focused;
        if (!focused)
        {
            ReleaseMouseLook();
            waitForRelease = true;
        }
    }
}
