using Sendspin.SDK.Audio;
using SillyMIDI.Playback;

namespace SillyMIDI.Platform;

public sealed class NullAudioPlaybackService : IAudioPlaybackService
{
    public string BackendName => "None";
    public bool IsSupported => false;
    public AudioDeviceCapabilities Capabilities { get; } = new();

    public IAudioPlayer CreatePlayer() =>
        throw new NotSupportedException("Audio playback is not configured on this platform.");

    public ValueTask InitializeAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
