using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using RCT3D.Interop.Models;
using RCT3D.Render;
using RCT3D.Render.Terrain;
using RCT3D.Simulation;

internal static class MovementProbe
{
    // Exercise terrain and path transitions with a small in-memory park.
    public static void CheckNavigation()
    {
        const float eyeHeight = 1.55f;
        var surfaces = Enumerable.Repeat(new RCTTileSurfaceData { BaseZ = 8 }, 12).ToArray();
        var entrances = new[] {
            new RCTRideEntranceData { TileX = 1, TileY = 1, BaseHeight = 8, ClearanceHeight = 16 }
        };
        var paths = new[] { new RCTTilePathData { TileX = 0, TileY = 1, BaseZ = 8 } };
        var navigation = new PathNavigation(paths, surfaces, 4, 3, entrances);
        if (navigation.TryPlaceOnTerrainBelow(new(4.5f, 100, 4.5f), eyeHeight, out _))
            throw new Exception("Terrain entry placed a guest inside an entrance");
        if (!navigation.TryPlaceOnTerrainBelow(new(1.5f, 100, 4.5f), eyeHeight, out var outside))
            throw new Exception("Could not place a guest outside an entrance");
        navigation.TryMove(outside, new(6, 0), eyeHeight, out var blocked);
        if (blocked.Position.X >= 2.881f) throw new Exception("Terrain walking passed through an entrance footprint");
        navigation.TrySnapToNearestPath(new(1.5f, 7.55f, 4.5f), 0.1f, eyeHeight, out var onPath);
        navigation.TryMove(onPath, new(6, 0), eyeHeight, out blocked);
        if (blocked.Position.X >= 2.881f) throw new Exception("Path walking passed through an entrance footprint");
        entrances[0].BaseHeight = 20;
        entrances[0].ClearanceHeight = 28;
        var elevated = new PathNavigation(Array.Empty<RCTTilePathData>(), surfaces, 4, 3, entrances);
        elevated.TryMove(outside, new(6, 0), eyeHeight, out var beneath);
        if (beneath.Position.X < 7f) throw new Exception("An elevated entrance blocked the terrain beneath it");
        var convert = typeof(PeepModeController).GetMethod("ToNativePosition", BindingFlags.NonPublic | BindingFlags.Static)!;
        var native = ((int X, int Y, int Z))convert.Invoke(null, new object[] { new Vector3(2.99f, 7.55f, 2.99f) })!;
        if (native.X != 31 || native.Y != 31) throw new Exception("Native rounding moved a guest onto a neighboring tile");
        Console.WriteLine("PASS: entrance footprint collision, vertical clearance, and native tile-boundary coordinates");
    }

    // Exercise real terrain moves and recovery after a rejected adapter request.
    public static int CheckNative()
    {
        string Required(string key) => Environment.GetEnvironmentVariable(key)
            ?? throw new Exception("Missing test environment variable " + key);
        using var simulation = new SimulationBridge(Required("RCT3D_TEST_LIBRARY"), Required("RCT3D_TEST_DATA"),
            Required("RCT3D_TEST_RCT2"), Required("RCT3D_TEST_RCT2"));
        var snapshot = simulation.LoadParkAsync(Required("RCT3D_TEST_PARK"), _ => { }).GetAwaiter().GetResult();
        var navigation = new PathNavigation(snapshot.PathData, snapshot.SurfaceData, snapshot.Width, snapshot.Height, snapshot.RideEntranceData);
        ushort? guest = null;
        int checkedSurfaces = 0, checkedSlopes = 0;
        for (int pass = 0; pass < 2; pass++)
        for (int tileY = 2; tileY < snapshot.Height - 2 && checkedSurfaces < (pass == 0 ? 64 : 128); tileY++)
        for (int tileX = 2; tileX < snapshot.Width - 2 && checkedSurfaces < (pass == 0 ? 64 : 128); tileX++)
        {
            var surface = snapshot.SurfaceData[tileY * snapshot.Width + tileX];
            if ((surface.SlopeFlags != 0) != (pass == 0)) continue;
            // Include different offsets on slopes, and terrain without any path in its tile.
            float u = (tileX % 3 + 1) * 0.25f, v = (tileY % 3 + 1) * 0.25f;
            var camera = new Vector3((tileX + u) * 3, 1000, (tileY + v) * 3);
            if (!navigation.TryPlaceOnTerrainBelow(camera, 1.55f, out var ground)) continue;
            int x = (int)MathF.Floor(ground.Position.X * (32f / 3f));
            int y = (int)MathF.Floor(ground.Position.Z * (32f / 3f));
            int z = (int)MathF.Round((ground.Position.Y - 1.55f) * (32f / 3f));
            if (!guest.HasValue) guest = simulation.CreatePeepAsync(x, y, z).GetAwaiter().GetResult();
            simulation.MovePeepAsync(guest.Value, x, y, z, 0).GetAwaiter().GetResult();
            if (simulation.Peep?.X != x || simulation.Peep.Y != y) throw new Exception("Native terrain movement did not reach its destination");
            checkedSurfaces++;
            if (surface.SlopeFlags != 0) checkedSlopes++;
        }
        if (!guest.HasValue || checkedSurfaces == 0) throw new Exception("No native terrain test positions were available");
        var accepted = simulation.Peep!;
        try
        {
            simulation.MovePeepAsync(guest.Value, -32, -32, 0, 0).GetAwaiter().GetResult();
            throw new Exception("An invalid native move was accepted");
        }
        catch (InvalidOperationException error) when (error.Message.Contains("outside")) { }
        if (simulation.SimulationFailure != null || simulation.Peep != accepted)
            throw new Exception("Rejected movement failed the simulation or changed the accepted guest position");
        simulation.MovePeepAsync(guest.Value, accepted.X, accepted.Y, accepted.Z, 1).GetAwaiter().GetResult();
        if (simulation.SimulationFailure != null) throw new Exception("Simulation did not recover after rejected movement");
        simulation.RemovePeep(guest.Value);
        Console.WriteLine($"PASS: actual native terrain guest creation and {checkedSurfaces} moves ({checkedSlopes} slopes); rejected move recovers without closing the park");
        return 0;
    }
}
