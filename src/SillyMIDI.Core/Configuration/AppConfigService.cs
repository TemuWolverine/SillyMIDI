namespace SillyMIDI.Configuration;

public sealed class AppConfigService : IAppConfigService, IDisposable
{
    private readonly AppConfigStore _store;
    private readonly Lock _stateLock = new();
    private readonly SemaphoreSlim _writeLock = new(1, 1);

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
        AppConfig snapshot;
        lock (_stateLock)
        {
            mutate(Current);
            current = Current;
            snapshot = CloneConfig(Current);
        }

        ConfigChanged?.Invoke(current);

        _writeLock.Wait();
        try
        {
            _store.SaveSync(snapshot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Non-fatal; app remains usable with the updated in-memory config.
        }
        finally
        {
            _writeLock.Release();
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
        AppConfig snapshot;
        lock (_stateLock)
        {
            snapshot = CloneConfig(Current);
        }

        await SaveSnapshotAsync(snapshot, cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateAsync(Action<AppConfig> mutate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);

        AppConfig current;
        AppConfig snapshot;
        lock (_stateLock)
        {
            mutate(Current);
            current = Current;
            snapshot = CloneConfig(Current);
        }

        ConfigChanged?.Invoke(current);

        try
        {
            await SaveSnapshotAsync(snapshot, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Non-fatal; app remains usable with the updated in-memory config.
        }
    }

    private async Task SaveSnapshotAsync(AppConfig snapshot, CancellationToken cancellationToken)
    {
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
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
        ThemeMode = source.ThemeMode,
        DynamicColorEnabled = source.DynamicColorEnabled,
        AutoCheckForUpdates = source.AutoCheckForUpdates,
        LoggingEnabled = source.LoggingEnabled,
        FileLogLevel = source.FileLogLevel,
        WindowPlacement = source.WindowPlacement is { } wp
            ? new WindowPlacementSettings
            {
                X = wp.X,
                Y = wp.Y,
                Width = wp.Width,
                Height = wp.Height,
                IsMaximized = wp.IsMaximized
            }
            : null
    };

    public void Dispose()
    {
        _writeLock.Dispose();
    }
}
