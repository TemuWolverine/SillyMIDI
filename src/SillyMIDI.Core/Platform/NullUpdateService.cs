namespace SillyMIDI.Platform;

public sealed class NullUpdateService : IUpdateService
{
    public static NullUpdateService Instance { get; } = new();

    public bool IsSupported => false;
    public bool IsInstalled => false;
    public string CurrentVersion => UpdateConstants.GetDisplayVersion();
    public string RepositoryUrl => UpdateConstants.GitHubRepositoryUrl;

    public Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(new UpdateCheckResult(UpdateCheckStatus.Unsupported));

    public Task<UpdateCheckResult> DownloadUpdateAsync(Action<int>? progress = null, CancellationToken cancellationToken = default)
        => Task.FromResult(new UpdateCheckResult(UpdateCheckStatus.Unsupported));

    public void ApplyUpdatesAndRestart()
    {
    }
}
