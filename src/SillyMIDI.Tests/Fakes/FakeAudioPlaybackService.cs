using Sendspin.SDK.Audio;
using SillyMIDI.Platform;
using SillyMIDI.Playback;

namespace SillyMIDI.Tests.Fakes;

internal sealed class FakeAudioPlaybackService(string backendName) : IAudioPlaybackService
{
    public string BackendName => backendName;
    public bool IsSupported => true;
    public AudioDeviceCapabilities Capabilities { get; set; } = new();
    public Func<IAudioPlayer>? PlayerFactory { get; set; }

    public IAudioPlayer CreatePlayer() =>
        PlayerFactory?.Invoke() ?? throw new NotSupportedException("No fake player factory configured.");

    public ValueTask InitializeAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
