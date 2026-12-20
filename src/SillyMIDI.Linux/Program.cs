using Avalonia;
using SillyMIDI.Linux.Platform;
using SillyMIDI.Platform;

namespace SillyMIDI.Linux;

internal static class Program
{
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp()
    {
        App.ConfigurePlatformServices(new PlatformServices(
            PlatformName: "Linux",
            Paths: new LinuxPlatformPaths(),
            AudioPlayback: new LinuxAudioPlaybackService()));

        return AppBuilder.Configure<App>()
            .UseX11()
            .UseSkia()
            .UseHarfBuzz()
            .LogToTrace();
    }
}
