using RCT3D.Configuration;

internal static class ControlsProbe
{
    // Save and load in separate invocations to check on-disk persistence.
    public static int Run(string mode)
    {
        var store = new ControlsSettingsStore();
        if (mode == "--save-controls") store.Save(new ControlsSettings(UseArrowKeys: true, ToggleMouseLook: true));
        else if (mode == "--load-controls") {
            if (!store.Load().UseArrowKeys || !store.Load().ToggleMouseLook) throw new Exception("Movement preference did not survive a new process.");
        }
        else throw new ArgumentException("Unknown probe: " + mode);
        Console.WriteLine("PASS: " + mode);
        return 0;
    }
}
