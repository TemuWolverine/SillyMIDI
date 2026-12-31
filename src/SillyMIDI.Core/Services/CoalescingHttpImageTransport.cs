using System.Buffers;
using System.Collections.Concurrent;
using System.Net;
using AsyncImageLoader.Core.Pipeline;
using AsyncImageLoader.Core.Transport;

namespace SillyMIDI.Services;

/// <summary>
/// Shared HTTP image transport that coalesces concurrent in-flight requests for the same URL
/// so AsyncImageLoader and off-UI dynamic color extraction never download the same artwork twice.
/// Enforces a response size cap and cancels the underlying HTTP download when all waiters cancel.
/// </summary>
public sealed class CoalescingHttpImageTransport : IImageTransport, IDisposable
{
    public const long DefaultMaxResponseBytes = 16L * 1024 * 1024;

    private sealed class InFlightDownload
    {
        private readonly Lock _waiterLock = new();
        private int _waiters;
        private int _cancelled;

        public CancellationTokenSource Cts { get; } = new();
        public Task<byte[]?> Task { get; set; } = System.Threading.Tasks.Task.FromResult<byte[]?>(null);

        public bool TryAddWaiter()
        {
            lock (_waiterLock)
            {
                if (_cancelled != 0)
                {
                    return false;
                }

                _waiters++;
                return true;
            }
        }

        public void RemoveWaiter()
        {
            var shouldCancel = false;
            lock (_waiterLock)
            {
                _waiters--;
                if (_waiters <= 0 && !Task.IsCompleted && _cancelled == 0)
                {
                    _cancelled = 1;
                    shouldCancel = true;
                }
            }

            if (shouldCancel)
            {
                try
                {
                    Cts.Cancel();
                }
                catch (ObjectDisposedException)
                {
                    // Download already finished and disposed CTS.
                }
            }
        }

        public void DisposeCts()
        {
            try
            {
                Cts.Dispose();
            }
            catch
            {
                // Ignore double-dispose races.
            }
        }
    }

    private readonly HttpClient _httpClient;
    private readonly bool _disposeClient;
    private readonly long _maxResponseBytes;
    private readonly ConcurrentDictionary<string, Lazy<InFlightDownload>> _inFlight = new(StringComparer.Ordinal);
    private int _disposed;

    public CoalescingHttpImageTransport(long maxResponseBytes = DefaultMaxResponseBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxResponseBytes);
        _maxResponseBytes = maxResponseBytes;

        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
            MaxConnectionsPerServer = 8,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli
        };
        _httpClient = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
        _disposeClient = true;
    }

    public CoalescingHttpImageTransport(
        HttpClient httpClient,
        bool disposeHttpClient = false,
        long maxResponseBytes = DefaultMaxResponseBytes)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxResponseBytes);
        _httpClient = httpClient;
        _disposeClient = disposeHttpClient;
        _maxResponseBytes = maxResponseBytes;
    }

    public async Task<byte[]?> FetchBytesAsync(string url, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url) || Volatile.Read(ref _disposed) != 0)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();

        InFlightDownload download;
        while (true)
        {
            var entry = _inFlight.GetOrAdd(
                url,
                static (key, self) =>
                {
                    Lazy<InFlightDownload>? created = null;
                    created = new Lazy<InFlightDownload>(
                        () =>
                        {
                            var state = new InFlightDownload();
                            state.Task = self.DownloadAndRemoveAsync(key, created!, state);
                            return state;
                        },
                        LazyThreadSafetyMode.ExecutionAndPublication);
                    return created;
                },
                this);

            download = entry.Value;
            if (!download.TryAddWaiter())
            {
                _inFlight.TryRemove(new KeyValuePair<string, Lazy<InFlightDownload>>(url, entry));
                continue;
            }
            break;
        }

        try
        {
            return await download.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            download.RemoveWaiter();
        }
    }

    public async Task<Stream?> GetAsync(ImageLoadRequest request, CancellationToken cancellationToken)
    {
        var bytes = await FetchBytesAsync(request.Source, cancellationToken).ConfigureAwait(false);
        return bytes is { Length: > 0 } ? new MemoryStream(bytes, writable: false) : null;
    }

    private async Task<byte[]?> DownloadAndRemoveAsync(string url, Lazy<InFlightDownload> entry, InFlightDownload state)
    {
        try
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return null;
            }

            using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, state.Cts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            if (!IsSupportedImageContentType(response.Content.Headers.ContentType?.MediaType))
            {
                return null;
            }

            if (response.Content.Headers.ContentLength is long contentLength && contentLength > _maxResponseBytes)
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(state.Cts.Token).ConfigureAwait(false);
            var initialCapacity = response.Content.Headers.ContentLength is long len && len > 0 && len <= _maxResponseBytes
                ? (int)len
                : 0;
            using var ms = new MemoryStream(initialCapacity);
            var buffer = ArrayPool<byte>.Shared.Rent(16 * 1024);
            long totalRead = 0;

            try
            {
                while (true)
                {
                    var read = await stream.ReadAsync(buffer.AsMemory(0, 16 * 1024), state.Cts.Token).ConfigureAwait(false);
                    if (read == 0)
                    {
                        break;
                    }

                    totalRead += read;
                    if (totalRead > _maxResponseBytes)
                    {
                        return null;
                    }

                    ms.Write(buffer, 0, read);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }

            return ms.Length > 0 ? ms.ToArray() : null;
        }
        catch
        {
            return null;
        }
        finally
        {
            _inFlight.TryRemove(new KeyValuePair<string, Lazy<InFlightDownload>>(url, entry));
            state.DisposeCts();
        }
    }

    internal static bool IsSupportedImageContentType(string? mediaType)
    {
        if (string.IsNullOrWhiteSpace(mediaType))
        {
            return true;
        }

        if (mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.Equals(mediaType, "application/octet-stream", StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (_disposeClient)
        {
            _httpClient.Dispose();
        }
    }
}
