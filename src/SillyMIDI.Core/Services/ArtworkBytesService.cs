using AsyncImageLoader.Core.Caching;

namespace SillyMIDI.Services;

/// <summary>
/// Provides encoded artwork bytes solely for off-UI dynamic color extraction,
/// reusing AsyncImageLoader's shared disk cache and coalescing HTTP transport.
/// </summary>
public sealed class ArtworkBytesService : IDisposable
{
    private readonly IImageByteCache? _byteCache;
    private readonly CoalescingHttpImageTransport? _transport;
    private HttpClient? _fallbackHttpClient;
    private readonly Lock _fallbackLock = new();
    private bool _disposed;

    public ArtworkBytesService(IImageByteCache? byteCache = null, CoalescingHttpImageTransport? transport = null)
    {
        _byteCache = byteCache;
        _transport = transport;
    }

    public Task<byte[]?> GetImageBytesAsync(string? url, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url) || _disposed)
        {
            return Task.FromResult<byte[]?>(null);
        }

        return FetchBytesCoreAsync(url, cancellationToken);
    }

    private async Task<byte[]?> FetchBytesCoreAsync(string url, CancellationToken cancellationToken)
    {
        try
        {
            if (_byteCache is not null)
            {
                await using var cached = await _byteCache.GetAsync(url, cancellationToken).ConfigureAwait(false);
                if (cached is not null)
                {
                    if (cached.CanSeek && cached.Length is > 0 and <= int.MaxValue)
                    {
                        var remaining = (int)(cached.Length - cached.Position);
                        if (remaining > 0)
                        {
                            var buffer = new byte[remaining];
                            await cached.ReadExactlyAsync(buffer, cancellationToken).ConfigureAwait(false);
                            return buffer;
                        }
                    }
                    else
                    {
                        using var ms = new MemoryStream();
                        await cached.CopyToAsync(ms, cancellationToken).ConfigureAwait(false);
                        if (ms.Length > 0)
                        {
                            return ms.ToArray();
                        }
                    }
                }
            }

            if (_disposed)
            {
                return null;
            }

            byte[]? bytes;
            if (_transport is not null)
            {
                bytes = await _transport.FetchBytesAsync(url, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                var client = GetOrCreateFallbackHttpClient();
                if (client is null)
                {
                    return null;
                }

                bytes = await client.GetByteArrayAsync(url, cancellationToken).ConfigureAwait(false);
            }

            if (bytes is not { Length: > 0 })
            {
                return null;
            }

            if (_byteCache is not null)
            {
                try
                {
                    using var writeStream = new MemoryStream(bytes, writable: false);
                    await _byteCache.SetAsync(url, writeStream, cancellationToken).ConfigureAwait(false);
                }
                catch
                {
                    // Best-effort cache population.
                }
            }

            return bytes;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    private HttpClient? GetOrCreateFallbackHttpClient()
    {
        var existing = Volatile.Read(ref _fallbackHttpClient);
        if (existing is not null)
        {
            return existing;
        }

        lock (_fallbackLock)
        {
            if (_disposed)
            {
                return null;
            }

            return _fallbackHttpClient ??= new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(15)
            };
        }
    }

    public void Clear()
    {
        // Keep persistent disk cache clean only if explicitly requested.
        _byteCache?.Clear();
    }

    public void Dispose()
    {
        HttpClient? toDispose;
        lock (_fallbackLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            toDispose = _fallbackHttpClient;
            _fallbackHttpClient = null;
        }

        toDispose?.Dispose();
    }
}
