using SillyMIDI.Configuration;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class Phase2OptimizationTests : IDisposable
{
    private readonly List<TempDirectory> _tempDirs = [];

    private AppConfigService CreateConfigService()
    {
        var tempDir = new TempDirectory();
        _tempDirs.Add(tempDir);
        return new AppConfigService(new AppConfigStore(tempDir.FilePath("config.json")));
    }

    public void Dispose()
    {
        foreach (var dir in _tempDirs)
        {
            dir.Dispose();
        }
    }

    private sealed class TestableNavigationService : INavigationService
    {
        public PageViewModelBase? CurrentPage { get; private set; }
        public bool CanGoBack => false;
        public bool CanGoForward => false;
        public event Action? StateChanged;
        public event Action<MediaItemBase>? FavoriteChanged { add { } remove { } }

        public void SetPage(PageViewModelBase? page)
        {
            CurrentPage = page;
            StateChanged?.Invoke();
        }

        public void NavigateTo(PageViewModelBase page, bool initialize = true) => SetPage(page);
        public void Push(PageViewModelBase page, bool initialize = true) => SetPage(page);
        public void GoBack() => SetPage(null);
        public void GoForward() => SetPage(null);
        public void Clear() => SetPage(null);
        public void OpenArtist(Artist artist) { }
        public void OpenAlbum(Album album) { }
        public void OpenPlaylist(Playlist playlist) { }
        public void OpenGenre(Genre genre) { }
        public Task PlayItemAsync(MediaItemBase item, PlayMode mode, bool radioMode = false) => Task.CompletedTask;
        public Task ShufflePlayItemAsync(MediaItemBase item) => Task.CompletedTask;
        public Task ToggleFavoriteAsync(MediaItemBase item) => Task.CompletedTask;
    }

    [Fact]
    public void LrcParser_FindActiveLineIndex_BinarySearchHandlesBoundariesDuplicatesAndSeeking()
    {
        IReadOnlyList<LyricLine> lines =
        [
            new(TimeSpan.FromSeconds(5), "Line 0"),
            new(TimeSpan.FromSeconds(10), "Line 1"),
            new(TimeSpan.FromSeconds(10), "Line 2 dup"),
            new(TimeSpan.FromSeconds(20), "Line 3"),
            new(TimeSpan.FromSeconds(30), "Line 4")
        ];

        Assert.Equal(-1, LrcParser.FindActiveLineIndex([], TimeSpan.FromSeconds(10)));
        Assert.Equal(-1, LrcParser.FindActiveLineIndex(lines, TimeSpan.FromSeconds(0)));
        Assert.Equal(-1, LrcParser.FindActiveLineIndex(lines, TimeSpan.FromSeconds(4.99)));
        Assert.Equal(0, LrcParser.FindActiveLineIndex(lines, TimeSpan.FromSeconds(5)));
        Assert.Equal(0, LrcParser.FindActiveLineIndex(lines, TimeSpan.FromSeconds(9.99)));
        // Duplicate timestamp: returns last matching line at that timestamp.
        Assert.Equal(2, LrcParser.FindActiveLineIndex(lines, TimeSpan.FromSeconds(10)));
        Assert.Equal(2, LrcParser.FindActiveLineIndex(lines, TimeSpan.FromSeconds(15)));
        Assert.Equal(3, LrcParser.FindActiveLineIndex(lines, TimeSpan.FromSeconds(20)));
        Assert.Equal(4, LrcParser.FindActiveLineIndex(lines, TimeSpan.FromSeconds(30)));
        Assert.Equal(4, LrcParser.FindActiveLineIndex(lines, TimeSpan.FromSeconds(999)));

        // Mixed / null timestamps fall back cleanly to linear scan.
        IReadOnlyList<LyricLine> mixed =
        [
            new(null, "Header"),
            new(TimeSpan.FromSeconds(5), "First"),
            new(TimeSpan.FromSeconds(15), "Second")
        ];
        Assert.Equal(-1, LrcParser.FindActiveLineIndex(mixed, TimeSpan.FromSeconds(1)));
        Assert.Equal(1, LrcParser.FindActiveLineIndex(mixed, TimeSpan.FromSeconds(8)));
        Assert.Equal(2, LrcParser.FindActiveLineIndex(mixed, TimeSpan.FromSeconds(20)));
    }

    [Fact]
    public async Task NowPlayingViewModel_DefersNetworkCallsWhileInactive_AndFlushesOnActivation()
    {
        var fake = new FakeMusicAssistantService();
        var trackItem = new QueuedItem
        {
            QueueItemId = "qi-1",
            QueueId = "q1",
            Index = 0,
            Name = "Song One",
            Duration = 180,
            MediaItem = new MediaItem { ItemId = "t1", Provider = "library", Name = "Song One", MediaType = MediaType.Track }
        };
        fake.ActiveQueueToReturn = new PlayerQueue { QueueId = "q1", CurrentIndex = 0, CurrentItem = trackItem };
        fake.QueueItemsToReturn = [trackItem];
        fake.TrackToReturn = new Track { ItemId = "t1", Provider = "library", Name = "Song One" };

        using var artwork = new ArtworkBytesService();
        using var config = CreateConfigService();
        config.Current.DynamicColorEnabled = false;
        using var playbackBar = new PlaybackBarViewModel(fake, artwork, new DynamicColorService(), config);
        var nav = new TestableNavigationService();
        using var nowPlaying = new NowPlayingViewModel(fake, playbackBar, nav);

        // Inactive: loading players and raising queue updates should NOT hit track or queue APIs.
        await playbackBar.LoadPlayersAsync();
        fake.RaiseQueueItemsUpdated("q1");
        await Task.Delay(40);

        Assert.Equal(0, fake.GetQueueItemsCallCount);
        Assert.Equal(0, fake.GetTrackCallCount);

        // Activating Now Playing flushes dirty track & queue state.
        nav.SetPage(nowPlaying);
        await TestHelpers.WaitUntilAsync(() => fake.GetQueueItemsCallCount == 1 && fake.GetTrackCallCount == 1);

        Assert.Equal(1, fake.GetQueueItemsCallCount);
        Assert.Equal(1, fake.GetTrackCallCount);

        // Navigating away defers subsequent updates again.
        nav.SetPage(null);
        fake.RaiseQueueItemsUpdated("q1");
        await Task.Delay(40);

        Assert.Equal(1, fake.GetQueueItemsCallCount);
        Assert.Equal(1, fake.GetTrackCallCount);

        // Returning flushes the pending dirty queue update.
        nav.SetPage(nowPlaying);
        await TestHelpers.WaitUntilAsync(() => fake.GetQueueItemsCallCount == 2);

        Assert.Equal(2, fake.GetQueueItemsCallCount);
    }

    [Fact]
    public async Task NowPlayingViewModel_IncrementalLyricHighlight_HandlesStepSeekForwardSeekBackwardAndReset()
    {
        var fake = new FakeMusicAssistantService();
        var item = new QueuedItem
        {
            QueueItemId = "qi-1",
            QueueId = "q1",
            Index = 0,
            Name = "Synced Track",
            Duration = 120,
            MediaItem = new MediaItem
            {
                ItemId = "t1",
                Provider = "library",
                Name = "Synced Track",
                MediaType = MediaType.Track,
                Metadata = new Metadata
                {
                    LrcLyrics = "[00:05.00]L0\n[00:10.00]L1\n[00:15.00]L2\n[00:20.00]L3\n[00:25.00]L4"
                }
            }
        };
        fake.ActiveQueueToReturn = new PlayerQueue { QueueId = "q1", CurrentIndex = 0, CurrentItem = item };

        using var artwork = new ArtworkBytesService();
        using var config = CreateConfigService();
        config.Current.DynamicColorEnabled = false;
        using var playbackBar = new PlaybackBarViewModel(fake, artwork, new DynamicColorService(), config);
        var nav = new TestableNavigationService();
        using var nowPlaying = new NowPlayingViewModel(fake, playbackBar, nav);

        await playbackBar.LoadPlayersAsync();
        await nowPlaying.InitializeAsync();
        nowPlaying.SelectLyricsTabCommand.Execute(null);
        Assert.Equal(5, nowPlaying.LyricLines.Count);

        void AssertStates(int expectedActive)
        {
            Assert.Equal(expectedActive, nowPlaying.ActiveLyricIndex);
            for (var i = 0; i < nowPlaying.LyricLines.Count; i++)
            {
                Assert.Equal(i == expectedActive, nowPlaying.LyricLines[i].IsActive);
                Assert.Equal(expectedActive >= 0 && i < expectedActive, nowPlaying.LyricLines[i].IsPast);
            }
        }

        // Initial -> step 0 -> step 1
        playbackBar.ElapsedSeconds = 6;
        AssertStates(0);
        playbackBar.ElapsedSeconds = 11;
        AssertStates(1);

        // Forward seek 1 -> 4
        playbackBar.ElapsedSeconds = 26;
        AssertStates(4);

        // Backward seek 4 -> 1
        playbackBar.ElapsedSeconds = 12;
        AssertStates(1);

        // Reset before line 0
        playbackBar.ElapsedSeconds = 1;
        AssertStates(-1);
    }

    [Fact]
    public async Task PlaybackBarViewModel_VolumeThrottle_SendsLeadingImmediately_CoalescesRapidChanges_AndSendsFinalValue()
    {
        var fake = new FakeMusicAssistantService();
        using var artwork = new ArtworkBytesService();
        using var config = CreateConfigService();
        config.Current.DynamicColorEnabled = false;
        using var vm = new PlaybackBarViewModel(fake, artwork, new DynamicColorService(), config)
        {
            VolumeThrottleInterval = TimeSpan.FromMilliseconds(40)
        };

        await vm.LoadPlayersAsync("p1");

        // Leading edge fires synchronously.
        vm.VolumeLevel = 20;
        Assert.Equal([("p1", 20)], fake.VolumeCalls);

        // Rapid drag updates inside the throttle window coalesce to final value.
        for (var v = 21; v <= 50; v++)
        {
            vm.VolumeLevel = v;
        }
        Assert.Single(fake.VolumeCalls);

        await TestHelpers.WaitUntilAsync(() => fake.VolumeCalls.Count == 2);
        Assert.Equal([("p1", 20), ("p1", 50)], fake.VolumeCalls);
    }

    [Fact]
    public async Task PlaybackBarViewModel_VolumeOnlyPlayerUpdate_PreservesGroupSubtitle()
    {
        var fake = new FakeMusicAssistantService
        {
            PlayersToReturn =
            [
                new Player
                {
                    PlayerId = "g_home",
                    DisplayName = "Home Group",
                    Type = PlayerType.Group,
                    Available = true,
                    PlaybackState = PlaybackState.Playing,
                    GroupMembers = ["p_kitchen", "p_living"],
                    GroupVolume = 50
                },
                new Player
                {
                    PlayerId = "p_kitchen",
                    DisplayName = "Kitchen",
                    Available = true,
                    PlaybackState = PlaybackState.Playing,
                    ActiveGroup = "g_home",
                    VolumeLevel = 40
                },
                new Player
                {
                    PlayerId = "p_living",
                    DisplayName = "Living Room",
                    Available = true,
                    PlaybackState = PlaybackState.Playing,
                    ActiveGroup = "g_home",
                    VolumeLevel = 60
                }
            ]
        };

        using var artwork = new ArtworkBytesService();
        using var config = CreateConfigService();
        config.Current.DynamicColorEnabled = false;
        using var vm = new PlaybackBarViewModel(fake, artwork, new DynamicColorService(), config);

        await vm.LoadPlayersAsync("g_home");

        var kitchen = vm.Players.Single(p => p.PlayerId == "p_kitchen");
        Assert.Equal("In this group · Playing", kitchen.SubtitleText);

        // Volume-only update keeps the same group state and must preserve SubtitleText.
        fake.RaisePlayerUpdated(new Player
        {
            PlayerId = "p_kitchen",
            DisplayName = "Kitchen",
            Available = true,
            PlaybackState = PlaybackState.Playing,
            ActiveGroup = "g_home",
            VolumeLevel = 72
        });

        Assert.Equal(72, kitchen.VolumeLevel);
        Assert.Equal("In this group · Playing", kitchen.SubtitleText);
    }
}
