using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace SillyMIDI.Logging;

internal sealed class FileLogger : ILogger
{
    private readonly string _categoryName;
    private readonly FileLoggerSettings _settings;
    private readonly Action<string> _writeLine;

    public FileLogger(string categoryName, FileLoggerSettings settings, Action<string> writeLine)
    {
        _categoryName = categoryName;
        _settings = settings;
        _writeLine = writeLine;
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) =>
        _settings.IsEnabled && logLevel != LogLevel.None && logLevel >= _settings.MinimumLevel;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel))
        {
            return;
        }

        ArgumentNullException.ThrowIfNull(formatter);
        var message = formatter(state, exception);
        if (string.IsNullOrEmpty(message) && exception is null)
        {
            return;
        }

        var builder = new StringBuilder(64 + _categoryName.Length + message.Length);
        builder.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture));
        builder.Append(" [");
        builder.Append(ToShortLevel(logLevel));
        builder.Append("] ");
        builder.Append(_categoryName);
        builder.Append(": ");
        builder.Append(message);

        if (exception is not null)
        {
            builder.AppendLine();
            builder.Append(exception);
        }

        _writeLine(builder.ToString());
    }

    private static string ToShortLevel(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "LOG"
    };
}
