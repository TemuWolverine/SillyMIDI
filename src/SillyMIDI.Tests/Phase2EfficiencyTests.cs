using System.Net;
using System.Text;
using System.Text.Json;
using AsyncImageLoader.Core.Caching;
using Avalonia.Media;
using Microsoft.Extensions.Logging;
using SillyMIDI.Logging;
using SillyMIDI.MusicAssistant;
using SillyMIDI.MusicAssistant.Messages;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using SkiaSharp;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class Phase2EfficiencyTests
{
    [Fact]
    public void Message_DirectUtf8Serialization_MatchesJson_SupportsOverwriteOmissionAndLazyArgs()
    {
        var empty = new Message("config/players/get") { MessageId = "m-empty" };
        Assert.Equal("{\"message_id\":\"m-empty\",\"command\":\"config/players/get\"}", empty.ToJson());
        Assert.Equal(empty.ToJson(), Encoding.UTF8.GetString(empty.ToUtf8Bytes()));
        Assert.Null(empty.Args);

        using var extraDoc = JsonDocument.Parse("{\"nested\":42}");
        var msg = new Message("test/command") { MessageId = "m-1" }
            .AddRequired("str", "hello \"world\"")
            .Add("flag", true)
            .Add("i32", 123)
            .Add("i64", 9876543210L)
            .Add("dbl", 2.5)
            .Add("elem", extraDoc.RootElement.Clone())
            .Add("arr", new[] { "a", "b" }, MusicAssistantJsonContext.Default.StringArray)
            .Add("repeat", RepeatMode.One, MusicAssistantJsonContext.Default.RepeatMode)
            .Add("i32", 456); // overwrite in-place

        var json = msg.ToJson();
        Assert.Equal(json, Encoding.UTF8.GetString(msg.ToUtf8Bytes()));

        using var parsed = JsonDocument.Parse(json);
        var root = parsed.RootElement;
        Assert.Equal("m-1", root.GetProperty("message_id").GetString());
        Assert.Equal("test/command", root.GetProperty("command").GetString());

        var args = root.GetProperty("args");
        Assert.Equal("hello \"world\"", args.GetProperty("str").GetString());
        Assert.True(args.GetProperty("flag").GetBoolean());
        Assert.Equal(456, args.GetProperty("i32").GetInt32());
        Assert.Equal(9876543210L, args.GetProperty("i64").GetInt64());
        Assert.Equal(2.5, args.GetProperty("dbl").GetDouble());
        Assert.Equal(42, args.GetProperty("elem").GetProperty("nested").GetInt32());
        Assert.Equal(["a", "b"], args.GetProperty("arr").EnumerateArray().Select(e => e.GetString()!).ToArray());

        // Materializing Args lazily preserves every value and subsequent SetArg updates materialized dictionary.
        Assert.NotNull(msg.Args);
        Assert.Equal(456, msg.Args!["i32"].GetInt32());
        msg.SetArg("i32", 789);
        Assert.Equal(789, msg.Args["i32"].GetInt32());
        Assert.Contains("\"i32\":789", msg.ToJson());

        // Auth envelope also serializes directly.
        var auth = new Auth { MessageId = "auth-1" };
        auth.SetArg("token", "secret-tok");
        Assert.Equal("{\"args\":{\"token\":\"secret-tok\"},\"message_id\":\"auth-1\",\"command\":\"auth\"}", auth.ToJson());
    }

    [Theory]
    [InlineData("12", HighLowPassSlope.Db12)]
    [InlineData("24", HighLowPassSlope.Db24)]
    [InlineData("48", HighLowPassSlope.Db48)]
    [InlineData("96", HighLowPassSlope.Unknown)]
    [InlineData("\"24\"", HighLowPassSlope.Db24)]
    public void HighLowPassSlope_JsonConverter_HandlesIntegerAndStringValues(string json, HighLowPassSlope expected)
    {
        var value = JsonSerializer.Deserialize(json, MusicAssistantJsonContext.Default.HighLowPassSlope);
        Assert.Equal(expected, value);
    }

    private sealed class BlockingByteCache : IImageByteCache
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int SetCallCount;

        public Task Entered => _entered.Task;
        public void Release() => _release.TrySetResult();

        public Task<Stream?> GetAsync(string key, CancellationToken cancellationToken = default)
            => Task.FromResult<Stream?>(null);

        public async Task SetAsync(string key, Stream data, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref SetCallCount);
            _entered.TrySetResult();
            await _release.Task.ConfigureAwait(false);
        }

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Clear() { }
    }

    [Fact]
    public async Task BoundedDiskImageByteCache_DeduplicatesConcurrentWrites_AndEvictsOldestOverQuota()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-cache-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            // Seed 3 files (400 bytes each = 1200 bytes) with distinct timestamps.
            var oldFile = Path.Combine(tempDir, "old.bin");
            var midFile = Path.Combine(tempDir, "mid.bin");
            var newFile = Path.Combine(tempDir, "new.bin");

            File.WriteAllBytes(oldFile, new byte[400]);
            File.WriteAllBytes(midFile, new byte[400]);
            File.WriteAllBytes(newFile, new byte[400]);

            var now = DateTime.UtcNow;
            File.SetLastWriteTimeUtc(oldFile, now.AddMinutes(-30));
            File.SetLastWriteTimeUtc(midFile, now.AddMinutes(-15));
            File.SetLastWriteTimeUtc(newFile, now.AddMinutes(-1));

            var nestedDir = Path.Combine(tempDir, "nested");
            Directory.CreateDirectory(nestedDir);
            var nestedOldFile = Path.Combine(nestedDir, "old.bin");
            File.WriteAllBytes(nestedOldFile, new byte[400]);
            File.SetLastWriteTimeUtc(nestedOldFile, now.AddMinutes(-45));

            var blocking = new BlockingByteCache();
            var cache = new BoundedDiskImageByteCache(
                blocking,
                tempDir,
                maxBytes: 900,
                maxAge: TimeSpan.FromDays(30),
                pruneIntervalWrites: 100);

            // Concurrent writes for same URL should execute only once.
            using var s1 = new MemoryStream([1, 2, 3]);
            using var s2 = new MemoryStream([1, 2, 3]);
            var w1 = cache.SetAsync("https://example.test/same.jpg", s1);
            await blocking.Entered;
            var w2 = cache.SetAsync("https://example.test/same.jpg", s2);
            await w2;
            blocking.Release();
            await w1;
            Assert.Equal(1, Volatile.Read(ref blocking.SetCallCount));

            // Quota prune keeps newest file and deletes oldest files (including nested subdirectories) until <= 85% of maxBytes (765B).
            cache.PruneNow();
            Assert.False(File.Exists(nestedOldFile));
            Assert.False(File.Exists(oldFile));
            Assert.False(File.Exists(midFile));
            Assert.True(File.Exists(newFile));
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Theory]
    [InlineData(200, 300, 512, 512, null, null)]
    [InlineData(1024, 512, 512, 512, 512, null)]
    [InlineData(512, 1024, 512, 512, null, 512)]
    [InlineData(1000, 1000, 512, 512, 512, null)]
    [InlineData(1200, 800, 400, 500, 400, null)]
    [InlineData(800, 1200, 500, 400, null, 400)]
    public void CappedBitmapDecoder_ComputeTargetDecodeSize_CapsBothDimensions(
        int srcW,
        int srcH,
        int maxW,
        int maxH,
        int? expectedW,
        int? expectedH)
    {
        var (actualW, actualH) = CappedBitmapDecoder.ComputeTargetDecodeSize(srcW, srcH, maxW, maxH);
        Assert.Equal(expectedW, actualW);
        Assert.Equal(expectedH, actualH);
    }

    private sealed class StubImageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _impl;
        public StubImageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> impl) => _impl = impl;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _impl(request, cancellationToken);
    }

    [Fact]
    public async Task CoalescingHttpImageTransport_RejectsOversizedResponses_AndCancelsWhenAllWaitersCancel()
    {
        // Content-Length over cap
        using (var handler = new StubImageHandler((_, _) =>
        {
            var content = new ByteArrayContent(new byte[2048]);
            content.Headers.ContentLength = 2048;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }))
        using (var httpClient = new HttpClient(handler))
        using (var transport = new CoalescingHttpImageTransport(httpClient, maxResponseBytes: 1024))
        {
            Assert.Null(await transport.FetchBytesAsync("https://example.test/big-cl.png"));
        }

        // Chunked / unknown Content-Length exceeding cap
        using (var handler = new StubImageHandler((_, _) =>
        {
            var content = new StreamContent(new MemoryStream(new byte[2048], writable: false));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }))
        using (var httpClient = new HttpClient(handler))
        using (var transport = new CoalescingHttpImageTransport(httpClient, maxResponseBytes: 1024))
        {
            Assert.Null(await transport.FetchBytesAsync("https://example.test/big-stream.png"));
        }

        // All waiters cancel -> underlying HTTP token is cancelled
        var serverCancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var serverEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using (var handler = new StubImageHandler(async (_, ct) =>
        {
            serverEntered.TrySetResult();
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(10), ct);
                serverCancelled.TrySetResult(false);
            }
            catch (OperationCanceledException)
            {
                serverCancelled.TrySetResult(true);
                throw;
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1]) };
        }))
        using (var httpClient = new HttpClient(handler))
        using (var transport = new CoalescingHttpImageTransport(httpClient))
        {
            using var cts1 = new CancellationTokenSource();
            using var cts2 = new CancellationTokenSource();
            var t1 = transport.FetchBytesAsync("https://example.test/cancel-all.png", cts1.Token);
            var t2 = transport.FetchBytesAsync("https://example.test/cancel-all.png", cts2.Token);

            await serverEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));
            cts1.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => t1);
            Assert.False(serverCancelled.Task.IsCompleted);

            cts2.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => t2);
            Assert.True(await serverCancelled.Task.WaitAsync(TimeSpan.FromSeconds(2)));
        }
    }

    [Fact]
    public void DominantColorExtractor_LargePng_ScanlineStreamingExtractsExpectedColors()
    {
        using var bitmap = new SKBitmap(600, 600);
        using (var canvas = new SKCanvas(bitmap))
        {
            using var top = new SKPaint { Color = new SKColor(0, 0, 146) };
            using var bottom = new SKPaint { Color = new SKColor(0, 109, 0) };
            canvas.DrawRect(0, 0, 600, 360, top);
            canvas.DrawRect(0, 360, 600, 240, bottom);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        var result = DominantColorExtractor.ExtractFromImageBytes(data.ToArray());

        Assert.NotNull(result);
        Assert.Equal(2, result!.DominantColors.Count);
        Assert.Equal(Color.FromRgb(0, 0, 146), result.Primary);
        Assert.Equal(Color.FromRgb(0, 109, 0), result.Secondary);
    }

    [Fact]
    public async Task LibraryPageViewModelBase_RapidFilterTogglesCoalesceIntoSingleReload_AndClearIsImmediate()
    {
        var fake = new FakeMusicAssistantService
        {
            GenresToReturn =
            [
                new Genre { ItemId = "1", Name = "Rock" },
                new Genre { ItemId = "2", Name = "Jazz" }
            ],
            LibrarySourcesToReturn = [new LibrarySource("tidal--1", "Tidal")]
        };

        var vm = new AlbumsViewModel(fake, new FakeNavigationService())
        {
            FilterReloadDebounceDelay = TimeSpan.FromMilliseconds(120)
        };
        await vm.InitializeAsync();
        Assert.Single(fake.AlbumQueries);

        vm.FavoritesOnly = true;
        vm.GenreOptions[0].IsSelected = true;
        vm.SourceOptions[0].IsSelected = true;
        vm.AlbumTypeOptions[0].IsSelected = true;

        // Immediately after rapid toggles, debounced reload has not fired yet.
        Assert.Single(fake.AlbumQueries);

        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (fake.AlbumQueries.Count < 2 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(15);
        }
        Assert.Equal(2, fake.AlbumQueries.Count);

        // Wait briefly to confirm no extra reload fires.
        await Task.Delay(180);
        Assert.Equal(2, fake.AlbumQueries.Count);

        // ClearFilters fires immediately without debounce delay.
        vm.ClearFiltersCommand.Execute(null);
        deadline = DateTime.UtcNow.AddMilliseconds(500);
        while (fake.AlbumQueries.Count < 3 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }
        Assert.Equal(3, fake.AlbumQueries.Count);
        Assert.False(fake.AlbumQueries[^1].FavoriteOnly);
    }

    [Fact]
    public async Task FileLoggerProvider_PersistentWriter_FlushesAndAllowsConcurrentRead()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-log-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var logPath = Path.Combine(tempDir, "test.log");
        var settings = new FileLoggerSettings(logPath)
        {
            IsEnabled = true,
            MinimumLevel = LogLevel.Information
        };

        try
        {
            using var provider = new FileLoggerProvider(settings);
            var logger = provider.CreateLogger("Phase2Test");

            // Explicit Flush() releases the handle so File.ReadAllText works on Windows.
            logger.LogInformation("first line");
            provider.Flush();
            var content1 = File.ReadAllText(logPath);
            Assert.Contains("first line", content1);

            // Continuous logging without Flush() keeps the writer open and stays readable with FileShare.ReadWrite | Delete.
            logger.LogInformation("second line");
            var content2 = string.Empty;
            var deadline = DateTime.UtcNow.AddSeconds(2);
            while (DateTime.UtcNow < deadline && !content2.Contains("second line", StringComparison.Ordinal))
            {
                await Task.Delay(15);
                if (!File.Exists(logPath))
                {
                    continue;
                }

                using var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs, Encoding.UTF8);
                content2 = sr.ReadToEnd();
            }
            Assert.Contains("first line", content2);
            Assert.Contains("second line", content2);

            logger.LogInformation("third line");
            provider.Flush();
            var content3 = File.ReadAllText(logPath);
            Assert.Contains("third line", content3);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }
}
