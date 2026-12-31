using System.Text.Json;
using SillyMIDI.Configuration;
using SillyMIDI.Logging;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class NowPlayingViewModelTests
{
    [Fact]
    public void LrcParser_ParsesSyncedLyrics_MultiTimestamps_Offset_AndFindsActiveLine()
    {
        const string lrc = """
            [ti:Sample Song]
            [ar:Sample Artist]
            [offset:500]
            [00:10.00]First line
            [00:15.25][00:30.00]Repeated <00:15.80>chorus
            [00:22.00]Second verse
            """;

        Assert.True(LrcParser.HasTimestamps(lrc));
        Assert.False(LrcParser.HasTimestamps("Just plain text lyrics"));

        var lines = LrcParser.ParseLrc(lrc);
        Assert.Equal(4, lines.Count);

        // Chronological order with +500ms offset applied and enhanced word tag stripped.
        Assert.Equal(TimeSpan.FromMilliseconds(10500), lines[0].Timestamp);
        Assert.Equal("First line", lines[0].Text);
        Assert.Equal(TimeSpan.FromMilliseconds(15750), lines[1].Timestamp);
        Assert.Equal("Repeated chorus", lines[1].Text);
        Assert.Equal(TimeSpan.FromMilliseconds(22500), lines[2].Timestamp);
        Assert.Equal("Second verse", lines[2].Text);
        Assert.Equal(TimeSpan.FromMilliseconds(30500), lines[3].Timestamp);
        Assert.Equal("Repeated chorus", lines[3].Text);

        Assert.Equal(-1, LrcParser.FindActiveLineIndex(lines, TimeSpan.FromSeconds(5)));
        Assert.Equal(0, LrcParser.FindActiveLineIndex(lines, TimeSpan.FromSeconds(12)));
        Assert.Equal(1, LrcParser.FindActiveLineIndex(lines, TimeSpan.FromSeconds(18)));
        Assert.Equal(2, LrcParser.FindActiveLineIndex(lines, TimeSpan.FromSeconds(25)));
        Assert.Equal(3, LrcParser.FindActiveLineIndex(lines, TimeSpan.FromSeconds(35)));
    }

    [Fact]
    public void MusicAssistantService_ParseLyricsJsonElement_HandlesTupleAndObjectShapes()
    {
        using var tupleDoc = JsonDocument.Parse("""["plain text", "[00:01.00]synced line"]""");
        var tupleResult = MusicAssistantService.ParseLyricsJsonElement(tupleDoc.RootElement);
        Assert.NotNull(tupleResult);
        Assert.Equal("plain text", tupleResult!.PlainLyrics);
        Assert.Equal("[00:01.00]synced line", tupleResult.SyncedLrcLyrics);

        using var objDoc = JsonDocument.Parse("""{"lyrics":"only plain","lrc_lyrics":null}""");
        var objResult = MusicAssistantService.ParseLyricsJsonElement(objDoc.RootElement);
        Assert.NotNull(objResult);
        Assert.Equal("only plain", objResult!.PlainLyrics);
        Assert.Null(objResult.SyncedLrcLyrics);

        using var emptyDoc = JsonDocument.Parse("""[null, null]""");
        Assert.Null(MusicAssistantService.ParseLyricsJsonElement(emptyDoc.RootElement));
    }

    [Fact]
    public void TrackMetadataFormatter_ExtractsYearGenresAndQualityTags()
    {
        var hiResItem = new QueuedItem
        {
            StreamDetails = new Streamdetails
            {
                AudioFormat = new AudioFormat
                {
                    CodecType = "flac",
                    BitDepth = 24,
                    SampleRate = 96000,
                    Channels = 2
                }
            }
        };

        var hiResTrack = new Track
        {
            Name = "Hi-Res Track",
            Metadata = new Metadata
            {
                ReleaseDate = "1996-09-17",
                Genres = ["Alternative Rock", "rock", "alternative rock", "  Indie  "],
                Explicit = true
            }
        };

        Assert.Equal("1996", TrackMetadataFormatter.ExtractYearText(hiResTrack, null));
        Assert.Equal(["Alternative Rock", "rock", "Indie"], TrackMetadataFormatter.ExtractGenres(hiResTrack, null));
        Assert.Equal(
            ["FLAC", "Hi-Res", "24-bit", "96 kHz", "Explicit"],
            TrackMetadataFormatter.BuildQualityTags(hiResItem, hiResTrack));

        var cdItem = new QueuedItem
        {
            StreamDetails = new Streamdetails
            {
                AudioFormat = new AudioFormat
                {
                    CodecType = "flac",
                    BitDepth = 16,
                    SampleRate = 44100
                }
            }
        };

        Assert.Equal(
            ["FLAC", "Lossless", "16-bit", "44.1 kHz"],
            TrackMetadataFormatter.BuildQualityTags(cdItem, null));

        var mp3Item = new QueuedItem
        {
            StreamDetails = new Streamdetails
            {
                AudioFormat = new AudioFormat
                {
                    ContentType = "audio/mpeg",
                    SampleRate = 48000,
                    BitRate = 320
                }
            }
        };

        Assert.Equal(
            ["MP3", "48 kHz", "320 kbps"],
            TrackMetadataFormatter.BuildQualityTags(mp3Item, null));
    }

    [Fact]
    public async Task NowPlayingViewModel_LoadsTrackDetails_Queue_AndHighlightsSyncedLyricsInTime()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            var fakeService = new FakeMusicAssistantService();
            var artist = new Artist { ItemId = "a1", Provider = "library", Name = "CAKE" };
            var album = new Album { ItemId = "al1", Provider = "library", Name = "Fashion Nugget", Year = 1996 };
            var mediaItem = new MediaItem
            {
                ItemId = "t1",
                Provider = "library",
                Name = "The Distance",
                MediaType = MediaType.Track,
                Artists = [artist],
                Album = album,
                Duration = 180
            };

            var q1 = new QueuedItem
            {
                QueueItemId = "qi-1",
                QueueId = "q1",
                Index = 0,
                Name = "The Distance",
                MediaItem = mediaItem,
                Duration = 180,
                StreamDetails = new Streamdetails
                {
                    AudioFormat = new AudioFormat { CodecType = "flac", BitDepth = 16, SampleRate = 44100 }
                }
            };
            var q2 = new QueuedItem
            {
                QueueItemId = "qi-2",
                QueueId = "q1",
                Index = 1,
                Name = "Short Skirt/Long Jacket",
                Duration = 204
            };

            fakeService.ActiveQueueToReturn = new PlayerQueue
            {
                QueueId = "q1",
                CurrentIndex = 0,
                CurrentItem = q1,
                ElapsedTime = 0
            };
            fakeService.QueueItemsToReturn = [q1, q2];
            fakeService.TrackToReturn = new Track
            {
                ItemId = "t1",
                Provider = "library",
                Name = "The Distance",
                Artists = [artist],
                Album = album,
                Year = 1996,
                Metadata = new Metadata
                {
                    Genres = ["Alternative Rock", "Funk Rock"]
                }
            };
            fakeService.TrackLyricsToReturn = new TrackLyricsResult(
                null,
                "[00:05.00]Reluctantly crouched\n[00:12.00]At the starting line\n[00:20.00]Engines pumping");

            using var configService = new AppConfigService(new AppConfigStore(tempPath));
            var artwork = new ArtworkBytesService();
            var dynamicColor = new DynamicColorService();
            var nav = new FakeNavigationService();
            using var playbackBar = new PlaybackBarViewModel(fakeService, artwork, dynamicColor, configService);
            using var nowPlaying = new NowPlayingViewModel(fakeService, playbackBar, nav);

            await playbackBar.LoadPlayersAsync();
            await nowPlaying.InitializeAsync();
            await TestHelpers.WaitUntilAsync(() => nowPlaying.QueueItems.Count == 2 && nowPlaying.TrackTitle == "The Distance");

            Assert.Equal("The Distance", nowPlaying.TrackTitle);
            Assert.Equal("CAKE", nowPlaying.ArtistName);
            Assert.Equal("Fashion Nugget · 1996", nowPlaying.AlbumAndYearText);
            Assert.Equal(["Alternative Rock", "Funk Rock"], nowPlaying.Genres);
            Assert.Contains("FLAC", nowPlaying.QualityTags);
            Assert.Contains("Lossless", nowPlaying.QualityTags);

            Assert.Equal(2, nowPlaying.QueueItems.Count);
            Assert.True(nowPlaying.QueueItems[0].IsCurrent);
            Assert.False(nowPlaying.QueueItems[1].IsCurrent);

            await nowPlaying.PlayQueueItemCommand.ExecuteAsync(nowPlaying.QueueItems[1]);
            Assert.Equal([("q1", "qi-2")], fakeService.PlayedQueueItems);

            // Switch to Lyrics tab -> triggers API lookup and syncs highlight with elapsed time.
            nowPlaying.SelectLyricsTabCommand.Execute(null);
            await TestHelpers.WaitUntilAsync(() => nowPlaying.HasLyrics && fakeService.GetTrackLyricsCallCount == 1);

            Assert.True(nowPlaying.ShowLyrics);
            Assert.True(nowPlaying.HasLyrics);
            Assert.True(nowPlaying.IsSyncedLyrics);
            Assert.Equal(1, fakeService.GetTrackLyricsCallCount);
            Assert.Equal(3, nowPlaying.LyricLines.Count);
            Assert.Equal(-1, nowPlaying.ActiveLyricIndex);

            var indexEvents = new List<int>();
            nowPlaying.ActiveLyricIndexChanged += i => indexEvents.Add(i);

            playbackBar.ElapsedSeconds = 6;
            Assert.Equal(0, nowPlaying.ActiveLyricIndex);
            Assert.True(nowPlaying.LyricLines[0].IsActive);
            Assert.False(nowPlaying.LyricLines[1].IsActive);

            playbackBar.ElapsedSeconds = 15;
            Assert.Equal(1, nowPlaying.ActiveLyricIndex);
            Assert.True(nowPlaying.LyricLines[0].IsPast);
            Assert.False(nowPlaying.LyricLines[0].IsActive);
            Assert.True(nowPlaying.LyricLines[1].IsActive);
            Assert.Equal([0, 1], indexEvents);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task PlaybackBar_OpenNowPlayingCommand_NavigatesMainWindowToNowPlaying()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            await new AppConfigStore(tempPath).SaveAsync(new AppConfig
            {
                ServerUrl = "10.0.1.20:8095",
                AuthToken = "tok-123",
                AutoCheckForUpdates = false
            });

            using var configService = new AppConfigService(new AppConfigStore(tempPath));
            var fakeService = new FakeMusicAssistantService();
            var artwork = new ArtworkBytesService();
            var theme = new ThemeService();
            var dynamicColor = new DynamicColorService();
            var nav = new FakeNavigationService();
            var login = new LoginViewModel(fakeService);
            var playbackBar = new PlaybackBarViewModel(fakeService, artwork, dynamicColor, configService);
            var logSettings = new FileLoggerSettings(Path.Combine(tempDir, "sillymidi.log"));
            var settings = new SettingsViewModel(new FakeUpdateService(), configService, theme, logSettings, new FakeLogFileLauncher());
            var libraryFactory = new LibraryPageFactory(
                () => new HomeViewModel(fakeService, nav),
                () => new SearchViewModel(fakeService, nav),
                () => new ArtistsViewModel(fakeService, nav),
                () => new AlbumsViewModel(fakeService, nav),
                () => new TracksViewModel(fakeService, nav),
                () => new PlaylistsViewModel(fakeService, nav),
                () => new AudiobooksViewModel(fakeService, nav),
                () => new PodcastsViewModel(fakeService, nav),
                () => new RadioViewModel(fakeService, nav),
                () => new GenresViewModel(fakeService, nav));

            using var vm = new MainWindowViewModel(
                configService,
                fakeService,
                theme,
                dynamicColor,
                new FakeUpdateService(),
                nav,
                login,
                playbackBar,
                settings,
                libraryFactory);
            using (configService)
            using (artwork)
            using (playbackBar)
            {
                await vm.InitializeAsync();
                Assert.True(vm.IsAuthenticated);

                playbackBar.OpenNowPlayingCommand.Execute(null);
                Assert.Same(vm.NowPlaying, vm.CurrentPage);
                Assert.True(vm.CanGoBack);
                Assert.False(vm.IsSettingsSelected);
                Assert.Null(vm.ActiveDestination);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task NowPlayingViewModel_SplitsQueueByPositionRelativeToCurrentItem_EvenWhenItemIndexesAreZero()
    {
        var service = new FakeMusicAssistantService();
        var currentItem = new QueuedItem { QueueItemId = "q-2", Name = "Current", Index = 0 };
        service.ActiveQueueToReturn = new PlayerQueue
        {
            QueueId = "q1",
            CurrentIndex = 5,
            CurrentItem = currentItem
        };
        service.QueueItemsToReturn =
        [
            new QueuedItem { QueueItemId = "q-1", Name = "Played 1", Index = 0 },
            currentItem,
            new QueuedItem { QueueItemId = "q-3", Name = "Up Next 1", Index = 0 },
            new QueuedItem { QueueItemId = "q-4", Name = "Up Next 2", Index = 0 }
        ];

        using var tempDir = new TempDirectory();
        using var configService = new AppConfigService(new AppConfigStore(tempDir.FilePath("config.json")));
        using var artwork = new ArtworkBytesService();
        using var playbackBar = new PlaybackBarViewModel(service, artwork, new DynamicColorService(), configService);
        await playbackBar.LoadPlayersAsync();

        var nav = new FakeNavigationService();
        using var vm = new NowPlayingViewModel(service, playbackBar, nav);
        await vm.InitializeAsync();

        Assert.Single(vm.PlayedQueueItems);
        Assert.Equal("q-1", vm.PlayedQueueItems[0].QueueItemId);
        Assert.True(vm.PlayedQueueItems[0].IsPlayed);

        Assert.Equal(3, vm.ActiveQueueItems.Count);
        Assert.Equal("q-2", vm.ActiveQueueItems[0].QueueItemId);
        Assert.True(vm.ActiveQueueItems[0].IsCurrent);
        Assert.False(vm.ActiveQueueItems[0].IsPlayed);
        Assert.Equal("q-3", vm.ActiveQueueItems[1].QueueItemId);
        Assert.False(vm.ActiveQueueItems[1].IsPlayed);
        Assert.True(vm.ActiveQueueItems[1].IsNext);
        Assert.Equal("q-4", vm.ActiveQueueItems[2].QueueItemId);
        Assert.False(vm.ActiveQueueItems[2].IsPlayed);
    }
}
