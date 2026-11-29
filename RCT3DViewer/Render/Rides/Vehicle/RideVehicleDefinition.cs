using RCT3D.Interop.Models;
using System.Numerics;

namespace RCT3D.Render.Rides.Vehicle;

internal class RideVehicleCarDefinition
{
    public string? Model { get; set; }

    public float ModelScale { get; set; } = 1.0f;

    /// <summary>
    /// The track-local Y offset to apply to the vehicle position.
    /// </summary>
    public float LocalOffset {get; set;} = 0.37f;

    /// <summary>
    /// The world Y offset to apply to vehicle positioning.
    /// </summary>
    public float WorldOffset {get; set;} = 0.0f;

    /// <summary>
    /// An array of vehicle-local seating offsets for the camera attachment point.
    /// </summary>
    public Vector3[] CameraOffsets {get; set;} = [Vector3.Zero];

    /// <summary>
    /// Full fallback cube dimensions in world units along local X (width), Y (height), and Z (length).
    /// </summary>
    public Vector3 Size { get; set; } = new(0.75f);

    public byte? PaintStyle { get; set; }

    public bool ShouldRender(in RCTVehicleData vehicle) =>
        PaintStyle is not { } style || vehicle.PaintStyle != style || vehicle.RotationFrameMask != 0;
}
