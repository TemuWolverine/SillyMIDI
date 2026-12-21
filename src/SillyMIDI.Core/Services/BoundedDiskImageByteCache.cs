using System.Collections.Concurrent;
using AsyncImageLoader.Core.Caching;

namespace SillyMIDI.Services;

/// <summary>
/// Wraps an <see cref="IImageByteCache"/> with per-key concurrent write deduplication
/// and bounded LRU / age-based disk eviction so the image cache cannot grow without limit.
/// </summary>
public sealed class BoundedDiskImageByteCache : IImageByteCache
{
    public const long DefaultMaxBytes = 100L * 1024 * 1024;
    public static readonly TimeSpan DefaultMaxAge = TimeSpan.FromDays(30);
    public const int DefaultPruneIntervalWrites = 32;

    private readonly IImageByteCache _inner;
    private readonly string _cacheDirectory;
    private readonly long _maxBytes;
    private readonly TimeSpan _maxAge;
    private readonly int _pruneIntervalWrites;
    private readonly Lock _pruneLock = new();
    private readonly ConcurrentDictionary<string, byte> _inFlightWrites = new(StringComparer.Ordinal);
    private int _writesSincePrune;
    private int _pruning;

    public BoundedDiskImageByteCache(
        IImageByteCache inner,
        string cacheDirectory,
        long maxBytes = DefaultMaxBytes,
        TimeSpan? maxAge = null,
        int pruneIntervalWrites = DefaultPruneIntervalWrites)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheDirectory);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pruneIntervalWrites);

        _inner = inner;
        _cacheDirectory = cacheDirectory;
        _maxBytes = maxBytes;
        _maxAge = maxAge ?? DefaultMaxAge;
        _pruneIntervalWrites = pruneIntervalWrites;

        if (Directory.Exists(_cacheDirectory))
        {
            SchedulePrune();
        }
    }

    public Task<Stream?> GetAsync(string key, CancellationToken cancellationToken = default)
        => _inner.GetAsync(key, cancellationToken);

    public async Task SetAsync(string key, Stream data, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);

        if (!_inFlightWrites.TryAdd(key, 0))
        {
            return;
        }

        try
        {
            await _inner.SetAsync(key, data, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _inFlightWrites.TryRemove(key, out _);
        }

        if (Interlocked.Increment(ref _writesSincePrune) >= _pruneIntervalWrites)
        {
            Interlocked.Exchange(ref _writesSincePrune, 0);
            SchedulePrune();
        }
    }

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
        => _inner.RemoveAsync(key, cancellationToken);

    public void Clear()
    {
        _inFlightWrites.Clear();
        Interlocked.Exchange(ref _writesSincePrune, 0);
        _inner.Clear();
    }

    public long GetDiskUsageBytes()
    {
        try
        {
            if (!Directory.Exists(_cacheDirectory))
            {
                return 0;
            }

            long total = 0;
            foreach (var file in Directory.EnumerateFiles(_cacheDirectory, "*", SearchOption.AllDirectories))
            {
                try
                {
                    total += new FileInfo(file).Length;
                }
                catch
                {
                    // Skip files removed concurrently.
                }
            }
            return total;
        }
        catch
        {
            return 0;
        }
    }

    private void SchedulePrune()
    {
        if (Interlocked.CompareExchange(ref _pruning, 1, 0) != 0)
        {
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                lock (_pruneLock)
                {
                    PruneCore();
                }
            }
            catch
            {
                // Best-effort cache maintenance.
            }
            finally
            {
                Interlocked.Exchange(ref _pruning, 0);
            }
        });
    }

    internal void PruneNow()
    {
        lock (_pruneLock)
        {
            PruneCore();
        }
    }

    private void PruneCore()
    {
        if (!Directory.Exists(_cacheDirectory))
        {
            return;
        }

        var utcNow = DateTime.UtcNow;
        var entries = new List<(string Path, long Length, DateTime LastWriteUtc)>();
        long totalBytes = 0;

        foreach (var filePath in Directory.EnumerateFiles(_cacheDirectory, "*", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var info = new FileInfo(filePath);
                if (!info.Exists)
                {
                    continue;
                }

                if (utcNow - info.LastWriteTimeUtc > _maxAge)
                {
                    info.Delete();
                    continue;
                }

                entries.Add((filePath, info.Length, info.LastWriteTimeUtc));
                totalBytes += info.Length;
            }
            catch
            {
                // Ignore files currently in use or removed concurrently.
            }
        }

        if (totalBytes <= _maxBytes)
        {
            return;
        }

        var targetBytes = (long)(_maxBytes * 0.85);
        entries.Sort(static (a, b) => a.LastWriteUtc.CompareTo(b.LastWriteUtc));

        foreach (var (path, length, _) in entries)
        {
            if (totalBytes <= targetBytes)
            {
                break;
            }

            try
            {
                File.Delete(path);
                totalBytes -= length;
            }
            catch
            {
                // Ignore files locked by concurrent readers.
            }
        }
    }
}
