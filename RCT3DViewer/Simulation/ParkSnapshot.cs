using RCT3D.Interop.Models;

namespace RCT3D.Simulation;

public sealed record ParkSnapshot(
    int Width,
    int Height,
    RCTTileSurfaceData[] SurfaceData,
    RCTTilePathData[] PathData,
    RCTTreeSceneryData[] TreeData,
    RCTTrackElementData[] TrackData,
    RCTRideEntranceData[] RideEntranceData,
    RCTPaletteEntry[] PaletteData,
    RCTTileObstacleData[] ObstacleData);
