using SillyMIDI.Platform;

namespace SillyMIDI.Tests.Fakes;

internal sealed class FakeUpdateService : IUpdateService
{
    public bool IsSupported { get; set; } = true;
    public bool IsInstalled { get; set; } = true;
    public string CurrentVersion { get; set; } = "1.0.0";
    public string RepositoryUrl { get; set; } = UpdateConstants.GitHubRepositoryUrl;

    public UpdateCheckResult CheckResult { get; set; } = new(UpdateCheckStatus.UpToDate);
    public UpdateCheckResult DownloadResult { get; set; } = new(UpdateCheckStatus.ReadyToRestart, "1.1.0");
    public int[] ProgressSteps { get; set; } = [25, 65, 100];

    public int CheckCallCount { get; private set; }
    public int DownloadCallCount { get; private set; }
    public int ApplyCallCount { get; private set; }

    public Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        CheckCallCount++;
        return Task.FromResult(CheckResult);
    }

    public Task<UpdateCheckResult> DownloadUpdateAsync(Action<int>? progress = null, CancellationToken cancellationToken = default)
    {
        DownloadCallCount++;
        foreach (var step in ProgressSteps)
        {
            progress?.Invoke(step);
        }
        return Task.FromResult(DownloadResult);
    }

    public void ApplyUpdatesAndRestart()
    {
        ApplyCallCount++;
    }
}
