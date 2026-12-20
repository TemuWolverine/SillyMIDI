using Microsoft.Extensions.Logging;
using SillyMIDI.Configuration;

namespace SillyMIDI.Logging;

public sealed class FileLoggerSettings
{
    private int _isEnabled;
    private int _minimumLevel = (int)LogLevel.Information;

    public FileLoggerSettings(string logFilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logFilePath);
        LogFilePath = logFilePath;
    }

    public string LogFilePath { get; }

    public bool IsEnabled
    {
        get => Volatile.Read(ref _isEnabled) != 0;
        set => Volatile.Write(ref _isEnabled, value ? 1 : 0);
    }

    public LogLevel MinimumLevel
    {
        get => (LogLevel)Volatile.Read(ref _minimumLevel);
        set => Volatile.Write(ref _minimumLevel, (int)value);
    }

    public void Apply(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        IsEnabled = config.LoggingEnabled;
        MinimumLevel = config.FileLogLevel;
    }
}
