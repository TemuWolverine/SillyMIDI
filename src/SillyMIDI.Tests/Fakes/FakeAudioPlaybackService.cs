using SillyMIDI.Platform;

namespace SillyMIDI.Tests.Fakes;

internal sealed class FakeAudioPlaybackService(string backendName) : IAudioPlaybackService
{
    public string BackendName => backendName;
    public bool IsSupported => true;
    public ValueTask InitializeAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
