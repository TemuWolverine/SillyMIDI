using System.IO.Pipes;
using System.Text;

namespace SillyMIDI.Platform;

public sealed class SingleInstanceGuard : IDisposable
{
    private const string ActivateMessage = "ACTIVATE";
    private const string LockFileName = ".instance.lock";

    private static readonly TimeSpan ReadMessageTimeout = TimeSpan.FromSeconds(2);

    private readonly FileStream? _lockStream;
    private readonly bool _isPrimary;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _cts = new();
    private Task? _listenerTask;
    private int _disposed;

    private SingleInstanceGuard(FileStream? lockStream, bool isPrimary, string pipeName)
    {
        _lockStream = lockStream;
        _isPrimary = isPrimary;
        _pipeName = pipeName;
    }

    public bool IsPrimaryInstance => _isPrimary;

    public event Action? ActivationRequested;

    public static SingleInstanceGuard TryAcquire(string lockDirectory, string? pipeName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lockDirectory);
        var resolvedPipeName = string.IsNullOrWhiteSpace(pipeName) ? BuildDefaultPipeName() : pipeName;

        try
        {
            Directory.CreateDirectory(lockDirectory);
            var lockPath = Path.Combine(lockDirectory, LockFileName);
            var stream = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return new SingleInstanceGuard(stream, isPrimary: true, resolvedPipeName);
        }
        catch (IOException)
        {
            return new SingleInstanceGuard(lockStream: null, isPrimary: false, resolvedPipeName);
        }
        catch (UnauthorizedAccessException)
        {
            // Cannot create/lock directory — fail open as primary rather than exiting silently.
            return new SingleInstanceGuard(lockStream: null, isPrimary: true, resolvedPipeName);
        }
    }

    public void StartListening()
    {
        if (_lockStream is null || _listenerTask is not null || Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        if (!OperatingSystem.IsWindows())
        {
            try
            {
                var staleSocket = Path.Combine(Path.GetTempPath(), $"CoreFxPipe_{_pipeName}");
                if (File.Exists(staleSocket))
                {
                    File.Delete(staleSocket);
                }
            }
            catch
            {
                // Best-effort cleanup of stale Unix domain socket.
            }
        }

        _listenerTask = Task.Run(() => ListenLoopAsync(_cts.Token));
    }

    public bool SignalPrimaryInstance(int timeoutMs = 500)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out, PipeOptions.None);
            client.Connect(timeoutMs);
            var payload = Encoding.UTF8.GetBytes(ActivateMessage + "\n");
            client.Write(payload, 0, payload.Length);
            client.Flush();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private async Task ListenLoopAsync(CancellationToken cancellationToken)
    {
        var retryDelayMs = 100;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var pipeOptions = OperatingSystem.IsWindows()
                    ? PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly
                    : PipeOptions.Asynchronous;

                await using var server = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.In,
                    maxNumberOfServerInstances: 1,
                    PipeTransmissionMode.Byte,
                    pipeOptions);

                await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                retryDelayMs = 100;

                using var readCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                readCts.CancelAfter(ReadMessageTimeout);
                using var reader = new StreamReader(server, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 128, leaveOpen: true);
                var message = await reader.ReadLineAsync(readCts.Token).ConfigureAwait(false);
                if (message is not null && string.Equals(message.Trim(), ActivateMessage, StringComparison.Ordinal))
                {
                    ActivationRequested?.Invoke();
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (IOException)
            {
                try
                {
                    await Task.Delay(100, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
            catch
            {
                var delay = retryDelayMs;
                retryDelayMs = Math.Min(retryDelayMs * 2, 5000);
                try
                {
                    await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private static string BuildDefaultPipeName()
    {
        var user = Environment.UserName;
        var builder = new StringBuilder("SillyMIDI.SingleInstance.");
        if (string.IsNullOrWhiteSpace(user))
        {
            builder.Append("default");
            return builder.ToString();
        }

        foreach (var ch in user)
        {
            builder.Append(char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_');
        }

        return builder.ToString();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            _cts.Cancel();
        }
        catch
        {
            // Ignore cancellation errors during disposal.
        }

        if (_listenerTask is { } listener)
        {
            try
            {
                listener.Wait(250);
            }
            catch
            {
                // Best-effort wait during disposal.
            }
        }

        _lockStream?.Dispose();
        _cts.Dispose();
    }
}
