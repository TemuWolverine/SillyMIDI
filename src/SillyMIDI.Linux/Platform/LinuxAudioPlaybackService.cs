using SillyMIDI.Platform;

namespace SillyMIDI.Linux.Platform;

/// <summary>
/// Placeholder for a future Linux audio playback backend (e.g., PipeWire, PulseAudio, ALSA, or GStreamer).
/// </summary>
public sealed class LinuxAudioPlaybackService : IAudioPlaybackService
{
    public string BackendName => "Linux (Unconfigured)";
    public bool IsSupported => false;

    public ValueTask InitializeAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
