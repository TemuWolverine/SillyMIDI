using Sendspin.SDK.Audio;
using SillyMIDI.Playback;

namespace SillyMIDI.Platform;

/// <summary>
/// Platform-specific audio playback backend abstraction.
/// Target projects (Windows, Linux, Android) register their native playback implementation here.
/// </summary>
public interface IAudioPlaybackService : IAsyncDisposable
{
    string BackendName { get; }
    bool IsSupported { get; }
    string? DeviceName => null;
    AudioDeviceCapabilities Capabilities { get; }
    bool SupportsOutputDeviceSelection => false;
    IReadOnlyList<AudioDeviceInfo> GetOutputDevices() => [];
    IAudioPlayer CreatePlayer();
    ValueTask InitializeAsync(CancellationToken cancellationToken = default);
}
