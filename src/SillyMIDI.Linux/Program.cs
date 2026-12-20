using Avalonia;
using SillyMIDI.Linux.Platform;
using SillyMIDI.Platform;
using Velopack;

namespace SillyMIDI.Linux;

internal static class Program
{
    public static void Main(string[] args)
    {
        VelopackApp.Build().Run();

        var paths = new LinuxPlatformPaths();
        using var singleInstance = SingleInstanceGuard.TryAcquire(paths.GetConfigDirectory());
        if (!singleInstance.IsPrimaryInstance)
        {
            singleInstance.SignalPrimaryInstance();
            return;
        }

        App.ConfigureSingleInstance(singleInstance);

        BuildAvaloniaApp()
            .StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        App.ConfigurePlatformServices(new PlatformServices(
            PlatformName: "Linux",
            Paths: new LinuxPlatformPaths(),
            AudioPlayback: new LinuxAudioPlaybackService(),
            Updates: new VelopackUpdateService(UpdateConstants.GitHubRepositoryUrl)));

        return AppBuilder.Configure<App>()
            .UseX11()
            .UseSkia()
            .UseHarfBuzz()
            .LogToTrace();
    }
}
