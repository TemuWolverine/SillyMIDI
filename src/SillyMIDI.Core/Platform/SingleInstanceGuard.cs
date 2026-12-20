using System.IO.Pipes;
using System.Text;

namespace SillyMIDI.Platform;

public sealed class SingleInstanceGuard : IDisposable
{
    private const string ActivateMessage = "ACTIVATE";
    private const string LockFileName = ".instance.lock";

    private readonly FileStream? _lockStream;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _cts = new();
    private Task? _listenerTask;
    private int _disposed;

    private SingleInstanceGuard(FileStream? lockStream, string pipeName)
    {
        _lockStream = lockStream;
        _pipeName = pipeName;
    }

    public bool IsPrimaryInstance => _lockStream is not null;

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
            return new SingleInstanceGuard(stream, resolvedPipeName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new SingleInstanceGuard(lockStream: null, resolvedPipeName);
        }
    }

    public void StartListening()
    {
        if (!IsPrimaryInstance || _listenerTask is not null || Volatile.Read(ref _disposed) != 0)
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
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.In,
                    maxNumberOfServerInstances: 1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);

                await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);

                using var reader = new StreamReader(server, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 128, leaveOpen: true);
                var message = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (message is null || string.Equals(message.Trim(), ActivateMessage, StringComparison.Ordinal))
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
                try
                {
                    await Task.Delay(100, cancellationToken).ConfigureAwait(false);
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

        _lockStream?.Dispose();
        _cts.Dispose();
    }
}
