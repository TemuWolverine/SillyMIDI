using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Velopack;
using Velopack.Sources;

namespace SillyMIDI.Platform;

public sealed class VelopackUpdateService : IUpdateService, IDisposable
{
    private readonly SemaphoreSlim _operationLock = new(1, 1);
    private readonly ILogger<VelopackUpdateService> _logger;
    private readonly UpdateManager? _updateManager;
    private UpdateInfo? _pendingUpdate;
    private volatile VelopackAsset? _downloadedAsset;
    private int _disposed;

    public VelopackUpdateService(
        string repositoryUrl,
        bool includePrereleases = false,
        ILogger<VelopackUpdateService>? logger = null)
    {
        RepositoryUrl = repositoryUrl;
        _logger = logger ?? NullLogger<VelopackUpdateService>.Instance;
        try
        {
            var source = new GithubSource(repositoryUrl, accessToken: null, prerelease: includePrereleases);
            _updateManager = new UpdateManager(source);
        }
        catch (Exception ex)
        {
            // Keep startup resilient when running outside an installed Velopack environment.
            _logger.LogDebug(ex, "Velopack UpdateManager unavailable for {RepositoryUrl}.", repositoryUrl);
            _updateManager = null;
        }
    }

    public bool IsSupported => true;
    public bool IsInstalled => _updateManager?.IsInstalled ?? false;
    public string CurrentVersion => _updateManager?.CurrentVersion?.ToString() ?? UpdateConstants.GetDisplayVersion();
    public string RepositoryUrl { get; }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref _disposed) != 0 || !IsInstalled || _updateManager is null)
        {
            return new UpdateCheckResult(UpdateCheckStatus.NotInstalled);
        }

        await _operationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return new UpdateCheckResult(UpdateCheckStatus.NotInstalled);
            }
            if (_updateManager.UpdatePendingRestart is { } pending)
            {
                _downloadedAsset = pending;
                return new UpdateCheckResult(
                    UpdateCheckStatus.ReadyToRestart,
                    AvailableVersion: pending.Version.ToString(),
                    ReleaseNotes: pending.NotesMarkdown);
            }

            var updateInfo = await _updateManager.CheckForUpdatesAsync().ConfigureAwait(false);
            if (updateInfo is null)
            {
                _pendingUpdate = null;
                return new UpdateCheckResult(UpdateCheckStatus.UpToDate);
            }

            _pendingUpdate = updateInfo;
            return new UpdateCheckResult(
                UpdateCheckStatus.UpdateAvailable,
                AvailableVersion: updateInfo.TargetFullRelease.Version.ToString(),
                ReleaseNotes: updateInfo.TargetFullRelease.NotesMarkdown);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: ex.Message);
        }
        finally
        {
            _operationLock.Release();
        }
    }

    public async Task<UpdateCheckResult> DownloadUpdateAsync(Action<int>? progress = null, CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref _disposed) != 0 || !IsInstalled || _updateManager is null)
        {
            return new UpdateCheckResult(UpdateCheckStatus.NotInstalled);
        }

        await _operationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return new UpdateCheckResult(UpdateCheckStatus.NotInstalled);
            }
            if (_updateManager.UpdatePendingRestart is { } pending)
            {
                _downloadedAsset = pending;
                return new UpdateCheckResult(
                    UpdateCheckStatus.ReadyToRestart,
                    AvailableVersion: pending.Version.ToString(),
                    ReleaseNotes: pending.NotesMarkdown);
            }

            if (_pendingUpdate is null)
            {
                _pendingUpdate = await _updateManager.CheckForUpdatesAsync().ConfigureAwait(false);
                if (_pendingUpdate is null)
                {
                    return new UpdateCheckResult(UpdateCheckStatus.UpToDate);
                }
            }

            await _updateManager.DownloadUpdatesAsync(_pendingUpdate, progress, cancellationToken).ConfigureAwait(false);
            _downloadedAsset = _updateManager.UpdatePendingRestart ?? _pendingUpdate.TargetFullRelease;

            return new UpdateCheckResult(
                UpdateCheckStatus.ReadyToRestart,
                AvailableVersion: _downloadedAsset.Version.ToString(),
                ReleaseNotes: _pendingUpdate.TargetFullRelease.NotesMarkdown);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: ex.Message);
        }
        finally
        {
            _operationLock.Release();
        }
    }

    public void ApplyUpdatesAndRestart()
    {
        // Only apply assets that have actually been downloaded.
        var asset = _downloadedAsset ?? _updateManager?.UpdatePendingRestart;
        if (!IsInstalled || _updateManager is null || asset is null)
        {
            return;
        }

        _updateManager.ApplyUpdatesAndRestart(asset);
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref _disposed, 1);
        // _operationLock never accesses AvailableWaitHandle; leaving it undisposed avoids
        // ObjectDisposedException if an in-flight CheckForUpdatesAsync/DownloadUpdateAsync unwinds.
    }
}
