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
        catch (JsonException)
        {
            BackupCorruptFile();
            return new AppConfig();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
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
            catch (JsonException)
            {
                BackupCorruptFile();
                return new AppConfig();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return new AppConfig();
            }
        }, cancellationToken);
    }

    private void BackupCorruptFile()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                File.Copy(_configPath, _configPath + ".corrupt", overwrite: true);
            }
        }
        catch
        {
            // Best-effort backup of corrupt config.
        }
    }

    public void SaveSync(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        var directory = Path.GetDirectoryName(_configPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = $"{_configPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, config, AppJsonContext.Default.AppConfig);
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, _configPath, overwrite: true);
        }
        finally
        {
            TryDeleteTemp(tempPath);
        }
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

            var tempPath = $"{_configPath}.{Guid.NewGuid():N}.tmp";
            try
            {
                await using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true))
                {
                    await JsonSerializer.SerializeAsync(stream, config, AppJsonContext.Default.AppConfig, cancellationToken).ConfigureAwait(false);
                    await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                    stream.Flush(flushToDisk: true);
                }

                File.Move(tempPath, _configPath, overwrite: true);
            }
            finally
            {
                TryDeleteTemp(tempPath);
            }
        }, cancellationToken);
    }

    private static void TryDeleteTemp(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
        catch
        {
            // Best-effort cleanup.
        }
    }
}
