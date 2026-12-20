using AsyncImageLoader.Core.Caching;

namespace SillyMIDI.Services;

/// <summary>
/// Provides encoded artwork bytes solely for off-UI dynamic color extraction,
/// reusing AsyncImageLoader's shared disk cache before falling back to HTTP.
/// </summary>
public sealed class ArtworkBytesService : IDisposable
{
    private readonly IImageByteCache? _byteCache;
    private readonly HttpClient _httpClient;
    private bool _disposed;

    public ArtworkBytesService(IImageByteCache? byteCache = null)
    {
        _byteCache = byteCache;
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
    }

    public Task<byte[]?> GetImageBytesAsync(string? url, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url) || _disposed)
        {
            return Task.FromResult<byte[]?>(null);
        }

        return Task.Run(() => FetchBytesCoreAsync(url, cancellationToken), cancellationToken);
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
                    using var ms = new MemoryStream();
                    await cached.CopyToAsync(ms, cancellationToken).ConfigureAwait(false);
                    if (ms.Length > 0)
                    {
                        return ms.ToArray();
                    }
                }
            }

            if (_disposed)
            {
                return null;
            }

            var bytes = await _httpClient.GetByteArrayAsync(url, cancellationToken).ConfigureAwait(false);
            return bytes.Length > 0 ? bytes : null;
        }
        catch
        {
            return null;
        }
    }

    public void Clear()
    {
        // Keep persistent disk cache clean only if explicitly requested.
        _byteCache?.Clear();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _httpClient.Dispose();
    }
}
