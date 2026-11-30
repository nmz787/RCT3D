using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ImGuiNET;
using RCT3D;
using Silk.NET.Input;
using Silk.NET.Windowing;

internal static class MouseLookProbe
{
    // Drive the real controller and ImGui capture state with synthetic window and input events.
    public static int Run()
    {
        var native = NativeLibrary.Load(Environment.GetEnvironmentVariable("RCT3D_TEST_IMGUI") ?? throw new Exception("Set RCT3D_TEST_IMGUI"));
        NativeLibrary.SetDllImportResolver(typeof(ImGui).Assembly, (_, _, _) => native);
        ImGui.CreateContext();
        var io = ImGui.GetIO();
        unsafe { io.NativePtr->IniFilename = null; } io.WantCaptureMouse = false; io.WantCaptureKeyboard = false;
        var pressed = new HashSet<Key>(); bool right = false; CursorMode mode = CursorMode.Normal;
        var keyboard = MouseInputStub.Make<IKeyboard>((name, args) => name == "IsKeyPressed" ? pressed.Contains((Key)args[0]!) : null);
        var cursor = MouseInputStub.Make<ICursor>((name, args) => {
         if (name == "get_CursorMode") return mode;
         if (name == "set_CursorMode") { mode = (CursorMode)args[0]!; return null; }
         return null;
        });
        var mouse = MouseInputStub.Make<IMouse>((name, args) => name == "get_Cursor" ? cursor
         : name == "IsButtonPressed" ? (bool)(right && (MouseButton)args[0]! == MouseButton.Right) : null);
        var input = MouseInputStub.Make<IInputContext>((name, args) => name == "get_Mice" ? new IMouse[] { mouse }
         : name == "get_Keyboards" ? new IKeyboard[] { keyboard } : null);
        var window = MouseInputStub.Make<IWindow>((name, _) => name == "get_IsInitialized" ? true : null);
        var assembly = typeof(FlightCamera).Assembly;
        var camera = new FlightCamera();
        var peepType = assembly.GetType("RCT3D.Render.PeepModeController")!;
        var peep = Activator.CreateInstance(peepType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
         null, new object?[] { camera, null }, null)!;
        var imgui = RuntimeHelpers.GetUninitializedObject(assembly.GetType("RCT3D.Render.ImGuiVulkanRenderer")!);
        var inputType = assembly.GetType("RCT3D.Render.Park.ParkInputController")!;
        var controller = Activator.CreateInstance(inputType, new object[] { input, camera, peep, imgui, (Action)(() => {}), (Action)(() => {}), window })!;
        var update = inputType.GetMethod("Update")!;
        void Step() => update.Invoke(controller, new object[] { 1d / 60 });
        void Down() { right = true; ((MouseInputStub)(object)mouse).Emit("MouseDown", mouse, MouseButton.Right); }
        void Up() { right = false; ((MouseInputStub)(object)mouse).Emit("MouseUp", mouse, MouseButton.Right); }
        void Click() { Down(); Up(); }
        void Move(float x) => ((MouseInputStub)(object)mouse).Emit("MouseMove", mouse, new Vector2(x, 100));
        void Expect(bool condition, string message) { if (!condition) throw new Exception(message); }
        void Toggle(bool enabled) => inputType.GetProperty("ToggleMouseLook")!.SetValue(controller, enabled);

        Step(); Down(); Move(100); Move(130);
        Expect(mode == CursorMode.Raw, "Hold mode did not capture the mouse");
        Up(); Expect(mode == CursorMode.Normal, "Hold mode did not release immediately on mouse-up");
        var savedFront = camera.Front; Move(200);
        Expect(camera.Front == savedFront, "Hold mode rotated after releasing the button");
        Toggle(true); Click();
        Expect(mode == CursorMode.Raw, "Toggle mode did not stay captured after mouse-up");
        Move(300); Move(330);
        Expect(camera.Front != savedFront, "Toggle mode did not rotate with the button released");
        Click(); Expect(mode == CursorMode.Normal, "Second click did not release the cursor");
        Click(); pressed.Add(Key.Escape); Step();
        Expect(mode == CursorMode.Normal, "Escape did not release the cursor");
        pressed.Clear(); Step(); Expect(mode == CursorMode.Normal, "Mouse look relatched after Escape");
        Click(); ((MouseInputStub)(object)window).Emit("FocusChanged", false);
        Expect(mode == CursorMode.Normal, "Focus loss did not release mouse look");
        ((MouseInputStub)(object)window).Emit("FocusChanged", true); Step();
        Expect(mode == CursorMode.Normal, "Mouse look relatched on focus gain");
        Click(); io.WantCaptureMouse = true; Step();
        Expect(mode == CursorMode.Normal, "Menu capture did not release mouse look");
        Click(); io.WantCaptureMouse = false; Step();
        Expect(mode == CursorMode.Normal, "Clicking a menu toggled mouse look");
        Click(); Toggle(false); Expect(mode == CursorMode.Normal, "Changing settings did not release mouse look");
        Toggle(true); Click(); ((IDisposable)controller).Dispose();
        Expect(mode == CursorMode.Normal, "Disposal did not release mouse look");
        ImGui.DestroyContext();
        Console.WriteLine("PASS: hold/release, click toggle, camera rotation, Escape, focus loss, menu capture, setting changes, and disposal");

        return 0;
    }
}

public class MouseInputStub : DispatchProxy
{
 public Func<string, object?[], object?> Handler = null!;
 private readonly Dictionary<string, Delegate?> events = new();
 public static T Make<T>(Func<string, object?[], object?> handler) where T : class {
  var proxy = Create<T, MouseInputStub>(); ((MouseInputStub)(object)proxy).Handler = handler; return proxy;
 }
 public void Emit(string name, params object?[] args) { if (events.TryGetValue(name, out var callback)) callback?.DynamicInvoke(args); }
 protected override object? Invoke(MethodInfo? method, object?[]? args) {
  var name = method!.Name; args ??= Array.Empty<object?>();
  if (name.StartsWith("add_")) { var key = name.Substring(4); events.TryGetValue(key, out var previous); events[key] = Delegate.Combine(previous, (Delegate?)args[0]); return null; }
  if (name.StartsWith("remove_")) { var key = name.Substring(7); events.TryGetValue(key, out var previous); events[key] = Delegate.Remove(previous, (Delegate?)args[0]); return null; }
  var result = Handler(name, args);
  return result ?? (method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : null);
 }
}
