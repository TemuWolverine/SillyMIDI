namespace SillyMIDI.Platform;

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
