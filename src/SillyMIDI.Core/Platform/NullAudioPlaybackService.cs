namespace SillyMIDI.Platform;

public sealed class NullAudioPlaybackService : IAudioPlaybackService
{
    public string BackendName => "None";
    public bool IsSupported => false;

    public ValueTask InitializeAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
