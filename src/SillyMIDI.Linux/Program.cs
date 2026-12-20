using Avalonia;
using Microsoft.Extensions.DependencyInjection;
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
        App.ConfigureHostServices(services =>
        {
            services.AddSingleton<IPlatformPaths>(_ => new LinuxPlatformPaths());
            services.AddSingleton<IAudioPlaybackService>(_ => new LinuxAudioPlaybackService());
            services.AddSingleton<IUpdateService>(_ => new VelopackUpdateService(UpdateConstants.GitHubRepositoryUrl));
        });

        return AppBuilder.Configure<App>()
            .UseX11()
            .UseSkia()
            .UseHarfBuzz()
            .LogToTrace();
    }
}
