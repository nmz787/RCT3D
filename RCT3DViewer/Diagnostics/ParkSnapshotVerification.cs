using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using RCT3D.Interop.Models;
using RCT3D.Render;
using RCT3D.Render.Park;
using RCT3D.Render.Paths;
using RCT3D.Render.Paths.Meshing;
using RCT3D.Render.Rides.Entrances;
using RCT3D.Render.Rides.Tracks;
using RCT3D.Render.Rides.Vehicle;
using RCT3D.Render.Scenery;
using RCT3D.Render.Terrain;
using RCT3D.Simulation;
using Serilog;

internal static class ParkSnapshotVerification
{
    // Replay an exported park through the CPU mesh builders without loading a native park.
    public static int Run(string directory, string openRCT2Path)
    {
        try
        {
            using var logger = new LoggerConfiguration().MinimumLevel.Warning().WriteTo.Console().CreateLogger();
            Log.Logger = logger;
            using JsonDocument manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "snapshot.json")));
            JsonElement root = manifest.RootElement;
            if (root.GetProperty("abi_version").GetInt32() != 46) throw new InvalidDataException("Snapshot ABI must be 46.");
            int width = root.GetProperty("width").GetInt32(), height = root.GetProperty("height").GetInt32();
            if (width <= 0 || height <= 0 || width > 1024 || height > 1024) throw new InvalidDataException("Invalid snapshot dimensions.");
            ParkSnapshot snapshot = new ParkSnapshot(width, height,
                Read<RCTTileSurfaceData>("surface"), Read<RCTTilePathData>("path"),
                Read<RCTTreeSceneryData>("tree"), Read<RCTTrackElementData>("track"),
                Read<RCTRideEntranceData>("ride_entrance"), Read<RCTPaletteEntry>("palette"),
                Read<RCTTileObstacleData>("obstacle"));
            RCTVehicleData[] vehicles = Read<RCTVehicleData>("vehicle");
            Console.WriteLine($"Snapshot: {width} x {height}, {snapshot.TrackData.Length} track elements; source {root.GetProperty("park").GetString()}");
            ParkAssetLibraries assets = ParkAssetLibraries.Load(openRCT2Path);
            // Tracks and scenery obstacles populate the occupancy map used to build tunnels and terrain.
            var occupancy = new MapOccupancyMap(snapshot.SurfaceData, width, height);
            foreach (var obstacle in snapshot.ObstacleData) occupancy.AddObstacle(obstacle);
            Console.WriteLine("Building tracks and supports...");
            TrackMeshBuildData tracks = new TrackMeshBuilder().Build(snapshot.TrackData, snapshot.PathData,
                snapshot.RideEntranceData, snapshot.SurfaceData, occupancy, width, height, snapshot.PaletteData);
            CheckMesh(tracks.Tracks.Vertices, tracks.Tracks.Indices, v => v.Position, "tracks");
            CheckMesh(tracks.RideSupports.Vertices, tracks.RideSupports.Indices, v => v.Position, "ride supports");
            Console.WriteLine($"Tracks: {tracks.Tracks.Vertices.Length} vertices; supports: {tracks.RideSupports.Vertices.Length} vertices; {tracks.Centerlines.Length} centerline pieces");
            Console.WriteLine("Building tunnels, terrain, water, and paths...");
            var tunnels = new TunnelLayoutBuilder().Build(occupancy, -24f);
            var terrain = new TerrainMeshBuilder(assets.Terrain).Build(snapshot.SurfaceData, width, height, -24f, tunnels);
            CheckMesh(terrain.Terrain.Vertices, terrain.Terrain.Indices, v => v.Position, "terrain");
            var water = WaterMeshData.Combine(terrain.Water, tracks.Water);
            CheckMesh(water.Vertices, water.Indices, v => v.Position, "water");
            string textures = Path.Combine(AppContext.BaseDirectory, "Assets", "Textures");
            var pathMaterials = PathSurfaceMaterials.Load(textures, PathMeshBuilder.GetVisibleSurfaces(assets.Paths,
                snapshot.PathData, snapshot.SurfaceData, width, height));
            var paths = new PathMeshBuilder(assets.Paths, pathMaterials).Build(snapshot.PathData, snapshot.SurfaceData, occupancy, width, height);
            CheckMesh(paths.Vertices, paths.Indices, v => v.Position, "paths");
            CheckMesh(paths.Surfaces.Vertices, paths.Surfaces.Indices, v => v.Position, "path surfaces");
            CheckMesh(paths.Supports.Vertices, paths.Supports.Indices, v => v.Position, "path supports");
            CheckMesh(paths.Railings.Vertices, paths.Railings.Indices, v => v.Position, "path railings");
            _ = new PathNavigation(snapshot.PathData, snapshot.SurfaceData, width, height, snapshot.RideEntranceData);
            Console.WriteLine("Building scenery, entrances, and vehicle models...");
            var accessories = new PathAccessoryMeshBuilder(assets.PathAccessories).Build(snapshot.PathData, width, height);
            var trees = new TreeSceneryMeshBuilder(assets.Trees).Build(snapshot.TreeData, width, height);
            var entrances = new RideEntranceExitMeshBuilder(width, height).Build(snapshot.RideEntranceData, snapshot.TrackData);
            CheckMesh(entrances.Vertices, entrances.Indices, v => v.Position, "ride entrances");
            var entranceModels = new RideEntranceModelBuilder().Build(snapshot.RideEntranceData, width, height);
            var models = vehicles.Where(v => RideVehicleDefinitions.Resolve(v).ShouldRender(v))
                .Select(v => RideVehicleDefinitions.Resolve(v)).Distinct().Select(VehicleModel.Load).ToArray();
            Console.WriteLine($"PASS: complete CPU park mesh pipeline; terrain {terrain.Terrain.Vertices.Length} vertices, {trees.Length} vegetation batches, {accessories.Length} accessory batches, {entranceModels.Length} entrance batches, {models.Length} vehicle models");
            return 0;

            // Validate the record layout and checksum before interpreting the packed bytes.
            T[] Read<T>(string name) where T : unmanaged
            {
                byte[] bytes = File.ReadAllBytes(Path.Combine(directory, name + ".bin"));
                JsonElement record = root.GetProperty("records").GetProperty(name);
                int size = Marshal.SizeOf<T>();
                if (record.GetProperty("element_size").GetInt32() != size ||
                    record.GetProperty("count").GetInt64() * size != bytes.Length || bytes.Length % size != 0)
                    throw new InvalidDataException($"Snapshot {name} layout/count mismatch.");
                if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(record.GetProperty("sha256").GetString(), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Snapshot {name} hash mismatch.");
                return MemoryMarshal.Cast<byte, T>(bytes).ToArray();
            }
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    // Reject non-finite positions and indices that point outside this mesh.
    private static void CheckMesh<T>(T[] vertices, uint[] indices, Func<T, Vector3> getPosition, string name)
    {
        foreach (T vertex in vertices)
        {
            Vector3 p = getPosition(vertex);
            if (!float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z))
                throw new InvalidDataException($"Non-finite vertex in {name}.");
        }
        foreach (uint index in indices)
            if (index >= vertices.Length) throw new InvalidDataException($"Out-of-range index in {name}.");
    }
}
