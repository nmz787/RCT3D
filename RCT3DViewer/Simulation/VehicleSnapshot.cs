using RCT3D.Interop.Models;

namespace RCT3D.Simulation;

public sealed record VehicleSnapshot(
    long Timestamp, ReadOnlyMemory<RCTVehicleData> Vehicles, VehicleLookAheadSnapshot? LookAhead = null);

public sealed record VehicleLookAheadSnapshot(
    ushort EntityId, float NativeDistance, RCTVehiclePathSample Start, RCTVehiclePathSample End, float Amount);

public sealed record VehicleSnapshotPair(VehicleSnapshot? Previous, VehicleSnapshot Current);
