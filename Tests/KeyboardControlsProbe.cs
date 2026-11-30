using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using RCT3D;
using RCT3D.Interop.Models;
using RCT3D.Render;
using RCT3D.Render.Park;
using Silk.NET.Input;

internal static class KeyboardControlsProbe
{
    public static int Run()
    {
        foreach (bool arrows in new[] { false, true })
        {
            Key left = arrows ? Key.Left : Key.A, right = arrows ? Key.Right : Key.D;
            Check(arrows, false, new[] { right }, turn: false, strafe: 1);
            Check(arrows, true, new[] { right }, turn: true, strafe: 0);
            Check(arrows, true, new[] { left }, turn: true, strafe: 0, turnDirection: -1);
            Check(arrows, true, new[] { right, Key.AltLeft }, turn: false, strafe: 1);
            Check(arrows, true, new[] { left, Key.AltRight }, turn: false, strafe: -1);
            Check(arrows, true, new[] { arrows ? Key.D : Key.Right }, turn: false, strafe: 0);
            Check(arrows, true, new[] { right }, turn: false, strafe: 0, allowMovement: false);
        }
        var rideCamera = new FlightCamera();
        rideCamera.BeginRideCamera(false);
        rideCamera.PanHorizontally(1000);
        var limit = rideCamera.Front;
        rideCamera.PanHorizontally(10);
        if (Vector3.Distance(limit, rideCamera.Front) > 0.0001f) throw new Exception("Keyboard panning escaped the ride camera limits");
        Console.WriteLine("PASS: WASD and arrow-key turning, both Alt keys for strafing, legacy controls, menu capture, and ride camera limits");
        return 0;
    }

    // Drive the selected layout and modifiers through the real Peep Mode controller.
    private static void Check(bool arrows, bool enabled, Key[] keys, bool turn, int strafe, int turnDirection = 1, bool allowMovement = true)
    {
        var paths = new List<RCTTilePathData>();
        for (int y = 0; y < 3; y++) for (int x = 0; x < 3; x++)
            paths.Add(new RCTTilePathData { TileX = x, TileY = y, BaseZ = 8, Edges = 15 });
        var navigation = new PathNavigation(paths.ToArray());
        var scene = (ParkSceneController)RuntimeHelpers.GetUninitializedObject(typeof(ParkSceneController));
        Set(scene, "<Navigation>k__BackingField", navigation);
        var position = new Vector3(4.5f, 7.55f, 4.5f);
        var camera = new FlightCamera { Position = position, UseArrowKeys = arrows };
        var front = camera.Front;
        var peep = new PeepModeController(camera, scene) { AltToStrafe = enabled };
        Set(peep, "peepEntityId", (ushort)42);
        Set(peep, "pathPose", new PathPose(4, position));
        Set(peep, "lastNativePosition", position);
        Set(peep, "nativeMoveElapsed", -1000f); // This test checks input/navigation without issuing a native move.
        var keyboard = DispatchProxy.Create<IKeyboard, KeyboardStub>();
        ((KeyboardStub)(object)keyboard).Keys.UnionWith(keys);
        peep.Update(keyboard, 0.1f, allowMovement);
        bool turned = Vector3.Distance(front, camera.Front) > 0.001f;
        if (turned != turn || turn && Math.Sign(camera.Front.X) != turnDirection)
            throw new Exception("Peep camera did not turn in the expected direction");
        float lateral = camera.Position.X - position.X;
        if (strafe == 0 ? MathF.Abs(lateral) > 0.001f : Math.Sign(lateral) != strafe)
            throw new Exception("Peep strafing did not respect the Alt setting");
    }

    private static void Set(object target, string field, object value) => target.GetType()
        .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);
}

public class KeyboardStub : DispatchProxy
{
    public readonly HashSet<Key> Keys = new();
    protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name == "IsKeyPressed"
        ? Keys.Contains((Key)args![0]!)
        : method.ReturnType.IsValueType ? Activator.CreateInstance(method.ReturnType) : null;
}
