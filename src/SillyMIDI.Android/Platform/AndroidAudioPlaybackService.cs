using Microsoft.Extensions.Logging;
using Sendspin.SDK.Audio;
using SillyMIDI.Android.Playback;
using SillyMIDI.Platform;
using SillyMIDI.Playback;

namespace SillyMIDI.Android.Platform;

public sealed class AndroidAudioPlaybackService : IAudioPlaybackService
{
    private readonly global::Android.Content.Context _context;
    private readonly ILoggerFactory _loggerFactory;

    public AndroidAudioPlaybackService(global::Android.Content.Context context, ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(loggerFactory);
        _context = context.ApplicationContext ?? context;
        _loggerFactory = loggerFactory;
    }

    public string BackendName => "Android AudioTrack";
    public bool IsSupported => true;

    public AudioDeviceCapabilities Capabilities { get; } = new()
    {
        NativeSampleRate = 48000,
        NativeBitDepth = 32,
        Channels = 2
    };

    public IAudioPlayer CreatePlayer()
    {
        _ = _context;
        return new AndroidAudioTrackPlayer(_loggerFactory.CreateLogger<AndroidAudioTrackPlayer>());
    }

    public ValueTask InitializeAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
