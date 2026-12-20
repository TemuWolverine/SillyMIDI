namespace SillyMIDI.Configuration;

public interface IAppConfigService
{
    AppConfig Current { get; }
    bool IsLoaded { get; }
    event Action<AppConfig>? ConfigChanged;

    AppConfig LoadSync();
    void UpdateSync(Action<AppConfig> mutate);

    Task<AppConfig> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(CancellationToken cancellationToken = default);
    Task UpdateAsync(Action<AppConfig> mutate, CancellationToken cancellationToken = default);
}
