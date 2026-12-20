namespace SillyMIDI.Platform;

public sealed record UpdateCheckResult(
    UpdateCheckStatus Status,
    string? AvailableVersion = null,
    string? ReleaseNotes = null,
    string? ErrorMessage = null);
