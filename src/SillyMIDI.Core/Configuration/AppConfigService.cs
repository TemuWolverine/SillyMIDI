namespace SillyMIDI.Configuration;

public sealed class AppConfigService : IAppConfigService, IDisposable
{
    private readonly AppConfigStore _store;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public AppConfigService(AppConfigStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    public AppConfig Current { get; private set; } = new();

    public event Action<AppConfig>? ConfigChanged;

    public AppConfig LoadSync()
    {
        var loaded = _store.LoadSync();
        Current = loaded;
        ConfigChanged?.Invoke(loaded);
        return loaded;
    }

    public void UpdateSync(Action<AppConfig> mutate)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        _writeLock.Wait();
        try
        {
            mutate(Current);
            ConfigChanged?.Invoke(Current);
            _store.SaveSync(Current);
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
        Current = loaded;
        ConfigChanged?.Invoke(loaded);
        return loaded;
    }

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _store.SaveAsync(Current, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task UpdateAsync(Action<AppConfig> mutate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        mutate(Current);
        ConfigChanged?.Invoke(Current);

        try
        {
            await SaveAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Non-fatal; app remains usable with the updated in-memory config.
        }
    }

    public void Dispose()
    {
        _writeLock.Dispose();
    }
}
