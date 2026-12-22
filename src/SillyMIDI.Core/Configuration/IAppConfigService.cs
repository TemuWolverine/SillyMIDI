namespace SillyMIDI.Configuration;

public interface IAppConfigService
{
    AppConfig Current { get; }
    bool IsLoaded { get; }
    event Action<AppConfig>? ConfigChanged;

    AppConfig LoadSync();

    /// <summary>
    /// Updates and persists configuration synchronously with a bounded wait.
    /// Intended only for shutdown paths (e.g., saving window placement on close); prefer <see cref="UpdateAsync"/> elsewhere.
    /// </summary>
    void UpdateSync(Action<AppConfig> mutate);

    Task<AppConfig> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(CancellationToken cancellationToken = default);
    Task UpdateAsync(Action<AppConfig> mutate, CancellationToken cancellationToken = default);
}
