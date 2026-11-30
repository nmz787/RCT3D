using System;
using System.Collections.Generic;
using System.IO;
using RCT3D.Interop.Models;
using RCT3D.Render;
using RCT3D.Render.Park;
using RCT3D.Render.Paths.Meshing;
using RCT3D.Render.Rides.Vehicle;
using RCT3D.Render.Terrain;

internal static class AssetVerification
{
    // Exercise the same asset loaders as a park session without creating a renderer.
    public static int Run(string openRCT2Path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(openRCT2Path))
                throw new ArgumentException("Pass the OpenRCT2 data directory after --verify-assets or set RCT3D_OPENRCT2_DATA.");
            ParkAssetLibraries assets = ParkAssetLibraries.Load(Path.GetFullPath(openRCT2Path));
            string textureRoot = Path.Combine(AppContext.BaseDirectory, "Assets", "Textures");
            string modelRoot = Path.Combine(AppContext.BaseDirectory, "Assets", "Models");
            int vehicles = 0, accessories = 0, vegetation = 0;
            // Force lazy vehicle imports so missing models fail this check.
            foreach (var definition in RideVehicleDefinitions.AllDefinitions)
            {
                if (definition.Model == null) continue;
                VehicleModel model = VehicleModel.Load(definition);
                if (model.IsFallback) throw new InvalidDataException("Vehicle model used a fallback: " + definition.Model);
                vehicles++;
            }
            foreach (string directory in Directory.EnumerateDirectories(Path.Combine(modelRoot, "Path")))
            {
                uint hash = TerrainMaterialLibrary.HashObjectId(Path.GetFileName(directory));
                if (!assets.PathAccessories.TryGetModel(hash, out var definition))
                    throw new InvalidDataException("Missing path accessory definition: " + directory);
                assets.PathAccessories.LoadModel(definition);
                accessories++;
            }
            var loader = new SharpGltfModelLoader();
            loader.Load(Path.Combine(modelRoot, "Station", "Plain", "entrance.glb"));
            loader.Load(Path.Combine(modelRoot, "Station", "Plain", "exit.glb"));
            foreach (string image in Directory.EnumerateFiles(Path.Combine(textureRoot, "tree"), "*.png"))
            {
                string name = Path.GetFileNameWithoutExtension(image);
                if (name.EndsWith("_n", StringComparison.OrdinalIgnoreCase) || name.EndsWith("_s", StringComparison.OrdinalIgnoreCase)) continue;
                if (!assets.Trees.Vegetation.TryBuild(TerrainMaterialLibrary.HashObjectId(name), out _))
                    throw new InvalidDataException("Could not load vegetation atlas: " + name);
                vegetation++;
            }
            // Exercise every edge and corner mask for each packaged path surface.
            var paths = new List<RCTTilePathData>();
            foreach (string directory in Directory.EnumerateDirectories(Path.Combine(textureRoot, "path")))
            {
                uint hash = TerrainMaterialLibrary.HashObjectId(Path.GetFileName(directory));
                for (int edges = 0; edges < 16; edges++)
                    for (int corners = 0; corners < 16; corners++)
                        paths.Add(new RCTTilePathData { SurfaceIdHash = hash, Edges = (byte)edges, Corners = (byte)corners });
            }
            PathSurfaceMaterials pathSurfaces = PathSurfaceMaterials.Load(textureRoot, paths.ToArray());
            Console.WriteLine($"PASS: shared park asset initialization; {assets.Terrain.LayerCount} terrain layers, {assets.Paths.LayerCount} railing layers, {pathSurfaces.Arrays.Count} path arrays, {vehicles} vehicle models, {accessories} path accessory models, 2 station models, {vegetation} vegetation atlases");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }
}
