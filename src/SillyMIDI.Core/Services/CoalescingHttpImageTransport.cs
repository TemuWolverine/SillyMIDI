using System.Collections.Concurrent;
using AsyncImageLoader.Core.Pipeline;
using AsyncImageLoader.Core.Transport;

namespace SillyMIDI.Services;

/// <summary>
/// Shared HTTP image transport that coalesces concurrent in-flight requests for the same URL
/// so AsyncImageLoader and off-UI dynamic color extraction never download the same artwork twice.
/// </summary>
public sealed class CoalescingHttpImageTransport : IImageTransport, IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly bool _disposeClient;
    private readonly ConcurrentDictionary<string, Lazy<Task<byte[]?>>> _inFlight = new(StringComparer.Ordinal);
    private int _disposed;

    public CoalescingHttpImageTransport()
    {
        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
            MaxConnectionsPerServer = 8
        };
        _httpClient = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
        _disposeClient = true;
    }

    public CoalescingHttpImageTransport(HttpClient httpClient, bool disposeHttpClient = false)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        _httpClient = httpClient;
        _disposeClient = disposeHttpClient;
    }

    public async Task<byte[]?> FetchBytesAsync(string url, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url) || Volatile.Read(ref _disposed) != 0)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var entry = _inFlight.GetOrAdd(
            url,
            static (key, self) =>
            {
                Lazy<Task<byte[]?>>? created = null;
                created = new Lazy<Task<byte[]?>>(
                    () => self.DownloadAndRemoveAsync(key, created!),
                    LazyThreadSafetyMode.ExecutionAndPublication);
                return created;
            },
            this);

        return await entry.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<Stream?> GetAsync(ImageLoadRequest request, CancellationToken cancellationToken)
    {
        var bytes = await FetchBytesAsync(request.Source, cancellationToken).ConfigureAwait(false);
        return bytes is { Length: > 0 } ? new MemoryStream(bytes, writable: false) : null;
    }

    private async Task<byte[]?> DownloadAndRemoveAsync(string url, Lazy<Task<byte[]?>> entry)
    {
        try
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return null;
            }

            using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            return bytes.Length > 0 ? bytes : null;
        }
        catch
        {
            return null;
        }
        finally
        {
            _inFlight.TryRemove(new KeyValuePair<string, Lazy<Task<byte[]?>>>(url, entry));
        }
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
