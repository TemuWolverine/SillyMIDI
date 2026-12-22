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
