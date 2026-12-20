using SillyMIDI.Platform;

namespace SillyMIDI.Windows.Platform;

/// <summary>
/// Placeholder for a future Windows audio playback backend (e.g., WASAPI, NAudio, or MediaFoundation).
/// </summary>
public sealed class WindowsAudioPlaybackService : IAudioPlaybackService
{
    public string BackendName => "Windows (Unconfigured)";
    public bool IsSupported => false;

    public ValueTask InitializeAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
