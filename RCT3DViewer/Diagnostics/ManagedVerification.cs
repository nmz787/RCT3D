using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using RCT3D.Interop.Models;

internal static class ManagedVerification
{
    // Catch ABI layout mismatches and JIT failures before opening the viewer.
    public static int Run()
    {
        try
        {
            Check<RCTTrackElementData>(36);
            Check<RCTPeepData>(26);
            Check<RCTTileSurfaceData>(20);
            Check<RCTTilePathData>(29);
            Check<RCTTreeSceneryData>(20);
            Check<RCTTileObstacleData>(10);
            Check<RCTVehicleData>(72);
            Check<RCTRideEntranceData>(19);
            Check<RCTPaletteEntry>(4);
            Check<RCTVehiclePathSample>(28);
            // Prepare methods that have a body and require no generic type arguments.
            int prepared = 0;
            Type[] types = Assembly.GetExecutingAssembly().GetTypes();
            foreach (var type in types)
            {
                if (type.ContainsGenericParameters) continue;
                foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    if (method.IsAbstract || method.ContainsGenericParameters || method.GetMethodBody() == null) continue;
                    RuntimeHelpers.PrepareMethod(method.MethodHandle);
                    prepared++;
                }
            }
            Console.WriteLine($"PASS: {types.Length} managed types, {prepared} JIT-compiled methods, and all 10 adapter structure layouts");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
    private static void Check<T>(int expected) where T : struct
    {
        int actual = Marshal.SizeOf<T>();
        if (actual != expected) throw new InvalidOperationException($"{typeof(T).Name}: {actual} bytes, expected {expected}");
    }
}
