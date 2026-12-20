namespace SillyMIDI.Platform;

public enum UpdateCheckStatus
{
    Unsupported,
    NotInstalled,
    UpToDate,
    UpdateAvailable,
    ReadyToRestart,
    Error
}

public sealed record UpdateCheckResult(
    UpdateCheckStatus Status,
    string? AvailableVersion = null,
    string? ReleaseNotes = null,
    string? ErrorMessage = null);

public interface IUpdateService
{
    bool IsSupported { get; }
    bool IsInstalled { get; }
    string CurrentVersion { get; }
    string RepositoryUrl { get; }

    Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default);
    Task<UpdateCheckResult> DownloadUpdateAsync(Action<int>? progress = null, CancellationToken cancellationToken = default);
    void ApplyUpdatesAndRestart();
}
