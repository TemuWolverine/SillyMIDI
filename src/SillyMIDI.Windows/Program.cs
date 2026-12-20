using Avalonia;
using SillyMIDI.Platform;
using SillyMIDI.Windows.Platform;
using Velopack;

namespace SillyMIDI.Windows;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build().Run();

        var paths = new WindowsPlatformPaths();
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
            PlatformName: "Windows",
            Paths: new WindowsPlatformPaths(),
            AudioPlayback: new WindowsAudioPlaybackService(),
            Updates: new VelopackUpdateService(UpdateConstants.GitHubRepositoryUrl)));

        return AppBuilder.Configure<App>()
            .UseWin32()
            .UseSkia()
            .UseHarfBuzz()
            .LogToTrace();
    }
}
