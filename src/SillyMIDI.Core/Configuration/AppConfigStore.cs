using System.Text.Json;
using SillyMIDI.Platform;

namespace SillyMIDI.Configuration;

public sealed class AppConfigStore
{
    private readonly string _configPath;

    public AppConfigStore(string? configPath = null)
    {
        _configPath = configPath ?? GetDefaultConfigPath();
    }

    public string ConfigPath => _configPath;

    public static string GetDefaultConfigPath()
    {
        return Path.Combine(new DefaultPlatformPaths().GetConfigDirectory(), "config.json");
    }

    public AppConfig LoadSync()
    {
        if (!File.Exists(_configPath))
        {
            return new AppConfig();
        }

        try
        {
            using var stream = File.OpenRead(_configPath);
            return JsonSerializer.Deserialize(stream, AppJsonContext.Default.AppConfig)
                   ?? new AppConfig();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new AppConfig();
        }
    }

    public Task<AppConfig> LoadAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(async () =>
        {
            if (!File.Exists(_configPath))
            {
                return new AppConfig();
            }

            try
            {
                await using var stream = File.OpenRead(_configPath);
                return await JsonSerializer.DeserializeAsync(stream, AppJsonContext.Default.AppConfig, cancellationToken).ConfigureAwait(false)
                       ?? new AppConfig();
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                return new AppConfig();
            }
        }, cancellationToken);
    }

    public void SaveSync(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        var directory = Path.GetDirectoryName(_configPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = _configPath + ".tmp";
        using (var stream = File.Create(tempPath))
        {
            JsonSerializer.Serialize(stream, config, AppJsonContext.Default.AppConfig);
        }

        File.Move(tempPath, _configPath, overwrite: true);
    }

    public Task SaveAsync(AppConfig config, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(config);

        return Task.Run(async () =>
        {
            var directory = Path.GetDirectoryName(_configPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = _configPath + ".tmp";
            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer.SerializeAsync(stream, config, AppJsonContext.Default.AppConfig, cancellationToken).ConfigureAwait(false);
            }

            File.Move(tempPath, _configPath, overwrite: true);
        }, cancellationToken);
    }
}
