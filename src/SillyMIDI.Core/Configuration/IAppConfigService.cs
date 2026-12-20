namespace SillyMIDI.Configuration;

public interface IAppConfigService
{
    AppConfig Current { get; }
    event Action<AppConfig>? ConfigChanged;

    Task<AppConfig> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(CancellationToken cancellationToken = default);
    Task UpdateAsync(Action<AppConfig> mutate, CancellationToken cancellationToken = default);
}
