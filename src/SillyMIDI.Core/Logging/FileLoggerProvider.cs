using System.Collections.Concurrent;
using System.Text;
using Microsoft.Extensions.Logging;

namespace SillyMIDI.Logging;

public sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly FileLoggerSettings _settings;
    private readonly long _maxFileBytes;
    private readonly ConcurrentDictionary<string, FileLogger> _loggers = new(StringComparer.Ordinal);
    private readonly Lock _writeLock = new();
    private int _disposed;

    public FileLoggerProvider(FileLoggerSettings settings, long maxFileBytes = 5 * 1024 * 1024)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
        _maxFileBytes = maxFileBytes;
    }

    public ILogger CreateLogger(string categoryName) =>
        _loggers.GetOrAdd(categoryName, name => new FileLogger(name, _settings, WriteLine));

    private void WriteLine(string line)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        lock (_writeLock)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            try
            {
                var logPath = _settings.LogFilePath;
                var directory = Path.GetDirectoryName(logPath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                if (_maxFileBytes > 0 && File.Exists(logPath))
                {
                    var info = new FileInfo(logPath);
                    if (info.Length >= _maxFileBytes)
                    {
                        var backupPath = logPath + ".1";
                        File.Move(logPath, backupPath, overwrite: true);
                    }
                }

                File.AppendAllText(logPath, line + Environment.NewLine, Encoding.UTF8);
            }
            catch
            {
                // Logging must never crash the application.
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _loggers.Clear();
    }
}
