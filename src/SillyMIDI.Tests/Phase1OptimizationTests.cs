using System.Collections.Specialized;
using System.Net;
using AsyncImageLoader.Core.Caching;
using SillyMIDI.Controls;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;
using SillyMIDI.ViewModels;
using SkiaSharp;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class Phase1OptimizationTests
{
    private static MediaCardViewModel MakeCard(int id) =>
        new(new Album { ItemId = $"al-{id}", Name = $"Album {id}", MediaType = MediaType.Album }, serverUrl: null);

    [Fact]
    public void CardRowAdapter_HandlesAttachResizeIncrementalAppendAndDetach()
    {
        var source = new BulkObservableCollection<MediaCardViewModel>();
        source.ReplaceAll(Enumerable.Range(1, 5).Select(MakeCard));

        var adapter = new CardRowAdapter(itemWidth: 100, defaultColumns: 4);
        adapter.Attach(source);

        // 5 items with 4 columns -> [4, 1]
        Assert.Equal(2, adapter.Rows.Count);
        Assert.Equal(4, adapter.Rows[0].Items.Count);
        Assert.Single(adapter.Rows[1].Items);

        // Partial-row incremental append: add 6 more -> fills last row to 4, appends [3]
        var events = new List<NotifyCollectionChangedEventArgs>();
        adapter.Rows.CollectionChanged += (_, e) => events.Add(e);

        source.AddRange(Enumerable.Range(6, 6).Select(MakeCard));
        Assert.Equal(3, adapter.Rows.Count);
        Assert.Equal(4, adapter.Rows[0].Items.Count);
        Assert.Equal(4, adapter.Rows[1].Items.Count);
        Assert.Equal(3, adapter.Rows[2].Items.Count);
        Assert.Equal(NotifyCollectionChangedAction.Replace, events[0].Action);
        Assert.Equal(NotifyCollectionChangedAction.Add, events[1].Action);
        Assert.Equal(2, events[1].NewStartingIndex);

        // Full-row boundary append: first fill to 12, then add 3 more
        source.AddRange([MakeCard(12)]);
        Assert.Equal(3, adapter.Rows.Count);
        Assert.Equal(4, adapter.Rows[2].Items.Count);

        events.Clear();
        source.AddRange(Enumerable.Range(13, 3).Select(MakeCard));
        Assert.Equal(4, adapter.Rows.Count);
        Assert.Equal(3, adapter.Rows[3].Items.Count);
        Assert.Single(events);
        Assert.Equal(NotifyCollectionChangedAction.Add, events[0].Action);
        Assert.Equal(3, events[0].NewStartingIndex);

        // Resize to 5 columns -> 15 items becomes 3 rows of 5
        adapter.UpdateViewportWidth(550);
        Assert.Equal(5, adapter.ColumnCount);
        Assert.Equal(3, adapter.Rows.Count);
        Assert.All(adapter.Rows, row => Assert.Equal(5, row.Items.Count));

        // Detach unsubscribes and clears rows
        adapter.Detach();
        Assert.Empty(adapter.Rows);
        source.AddRange([MakeCard(16)]);
        Assert.Empty(adapter.Rows);
    }

    [Fact]
    public void WaveformProgressBar_ComputeNormalizedPeaks_DownsamplesPreservesTransientsAndAppliesSqrt()
    {
        double[] raw = [0.0, 0.25, 0.0, 1.5, -0.5, 0.09, 0.16, 0.04];

        var res0 = WaveformProgressBar.ComputeNormalizedPeaks(raw, resolution: 0);
        Assert.Equal(8, res0.Length);
        Assert.Equal(0.5, res0[1], precision: 5);
        Assert.Equal(1.0, res0[3], precision: 5);
        Assert.Equal(0.0, res0[4], precision: 5);

        var res1 = WaveformProgressBar.ComputeNormalizedPeaks(raw, resolution: 1);
        Assert.Equal(4, res1.Length);
        Assert.Equal(0.5, res1[0], precision: 5);   // max(0.0, 0.25) -> sqrt(0.25)
        Assert.Equal(1.0, res1[1], precision: 5);   // max(0.0, 1.5) -> clamp 1 -> sqrt(1)
        Assert.Equal(0.3, res1[2], precision: 5);   // max(-0.5, 0.09) -> sqrt(0.09)
        Assert.Equal(0.4, res1[3], precision: 5);   // max(0.16, 0.04) -> sqrt(0.16)

        var res3 = WaveformProgressBar.ComputeNormalizedPeaks(raw, resolution: 3);
        Assert.Single(res3);
        Assert.Equal(1.0, res3[0], precision: 5);
    }

    private sealed class CountingHttpHandler : HttpMessageHandler
    {
        private readonly byte[] _payload;
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int RequestCount;

        public CountingHttpHandler(byte[] payload) => _payload = payload;

        public void Release() => _gate.TrySetResult();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref RequestCount);
            await _gate.Task.ConfigureAwait(false);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(_payload)
            };
        }
    }

    private sealed class InMemoryImageByteCache : IImageByteCache
    {
        private readonly Dictionary<string, byte[]> _store = new(StringComparer.Ordinal);
        public int GetCount { get; private set; }
        public int SetCount { get; private set; }

        public Task<Stream?> GetAsync(string key, CancellationToken cancellationToken = default)
        {
            GetCount++;
            return Task.FromResult<Stream?>(_store.TryGetValue(key, out var bytes) ? new MemoryStream(bytes, writable: false) : null);
        }

        public async Task SetAsync(string key, Stream data, CancellationToken cancellationToken = default)
        {
            SetCount++;
            using var ms = new MemoryStream();
            await data.CopyToAsync(ms, cancellationToken).ConfigureAwait(false);
            _store[key] = ms.ToArray();
        }

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
        {
            _store.Remove(key);
            return Task.CompletedTask;
        }

        public void Clear() => _store.Clear();
    }

    [Fact]
    public async Task CoalescingHttpImageTransport_DeduplicatesConcurrentRequests_AndIsolatesCancellation()
    {
        byte[] expected = [1, 2, 3, 4, 5];
        using var handler = new CountingHttpHandler(expected);
        using var httpClient = new HttpClient(handler);
        using var transport = new CoalescingHttpImageTransport(httpClient);

        const string url = "https://example.test/cover.png";
        using var cancelledCts = new CancellationTokenSource();

        var tasks = new[]
        {
            transport.FetchBytesAsync(url, cancelledCts.Token),
            transport.FetchBytesAsync(url),
            transport.FetchBytesAsync(url),
            transport.FetchBytesAsync(url),
            transport.FetchBytesAsync(url)
        };

        await TestHelpers.WaitUntilAsync(() => Volatile.Read(ref handler.RequestCount) == 1);
        Assert.Equal(1, Volatile.Read(ref handler.RequestCount));

        cancelledCts.Cancel();
        handler.Release();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tasks[0]);

        for (var i = 1; i < tasks.Length; i++)
        {
            var result = await tasks[i];
            Assert.Equal(expected, result);
        }

        Assert.Equal(1, Volatile.Read(ref handler.RequestCount));
    }

    [Fact]
    public async Task ArtworkBytesService_PopulatesByteCacheOnMiss_AndServesSubsequentHitsFromCache()
    {
        byte[] expected = [9, 8, 7, 6, 5];
        using var handler = new CountingHttpHandler(expected);
        handler.Release();
        using var httpClient = new HttpClient(handler);
        using var transport = new CoalescingHttpImageTransport(httpClient);
        var cache = new InMemoryImageByteCache();
        using var service = new ArtworkBytesService(cache, transport);

        const string url = "https://example.test/album.jpg";

        var first = await service.GetImageBytesAsync(url);
        Assert.Equal(expected, first);
        Assert.Equal(1, Volatile.Read(ref handler.RequestCount));
        Assert.Equal(1, cache.SetCount);

        var second = await service.GetImageBytesAsync(url);
        Assert.Equal(expected, second);
        Assert.Equal(1, Volatile.Read(ref handler.RequestCount));
        Assert.Equal(2, cache.GetCount);
    }

    [Fact]
    public void CappedBitmapDecoder_PeekBounds_ReadsDimensionsWithoutClosingStream()
    {
        using var bitmap = new SKBitmap(64, 32);
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        var pngBytes = encoded.ToArray();

        using var ms = new MemoryStream(pngBytes, writable: false);
        var bounds = CappedBitmapDecoder.PeekBounds(ms);

        Assert.Equal(64, bounds.Width);
        Assert.Equal(32, bounds.Height);
        Assert.True(ms.CanRead);
        Assert.Equal(0, ms.Position);

        var buffer = new byte[pngBytes.Length];
        var read = ms.Read(buffer, 0, buffer.Length);
        Assert.Equal(pngBytes.Length, read);
        Assert.Equal(pngBytes, buffer);
    }
}
