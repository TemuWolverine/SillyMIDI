using Microsoft.Extensions.Logging;
using Sendspin.SDK.Audio;
using SillyMIDI.Platform;
using SillyMIDI.Playback;
using SillyMIDI.Windows.Playback;

namespace SillyMIDI.Windows.Platform;

public sealed class WindowsAudioPlaybackService : IAudioPlaybackService
{
    private readonly ILoggerFactory _loggerFactory;

    public WindowsAudioPlaybackService(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
    }

    public string BackendName => "SoundFlow (MiniAudio)";
    public bool IsSupported => true;

    public AudioDeviceCapabilities Capabilities { get; } = new()
    {
        NativeSampleRate = 48000,
        NativeBitDepth = 32,
        Channels = 2
    };

    public IAudioPlayer CreatePlayer() => new SoundflowPlayer(_loggerFactory);

    public ValueTask InitializeAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
