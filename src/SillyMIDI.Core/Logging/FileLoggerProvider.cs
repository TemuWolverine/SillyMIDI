using System.Collections.Concurrent;
using System.Text;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace SillyMIDI.Logging;

public sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly record struct LogEntry(string? Line, TaskCompletionSource? FlushSignal);

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly int NewLineByteCount = Utf8NoBom.GetByteCount(Environment.NewLine);
    private static readonly TimeSpan WriterIdleCloseTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RotationRetryCooldown = TimeSpan.FromSeconds(30);

    private readonly FileLoggerSettings _settings;
    private readonly long _maxFileBytes;
    private readonly ConcurrentDictionary<string, FileLogger> _loggers = new(StringComparer.Ordinal);
    private readonly Channel<LogEntry> _channel;
    private readonly Task _writerTask;
    private DateTime _nextRotationAttemptUtc = DateTime.MinValue;
    private int _disposed;

    public FileLoggerProvider(FileLoggerSettings settings, long maxFileBytes = 5 * 1024 * 1024)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
        _maxFileBytes = maxFileBytes;
        _channel = Channel.CreateBounded<LogEntry>(new BoundedChannelOptions(4096)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.DropOldest
        });
        _writerTask = Task.Run(ProcessQueueAsync);
    }

    public ILogger CreateLogger(string categoryName) =>
        _loggers.GetOrAdd(categoryName, name => new FileLogger(name, _settings, WriteLine));

    private void WriteLine(string line)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        _channel.Writer.TryWrite(new LogEntry(line, null));
    }

    internal void Flush(TimeSpan? timeout = null)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_channel.Writer.TryWrite(new LogEntry(null, tcs)))
        {
            tcs.Task.Wait(timeout ?? TimeSpan.FromSeconds(2));
        }
    }

    private async Task ProcessQueueAsync()
    {
        StreamWriter? writer = null;
        string? openPath = null;
        long currentBytes = 0;
        var pendingFlushes = new List<TaskCompletionSource>();

        void CloseWriter()
        {
            if (writer is not null)
            {
                try
                {
                    writer.Flush();
                    writer.Dispose();
                }
                catch
                {
                    // Logging must never crash the application.
                }

                writer = null;
                openPath = null;
                currentBytes = 0;
            }
        }

        void CompleteFlushes()
        {
            if (pendingFlushes.Count == 0)
            {
                return;
            }

            foreach (var signal in pendingFlushes)
            {
                signal.TrySetResult();
            }

            pendingFlushes.Clear();
        }

        void EnsureWriter(string logPath)
        {
            if (writer is not null && string.Equals(openPath, logPath, StringComparison.Ordinal))
            {
                return;
            }

            CloseWriter();

            var directory = Path.GetDirectoryName(logPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var fs = new FileStream(
                logPath,
                FileMode.Append,
                FileAccess.Write,
                FileShare.ReadWrite | FileShare.Delete,
                bufferSize: 4096,
                useAsync: false);

            currentBytes = fs.Length;
            writer = new StreamWriter(fs, Utf8NoBom);
            openPath = logPath;
        }

        try
        {
            var reader = _channel.Reader;
            while (true)
            {
                bool hasData;
                if (writer is not null)
                {
                    using var idleCts = new CancellationTokenSource(WriterIdleCloseTimeout);
                    try
                    {
                        hasData = await reader.WaitToReadAsync(idleCts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (idleCts.IsCancellationRequested)
                    {
                        CloseWriter();
                        continue;
                    }
                }
                else
                {
                    hasData = await reader.WaitToReadAsync().ConfigureAwait(false);
                }

                if (!hasData)
                {
                    break;
                }

                while (reader.TryRead(out var entry))
                {
                    if (entry.FlushSignal is not null)
                    {
                        pendingFlushes.Add(entry.FlushSignal);
                        continue;
                    }

                    if (entry.Line is null)
                    {
                        continue;
                    }

                    try
                    {
                        var logPath = _settings.LogFilePath;
                        EnsureWriter(logPath);

                        if (_maxFileBytes > 0 && currentBytes >= _maxFileBytes && DateTime.UtcNow >= _nextRotationAttemptUtc)
                        {
                            CloseWriter();
                            var backupPath = logPath + ".1";
                            try
                            {
                                File.Move(logPath, backupPath, overwrite: true);
                                _nextRotationAttemptUtc = DateTime.MinValue;
                            }
                            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                            {
                                _nextRotationAttemptUtc = DateTime.UtcNow + RotationRetryCooldown;
                            }
                            EnsureWriter(logPath);
                        }

                        writer!.WriteLine(entry.Line);
                        currentBytes += Utf8NoBom.GetByteCount(entry.Line) + NewLineByteCount;
                    }
                    catch
                    {
                        CloseWriter();
                    }
                }

                if (writer is not null)
                {
                    if (pendingFlushes.Count > 0)
                    {
                        CloseWriter();
                    }
                    else
                    {
                        try
                        {
                            writer.Flush();
                        }
                        catch
                        {
                            CloseWriter();
                        }
                    }
                }

                CompleteFlushes();
            }
        }
        finally
        {
            CloseWriter();
            CompleteFlushes();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _channel.Writer.TryComplete();
        try
        {
            _writerTask.Wait(TimeSpan.FromMilliseconds(500));
        }
        catch
        {
            // Bounded wait ensures logging never hangs shutdown.
        }

        _loggers.Clear();
    }
}
