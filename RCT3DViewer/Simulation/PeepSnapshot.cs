namespace RCT3D.Simulation;

public sealed record PeepSnapshot(
    ushort EntityId,
    int X,
    int Y,
    int Z,
    byte State,
    ushort RideId,
    byte StationIndex,
    byte TrainIndex,
    byte CarIndex,
    byte SeatIndex,
    ushort TrainHeadEntityId,
    ushort VehicleEntityId);
