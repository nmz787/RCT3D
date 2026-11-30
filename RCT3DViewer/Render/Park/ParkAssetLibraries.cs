using System;
using System.IO;
using RCT3D.Render.Paths;
using RCT3D.Render.Paths.Meshing;
using RCT3D.Render.Rides.Vehicle;
using RCT3D.Render.Scenery;
using RCT3D.Render.Terrain;

namespace RCT3D.Render.Park;

internal sealed record ParkAssetLibraries(
    TerrainMaterialLibrary Terrain, PathMaterialLibrary Paths,
    PathAccessoryAssetLibrary PathAccessories, TreeSceneryAssetLibrary Trees)
{
    // Load the same packaged materials and models for rendering and headless verification.
    public static ParkAssetLibraries Load(string openRCT2Path)
    {
        RideVehicleDefinitions.Initialize(openRCT2Path);
        string textureRoot = Path.Combine(AppContext.BaseDirectory, "Assets", "Textures");
        string missingTexture = Path.Combine(textureRoot, "missing.png");
        TerrainMaterialLibrary terrain = TerrainMaterialLibrary.Load(textureRoot, null, missingTexture);
        PathMaterialLibrary paths = PathMaterialLibrary.Load(textureRoot, missingTexture);
        string modelRoot = Path.Combine(AppContext.BaseDirectory, "Assets", "Models");
        return new ParkAssetLibraries(terrain, paths, PathAccessoryAssetLibrary.Load(modelRoot),
            TreeSceneryAssetLibrary.Load(modelRoot, Path.Combine(textureRoot, "tree")));
    }
}
