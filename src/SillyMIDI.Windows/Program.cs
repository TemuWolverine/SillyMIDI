using Avalonia;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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

        var paths = new DefaultPlatformPaths();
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
        App.ConfigureHostServices(services =>
        {
            services.AddSingleton<IPlatformPaths>(_ => new DefaultPlatformPaths());
            services.AddSingleton<IAudioPlaybackService>(sp => new WindowsAudioPlaybackService(sp.GetRequiredService<ILoggerFactory>()));
            services.AddSingleton<IUpdateService>(sp => new VelopackUpdateService(
                UpdateConstants.GitHubRepositoryUrl,
                logger: sp.GetRequiredService<ILogger<VelopackUpdateService>>()));
            services.AddSingleton<ISystemMediaIntegration>(sp => new WindowsSystemMediaIntegration(
                sp.GetRequiredService<ILogger<WindowsSystemMediaIntegration>>()));
        });

        return AppBuilder.Configure<App>()
            .UseWin32()
            .UseSkia()
            .UseHarfBuzz()
#if DEBUG
            .LogToTrace()
#endif
            ;
    }
}
