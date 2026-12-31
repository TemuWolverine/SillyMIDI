namespace SillyMIDI.Configuration;

public sealed class AppConfigService : IAppConfigService, IDisposable
{
    private readonly AppConfigStore _store;
    private readonly Lock _stateLock = new();
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private int _savePending;
    private int _flushScheduled;
    private int _disposed;

    public AppConfigService(AppConfigStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    public AppConfig Current { get; private set; } = new();
    public bool IsLoaded { get; private set; }

    public event Action<AppConfig>? ConfigChanged;

    public AppConfig LoadSync()
    {
        var loaded = _store.LoadSync();
        lock (_stateLock)
        {
            Current = loaded;
            IsLoaded = true;
        }

        ConfigChanged?.Invoke(loaded);
        return loaded;
    }

    public void UpdateSync(Action<AppConfig> mutate)
    {
        ArgumentNullException.ThrowIfNull(mutate);

        AppConfig current;
        lock (_stateLock)
        {
            mutate(Current);
            current = Current;
        }

        ConfigChanged?.Invoke(current);

        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        try
        {
            if (!_writeLock.Wait(0))
            {
                // An async save is already in flight; flag a follow-up flush so this update is not dropped.
                Interlocked.Exchange(ref _savePending, 1);
                ScheduleFlushPendingSaves();
                return;
            }

            try
            {
                Interlocked.Exchange(ref _savePending, 0);
                AppConfig snapshot;
                lock (_stateLock)
                {
                    snapshot = CloneConfig(Current);
                }
                _store.SaveSync(snapshot);
            }
            finally
            {
                _writeLock.Release();
            }

            if (Volatile.Read(ref _savePending) != 0)
            {
                ScheduleFlushPendingSaves();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            // Non-fatal; app remains usable with the updated in-memory config.
        }
    }

    private void ScheduleFlushPendingSaves()
    {
        if (Interlocked.CompareExchange(ref _flushScheduled, 1, 0) == 0)
        {
            _ = Task.Run(FlushPendingSavesAsync);
        }
    }

    private async Task FlushPendingSavesAsync()
    {
        try
        {
            while (Interlocked.Exchange(ref _savePending, 0) != 0 && Volatile.Read(ref _disposed) == 0)
            {
                await SaveLatestAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            // Non-fatal; app remains usable with the updated in-memory config.
        }
        finally
        {
            Volatile.Write(ref _flushScheduled, 0);
            if (Volatile.Read(ref _savePending) != 0 && Volatile.Read(ref _disposed) == 0)
            {
                ScheduleFlushPendingSaves();
            }
        }
    }

    public async Task<AppConfig> LoadAsync(CancellationToken cancellationToken = default)
    {
        var loaded = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        lock (_stateLock)
        {
            Current = loaded;
            IsLoaded = true;
        }

        ConfigChanged?.Invoke(loaded);
        return loaded;
    }

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        await SaveLatestAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateAsync(Action<AppConfig> mutate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);

        AppConfig current;
        lock (_stateLock)
        {
            mutate(Current);
            current = Current;
        }

        ConfigChanged?.Invoke(current);

        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        try
        {
            await SaveLatestAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            // Non-fatal; app remains usable with the updated in-memory config.
        }
    }

    private async Task SaveLatestAsync(CancellationToken cancellationToken)
    {
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            AppConfig snapshot;
            lock (_stateLock)
            {
                snapshot = CloneConfig(Current);
            }
            await _store.SaveAsync(snapshot, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private static AppConfig CloneConfig(AppConfig source) => new()
    {
        ServerUrl = source.ServerUrl,
        AuthToken = source.AuthToken,
        LastSelectedPlayerId = source.LastSelectedPlayerId,
        SendspinOutputDeviceId = source.SendspinOutputDeviceId,
        ThemeMode = source.ThemeMode,
        DynamicColorEnabled = source.DynamicColorEnabled,
        ShowRemainingTime = source.ShowRemainingTime,
        MinimizeToTray = source.MinimizeToTray,
        CloseToTray = source.CloseToTray,
        AlwaysOnTop = source.AlwaysOnTop,
        IsSidebarExpanded = source.IsSidebarExpanded,
        StartInMiniPlayer = source.StartInMiniPlayer,
        AutoCheckForUpdates = source.AutoCheckForUpdates,
        LoggingEnabled = source.LoggingEnabled,
        FileLogLevel = source.FileLogLevel,
        RecentSearches = source.RecentSearches is { Count: > 0 } ? [.. source.RecentSearches] : [],
        KeyboardShortcuts = source.KeyboardShortcuts is { Count: > 0 } ? new Dictionary<KeyboardShortcutAction, string>(source.KeyboardShortcuts) : [],
        SidebarVisibility = (source.SidebarVisibility ?? new SidebarVisibilitySettings()).Clone(),
        WindowPlacement = source.WindowPlacement is { } wp
            ? new WindowPlacementSettings
            {
                X = wp.X,
                Y = wp.Y,
                Width = wp.Width,
                Height = wp.Height,
                IsMaximized = wp.IsMaximized
            }
            : null,
        MiniPlayerPlacement = source.MiniPlayerPlacement is { } mp
            ? new WindowPlacementSettings
            {
                X = mp.X,
                Y = mp.Y,
                Width = mp.Width,
                Height = mp.Height,
                IsMaximized = mp.IsMaximized
            }
            : null
    };

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            // Wait briefly for any in-flight save to finish before teardown completes.
            if (_writeLock.Wait(TimeSpan.FromSeconds(1)))
            {
                _writeLock.Release();
            }
        }
        catch
        {
            // Best-effort wait for in-flight write.
        }
    }
}
