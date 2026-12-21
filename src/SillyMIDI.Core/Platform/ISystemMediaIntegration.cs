namespace SillyMIDI.Platform;

public sealed record MediaMetadataSnapshot(
    string Title,
    string Artist,
    string Album,
    string? ArtworkUrl,
    TimeSpan Duration,
    TimeSpan Position,
    bool IsPlaying,
    bool CanControlPlayback);

public interface ISystemMediaIntegration : IDisposable
{
    bool IsSupported { get; }

    event Action? PlayPauseRequested;
    event Action? PlayRequested;
    event Action? PauseRequested;
    event Action? StopRequested;
    event Action? NextRequested;
    event Action? PreviousRequested;
    event Action<TimeSpan>? SeekRequested;

    void Initialize();
    void UpdateState(MediaMetadataSnapshot snapshot);
    void Clear();
}
