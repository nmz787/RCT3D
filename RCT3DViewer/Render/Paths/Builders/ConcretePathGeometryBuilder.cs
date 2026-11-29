using RCT3D.Interop.Models;
using RCT3D.Render.Paths.Meshing;
using RCT3D.Render.Rides.Tracks;
using RCT3D.Render.Terrain;
using System.Numerics;

namespace RCT3D.Render.Paths.Builders;

internal sealed class ConcretePathGeometryBuilder(PathMaterialLibrary materials) : PathTypeGeometryBuilder(materials)
{
    public const float SupportHalfWidth = 0.16f;
    private const float SupportBase_HalfWidth = 0.32f;
    private const float SupportBase_Height = 0.18f;

    private static readonly TrackRgba8 Railing_Color = new(123, 103, 75, 255);
    private static readonly TrackRgba8 Support_Color = new(163, 147, 127, 255);
    private static readonly TrackRgba8 SupportBase_Color = new(159, 175, 175, 255);


    protected override void AddRailingEdge(RCTTilePathData path, byte direction, Vector3 start, Vector3 end, float baseHeight, PathRailingMeshGeometry geometry)
    {
        geometry.Color = path.IsQueue ? QueueRailing_Color : Railing_Color;

        BuildRailingEdge(path, direction, start, end, baseHeight, 12, geometry);
    }

    protected override void AddSupports(RCTTilePathData path, RCTTileSurfaceData surface, PathRailingMeshGeometry geometry, PathSupportStationRegistry supportStations, float? supportBaseHeight)
    {
        var x = (path.TileX + 0.5f) * WorldUnits.TileSize;
        var z = (path.TileY + 0.5f) * WorldUnits.TileSize;

        var bottom = GetSurfaceHeight(surface, path.TileX, path.TileY, x, z);
        var top = GetPathHeight(path, x, z);

        if (top <= bottom + HeightEpsilon) return;

        geometry.Color = SupportBase_Color;

        var baseTop = MathF.Min(bottom + SupportBase_Height, top);
        AddBox(new Vector3(x, bottom, z), SupportBase_HalfWidth, baseTop, 0, geometry);

        geometry.Color = Support_Color;

        if (top > baseTop + HeightEpsilon)
            AddBox(new Vector3(x, baseTop, z), SupportHalfWidth, top, 0, geometry);
    }

    protected override void AddElevatedPlatformSlab(RCTTilePathData path, PathMeshGeometry geometry)
    {
        var material = Materials.GetRailingLayer(TerrainMaterialLibrary.HashObjectId("rct2.footpath_railings.wood"));

        BuildElevatedPlatformSlab(path, geometry, material);
    }
}
