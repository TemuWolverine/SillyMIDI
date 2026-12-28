using global::Android.OS;
using global::Android.Provider;
using Microsoft.Extensions.Logging;
using Sendspin.SDK.Audio;
using SillyMIDI.Android.Playback;
using SillyMIDI.Platform;
using SillyMIDI.Playback;

namespace SillyMIDI.Android.Platform;

public sealed class AndroidAudioPlaybackService : IAudioPlaybackService
{
    private readonly ILoggerFactory _loggerFactory;
    private readonly string? _deviceName;

    public AndroidAudioPlaybackService(global::Android.Content.Context context, ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(loggerFactory);
        _loggerFactory = loggerFactory;
        _deviceName = ResolveDeviceName(context);
    }

    public string BackendName => "Android AudioTrack";
    public bool IsSupported => true;
    public string? DeviceName => _deviceName;

    private static string? ResolveDeviceName(global::Android.Content.Context context)
    {
        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(25))
            {
                var configured = Settings.Global.GetString(context.ContentResolver, Settings.Global.DeviceName);
                if (!string.IsNullOrWhiteSpace(configured) &&
                    !string.Equals(configured.Trim(), "localhost", StringComparison.OrdinalIgnoreCase))
                {
                    return configured.Trim();
                }
            }
        }
        catch
        {
            // Fall back to Build.Model if Settings.Global is unavailable.
        }

        var model = Build.Model;
        if (!string.IsNullOrWhiteSpace(model) &&
            !string.Equals(model.Trim(), "localhost", StringComparison.OrdinalIgnoreCase))
        {
            return model.Trim();
        }

        return null;
    }

    public AudioDeviceCapabilities Capabilities { get; } = new()
    {
        NativeSampleRate = 48000,
        NativeBitDepth = 32,
        Channels = 2
    };

    public IAudioPlayer CreatePlayer()
    {
        return new AndroidAudioTrackPlayer(_loggerFactory.CreateLogger<AndroidAudioTrackPlayer>());
    }

    public ValueTask InitializeAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
