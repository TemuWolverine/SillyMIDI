using Avalonia;
using SillyMIDI.Platform;
using SillyMIDI.Windows.Platform;

namespace SillyMIDI.Windows;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp()
    {
        App.ConfigurePlatformServices(new PlatformServices(
            PlatformName: "Windows",
            Paths: new WindowsPlatformPaths(),
            AudioPlayback: new WindowsAudioPlaybackService()));

        return AppBuilder.Configure<App>()
            .UseWin32()
            .UseSkia()
            .UseHarfBuzz()
            .LogToTrace();
    }
}
