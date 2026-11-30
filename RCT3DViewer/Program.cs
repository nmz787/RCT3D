using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RCT3D.Configuration;
using RCT3D.Interop;
using RCT3D.Render;
using RCT3D.Render.Park;
using Serilog;
using Silk.NET.Maths;
using Silk.NET.Windowing;


// Headless checks run before the window and renderer are created.
if (args.Contains("--verify-managed")) return ManagedVerification.Run();
if (args.Contains("--verify-assets")) {
    var index = Array.IndexOf(args, "--verify-assets");
    return AssetVerification.Run(index + 1 < args.Length ? args[index + 1] : Environment.GetEnvironmentVariable("RCT3D_OPENRCT2_DATA")!);
}
if (args.Contains("--verify-park-snapshot")) {
    var index = Array.IndexOf(args, "--verify-park-snapshot");
    if (index + 1 >= args.Length) throw new ArgumentException("Pass the snapshot directory.");
    return ParkSnapshotVerification.Run(args[index + 1], index + 2 < args.Length ? args[index + 2] : Environment.GetEnvironmentVariable("RCT3D_OPENRCT2_DATA")!);
}

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console()
    .WriteTo.File("logs/log.txt", rollingInterval: RollingInterval.Day)
    .CreateLogger();

try {
    var configBuilder = new ConfigurationBuilder()
        .AddEnvironmentVariables("RCT3D_");

    var config = configBuilder.Build();
    var services = new ServiceCollection();

    services.AddLogging(options => options.AddSerilog());

    services.AddSingleton<IConfiguration>(config);
    services.AddSingleton<GraphicsOptionsStore>();
    services.AddSingleton<ControlsSettingsStore>();
    services.AddSingleton<GamePathSettingsStore>();
    services.AddSingleton<GamePathConfiguration>();
    services.AddSingleton<ViewerCommandQueue>();
    services.AddSingleton<ViewerUiController>();
    services.AddSingleton<MenuScreen>();
    services.AddSingleton<VulkanRenderResources>();
    services.AddSingleton<ViewerInputController>();
    services.AddSingleton<FrameCoordinator>();
    services.AddSingleton<ParkScreenFactory>();
    services.AddSingleton<Renderer>();

    services.AddSingleton(new ViewerStartupOptions(config["OPENRCT2_DLL"] ?? LibOpenRCT2.DefaultLibraryPath, config["PARK"]));

    services.AddSingleton<IWindow>(_ => {
        var options = WindowOptions.DefaultVulkan;
        options.Size = new Vector2D<int>(1280, 720);
        options.Title = "RCT3D Viewer";
        return Window.Create(options);
    });

    using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    
    var renderer = provider.GetRequiredService<Renderer>();
    if (int.TryParse(config["SMOKE_SECONDS"], out var seconds) && seconds > 0) {
        // Send the same queued exit command as the UI to exercise normal shutdown.
        var smokeClock = System.Diagnostics.Stopwatch.StartNew();
        var requestedExit = false;
        provider.GetRequiredService<IWindow>().Update += _ => {
            if (!requestedExit && smokeClock.Elapsed.TotalSeconds >= seconds) {
                requestedExit = true;
                provider.GetRequiredService<ViewerCommandQueue>().Exit();
            }
        };
    }
    renderer.Run();
    return 0;
}
catch (Exception ex) {
    Log.Fatal(ex, "Application terminated unexpectedly");
    return 1;
}
finally {
    Log.CloseAndFlush();
}
