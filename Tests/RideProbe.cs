using RCT3D.Interop;
using RCT3D.Interop.Models;
using RCT3D.Simulation;

internal static class RideProbe
{
    // Verify native control from queue entry through riding, exit, and manual movement.
    public static int Run()
    {
        string Required(string key) => Environment.GetEnvironmentVariable(key)
            ?? throw new Exception("Set " + key);
        var rct2 = Required("RCT3D_TEST_RCT2");
        using var native = new LibOpenRCT2(Required("RCT3D_TEST_LIBRARY"), Required("RCT3D_TEST_DATA"), rct2, rct2);
        native.LoadPark(Required("RCT3D_TEST_PARK"));
        if (native.GetPauseState()) native.TogglePause();
        var entrances = new RCTRideEntranceData[checked((int)native.GetRideEntranceCount())];
        native.CopyRideEntranceData(entrances);
        ushort? guest = null;
        int[] dx = [-1, 0, 1, 0], dy = [0, 1, 0, -1];
        foreach (var entrance in entrances.Where(e => e.EntranceType == RCTRideEntranceType.Entrance)) {
            var direction = entrance.Direction & 3;
            // Start the guest just outside the chosen station entrance.
            var x = entrance.TileX * 32 + 16 - dx[direction] * 20;
            var y = entrance.TileY * 32 + 16 - dy[direction] * 20;
            guest = native.CreatePeep(x, y, entrance.BaseHeight * 8);
            try {
                native.EnterRide(guest.Value, entrance.RideId, entrance.StationIndex);
                break;
            }
            catch (InvalidOperationException) {
                native.RemovePeep(guest.Value);
                guest = null;
            }
        }
        if (guest is null) throw new Exception("No open ride entrance was available");
        var boarded = false;
        byte previousState = byte.MaxValue;
        for (var tick = 0; tick < 16000; ++tick) {
            native.AdvanceSimulation();
            var peep = native.GetPeepData(guest.Value);
            if (peep.State != previousState) {
                Console.WriteLine($"Ride tick {tick}: state {peep.State}, ride {peep.RideId}, car {peep.VehicleEntityId}, head {peep.TrainHeadEntityId}");
                previousState = peep.State;
            }
            if (peep.State == (byte)NativePeepState.OnRide) {
                if (peep.VehicleEntityId == ushort.MaxValue || peep.TrainHeadEntityId == ushort.MaxValue)
                    throw new Exception("On-ride guest lacks car and front-car identifiers");
                boarded = true;
            }
            // Verify manual control once the guest has boarded and returned to walking.
            if (boarded && peep.State == (byte)NativePeepState.Walking) {
                native.TakeControlPeep(guest.Value, peep.X, peep.Y, peep.Z, 0);
                native.MovePeep(guest.Value, peep.X, peep.Y, peep.Z, 1);
                native.RemovePeep(guest.Value);
                Console.WriteLine("PASS: native queue, boarding, assigned/front-car identifiers, complete ride exit and control recovery");
                return 0;
            }
        }
        throw new Exception("Guest did not complete a queue/ride/exit cycle");
    }
}
