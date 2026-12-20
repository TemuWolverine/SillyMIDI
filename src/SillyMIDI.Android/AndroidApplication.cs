using global::Android.App;
using global::Android.Runtime;
using Avalonia;
using Avalonia.Android;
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
        App.ConfigurePlatformServices(new PlatformServices(
            PlatformName: "Android",
            Paths: new AndroidPlatformPaths(this),
            AudioPlayback: new AndroidAudioPlaybackService(this),
            Updates: NullUpdateService.Instance));

        return base.CustomizeAppBuilder(builder)
            .LogToTrace();
    }
}
