using Avalonia;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SillyMIDI.Linux.Platform;
using SillyMIDI.Platform;
using Velopack;

namespace SillyMIDI.Linux;

internal static class Program
{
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
            services.AddSingleton<IAudioPlaybackService>(sp => new LinuxAudioPlaybackService(sp.GetRequiredService<ILoggerFactory>()));
            services.AddSingleton<IUpdateService>(sp => new VelopackUpdateService(
                UpdateConstants.GitHubRepositoryUrl,
                logger: sp.GetRequiredService<ILogger<VelopackUpdateService>>()));
            services.AddSingleton<ISystemMediaIntegration>(sp => new LinuxMprisMediaIntegration(
                sp.GetRequiredService<ILogger<LinuxMprisMediaIntegration>>()));
        });

        return AppBuilder.Configure<App>()
            .UseX11()
            // Avalonia 12 gates X11 client-side drawn decorations behind the experimental AVALONIA_X11_CSD diagnostic.
#pragma warning disable AVALONIA_X11_CSD
            .With(new X11PlatformOptions { EnableDrawnDecorations = true })
#pragma warning restore AVALONIA_X11_CSD
            .UseSkia()
            .UseHarfBuzz()
#if DEBUG
            .LogToTrace()
#endif
            ;
    }
}
