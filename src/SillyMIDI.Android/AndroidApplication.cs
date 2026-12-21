using global::Android.App;
using global::Android.Runtime;
using Avalonia;
using Avalonia.Android;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SillyMIDI.Android.Platform;
using SillyMIDI.Platform;

namespace SillyMIDI.Android;

[Application]
public sealed class AndroidApplication : AvaloniaAndroidApplication<App>
{
    public AndroidApplication(nint javaReference, JniHandleOwnership transfer)
        : base(javaReference, transfer)
    {
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        App.ConfigureHostServices(services =>
        {
            services.AddSingleton<IPlatformPaths>(_ => new AndroidPlatformPaths(this));
            services.AddSingleton<IAudioPlaybackService>(sp => new AndroidAudioPlaybackService(this, sp.GetRequiredService<ILoggerFactory>()));
            services.AddSingleton<IUpdateService>(_ => NullUpdateService.Instance);
            services.AddSingleton<ISystemMediaIntegration>(sp => new AndroidMediaSessionService(this, sp.GetRequiredService<ILogger<AndroidMediaSessionService>>()));
        });

        return base.CustomizeAppBuilder(builder)
#if DEBUG
            .LogToTrace()
#endif
            ;
    }
}
