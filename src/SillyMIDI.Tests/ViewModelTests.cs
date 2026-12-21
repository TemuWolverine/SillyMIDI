using SillyMIDI.Configuration;
using SillyMIDI.MusicAssistant.Events;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class ViewModelTests : IDisposable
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

    [Fact]
    public async Task LoginViewModel_EmitsToken_OnSuccess_AndClearsPassword()
    {
        var fake = new FakeMusicAssistantService();
        string? authedServer = null;
        string? authedToken = null;
        var vm = new LoginViewModel(fake)
        {
            ServerUrl = "10.0.1.20:8095",
            Username = "ok",
            Password = "secret"
        };
        vm.Authenticated += (s, t) => { authedServer = s; authedToken = t; };

        await vm.SignInCommand.ExecuteAsync(null);

        Assert.Equal("10.0.1.20:8095", authedServer);
        Assert.Equal("token-xyz", authedToken);
        Assert.Empty(vm.Password);
        Assert.False(vm.HasError);
    }

    [Fact]
    public async Task PlaybackBarViewModel_LoadsPlayers_AndSendsCommands()
    {
        var fake = new FakeMusicAssistantService
        {
            ActiveQueueToReturn = new PlayerQueue { QueueId = "q1", Items = 1, ShuffleEnabled = false, RepeatMode = RepeatMode.Off }
        };
        using var artworkBytes = new ArtworkBytesService();
        var dynamicColor = new DynamicColorService();
        using var configService = CreateConfigService();
        configService.Current.DynamicColorEnabled = false;
        using var vm = new PlaybackBarViewModel(fake, artworkBytes, dynamicColor, configService);

        await vm.LoadPlayersAsync();
        Assert.True(vm.CanControlPlayback);
        await vm.PlayPauseCommand.ExecuteAsync(null);
        await vm.CycleRepeatCommand.ExecuteAsync(null);

        Assert.True(vm.HasSelectedPlayer);
        Assert.Equal("Living Room", vm.SelectedPlayerLabel);
        Assert.True(fake.PlayPauseCalled);
        Assert.Equal(RepeatMode.All, fake.LastRepeatMode);
    }

    [Fact]
    public async Task PlaybackBarViewModel_DisablesPlaybackCommands_WhenQueueIsEmpty()
    {
        var fake = new FakeMusicAssistantService
        {
            ActiveQueueToReturn = new PlayerQueue { QueueId = "q1", Items = 0, CurrentItem = null }
        };
        using var artworkBytes = new ArtworkBytesService();
        var dynamicColor = new DynamicColorService();
        using var configService = CreateConfigService();
        configService.Current.DynamicColorEnabled = false;
        using var vm = new PlaybackBarViewModel(fake, artworkBytes, dynamicColor, configService);

        await vm.LoadPlayersAsync();
        Assert.False(vm.CanControlPlayback);

        await vm.PlayPauseCommand.ExecuteAsync(null);
        Assert.False(fake.PlayPauseCalled);
    }

    [Fact]
    public async Task PlaybackBarViewModel_FiltersOutOfflineAndHiddenPlayers_AndUpdatesLive()
    {
        var fake = new FakeMusicAssistantService
        {
            PlayersToReturn =
            [
                new Player { PlayerId = "p_online", DisplayName = "Kitchen", Available = true, HideInUi = false },
                new Player { PlayerId = "p_offline", DisplayName = "Garage", Available = false, HideInUi = false },
                new Player { PlayerId = "p_hidden", DisplayName = "Hidden", Available = true, HideInUi = true }
            ]
        };
        using var artworkBytes = new ArtworkBytesService();
        var dynamicColor = new DynamicColorService();
        using var configService = CreateConfigService();
        configService.Current.DynamicColorEnabled = false;
        using var vm = new PlaybackBarViewModel(fake, artworkBytes, dynamicColor, configService);

        await vm.LoadPlayersAsync();
        Assert.Single(vm.Players);
        Assert.Equal("p_online", vm.Players[0].PlayerId);

        fake.RaisePlayerUpdated(new Player { PlayerId = "p_online", DisplayName = "Kitchen", Available = false, HideInUi = false });
        Assert.Empty(vm.Players);
        Assert.False(vm.HasSelectedPlayer);

        fake.RaisePlayerUpdated(new Player { PlayerId = "p_online", DisplayName = "Kitchen", Available = true, HideInUi = false });
        fake.RaisePlayerUpdated(new Player { PlayerId = "p_alpha", DisplayName = "Bedroom", Available = true, HideInUi = false });
        Assert.Equal(["p_alpha", "p_online"], vm.Players.Select(p => p.PlayerId).ToArray());
    }

    [Fact]
    public async Task PlaybackBarViewModel_LoadsWaveformOnce_AndSeeksByPercent()
    {
        var trackItem = new QueuedItem
        {
            QueueItemId = "qi1",
            Name = "Test Track",
            Duration = 200,
            StreamDetails = new Streamdetails { ItemId = "trk-1", Provider = "tidal--abc" },
            MediaItem = new MediaItem { ItemId = "trk-1", Provider = "library", Name = "Test Track" }
        };
        var queue = new PlayerQueue
        {
            QueueId = "q1",
            ElapsedTime = 50,
            CurrentItem = trackItem
        };
        var fake = new FakeMusicAssistantService
        {
            ActiveQueueToReturn = queue,
            WaveformToReturn = [0.1, 0.5, 0.9, 0.3]
        };

        using var artworkBytes = new ArtworkBytesService();
        var dynamicColor = new DynamicColorService();
        using var configService = CreateConfigService();
        configService.Current.DynamicColorEnabled = false;
        using var vm = new PlaybackBarViewModel(fake, artworkBytes, dynamicColor, configService);

        await vm.LoadPlayersAsync();
        await TestHelpers.WaitUntilAsync(() => vm.WaveformPeaks is { Count: 4 });

        Assert.Equal([0.1, 0.5, 0.9, 0.3], vm.WaveformPeaks);
        Assert.Single(fake.WaveformCalls);
        Assert.Equal(("trk-1", "tidal--abc"), fake.WaveformCalls[0]);
        Assert.Equal(25.0, vm.ProgressPercent, precision: 3);

        fake.RaiseQueueUpdated(queue);
        await Task.Delay(30);
        Assert.Single(fake.WaveformCalls);

        await vm.CommitSeekPercentCommand.ExecuteAsync(50.0);
        Assert.Equal(100, fake.LastSeekPositionSeconds);
    }

    [Fact]
    public async Task PlaybackBarViewModel_RetriesWaveformAfterDelay_WhenInitialFetchHasNoData()
    {
        var trackItem = new QueuedItem
        {
            QueueItemId = "qi1",
            Name = "First Play Track",
            Duration = 200,
            StreamDetails = new Streamdetails { ItemId = "trk-first", Provider = "tidal--abc" },
            MediaItem = new MediaItem { ItemId = "trk-first", Provider = "library", Name = "First Play Track" }
        };
        var queue = new PlayerQueue
        {
            QueueId = "q1",
            ElapsedTime = 0,
            CurrentItem = trackItem
        };
        var waveformReady = false;
        var fake = new FakeMusicAssistantService
        {
            ActiveQueueToReturn = queue,
            WaveformProvider = (_, _, _) => waveformReady ? [0.2, 0.7, 0.4] : null
        };

        using var artworkBytes = new ArtworkBytesService();
        var dynamicColor = new DynamicColorService();
        using var configService = CreateConfigService();
        configService.Current.DynamicColorEnabled = false;
        using var vm = new PlaybackBarViewModel(fake, artworkBytes, dynamicColor, configService)
        {
            WaveformRetryDelay = TimeSpan.FromMilliseconds(40)
        };

        await vm.LoadPlayersAsync();
        Assert.Null(vm.WaveformPeaks);
        var initialCallCount = fake.WaveformCalls.Count;
        Assert.Equal(2, initialCallCount);

        waveformReady = true;
        await TestHelpers.WaitUntilAsync(() => fake.WaveformCalls.Count == initialCallCount + 1 && vm.WaveformPeaks is { Count: 3 });

        Assert.Equal(initialCallCount + 1, fake.WaveformCalls.Count);
        Assert.Equal(("trk-first", "tidal--abc"), fake.WaveformCalls[^1]);
        Assert.Equal([0.2, 0.7, 0.4], vm.WaveformPeaks);
    }

    [Fact]
    public async Task PlaybackBarViewModel_CancelsPendingWaveformRetry_WhenTrackChanges()
    {
        var track1 = new QueuedItem
        {
            QueueItemId = "qi1",
            Name = "Track One",
            Duration = 180,
            StreamDetails = new Streamdetails { ItemId = "trk-1", Provider = "tidal--abc" },
            MediaItem = new MediaItem { ItemId = "trk-1", Provider = "library", Name = "Track One" }
        };
        var track2 = new QueuedItem
        {
            QueueItemId = "qi2",
            Name = "Track Two",
            Duration = 180,
            StreamDetails = new Streamdetails { ItemId = "trk-2", Provider = "tidal--abc" },
            MediaItem = new MediaItem { ItemId = "trk-2", Provider = "library", Name = "Track Two" }
        };
        var fake = new FakeMusicAssistantService
        {
            ActiveQueueToReturn = new PlayerQueue { QueueId = "q1", ElapsedTime = 0, CurrentItem = track1 },
            WaveformProvider = (itemId, _, _) => itemId == "trk-1" ? null : [0.9, 0.6]
        };

        using var artworkBytes = new ArtworkBytesService();
        var dynamicColor = new DynamicColorService();
        using var configService = CreateConfigService();
        configService.Current.DynamicColorEnabled = false;
        using var vm = new PlaybackBarViewModel(fake, artworkBytes, dynamicColor, configService)
        {
            WaveformRetryDelay = TimeSpan.FromMilliseconds(80)
        };

        await vm.LoadPlayersAsync();
        var track1InitialCalls = fake.WaveformCalls.Count(c => c.ItemId == "trk-1");
        Assert.Equal(2, track1InitialCalls);

        fake.RaiseQueueUpdated(new PlayerQueue { QueueId = "q1", ElapsedTime = 0, CurrentItem = track2 });
        await TestHelpers.WaitUntilAsync(() => fake.WaveformCalls.Count(c => c.ItemId == "trk-2") == 1 && vm.WaveformPeaks is { Count: 2 });
        await Task.Delay(110);

        Assert.Equal(track1InitialCalls, fake.WaveformCalls.Count(c => c.ItemId == "trk-1"));
        Assert.Equal(1, fake.WaveformCalls.Count(c => c.ItemId == "trk-2"));
        Assert.Equal([0.9, 0.6], vm.WaveformPeaks);
    }

    [Fact]
    public void MusicAssistantService_DispatchWsEvent_IgnoresPlayerConfigUpdated_AndRoutesPlayerLifecycleEvents()
    {
        using var service = new MusicAssistantService();
        var updated = new List<Player>();
        var removed = new List<string>();
        service.PlayerUpdated += p => updated.Add(p);
        service.PlayerRemoved += id => removed.Add(id);

        service.DispatchWsEvent(new PlayerEventResponse
        {
            EventName = EventType.PlayerConfigUpdated,
            ObjectId = "p1",
            Data = new Player { PlayerId = "p1", Available = false }
        });

        Assert.Empty(updated);
        Assert.Empty(removed);

        service.DispatchWsEvent(new PlayerEventResponse
        {
            EventName = EventType.PlayerAdded,
            ObjectId = "p1",
            Data = new Player { PlayerId = "p1", Available = true }
        });
        service.DispatchWsEvent(new PlayerEventResponse
        {
            EventName = EventType.PlayerUpdated,
            ObjectId = "p1",
            Data = new Player { PlayerId = "p1", Available = true }
        });
        service.DispatchWsEvent(new PlayerEventResponse
        {
            EventName = EventType.PlayerRemoved,
            ObjectId = "p1"
        });

        Assert.Equal(2, updated.Count);
        Assert.Equal(["p1"], removed);
    }

    [Fact]
    public async Task PlaybackBarViewModel_AutoReselectsPreferredPlayer_WhenItReconnects()
    {
        var fake = new FakeMusicAssistantService
        {
            PlayersToReturn =
            [
                new Player { PlayerId = "p_sillymidi", DisplayName = "SillyMIDI", Available = true, HideInUi = false }
            ]
        };
        using var artworkBytes = new ArtworkBytesService();
        var dynamicColor = new DynamicColorService();
        using var configService = CreateConfigService();
        configService.Current.DynamicColorEnabled = false;
        using var vm = new PlaybackBarViewModel(fake, artworkBytes, dynamicColor, configService);

        await vm.LoadPlayersAsync("p_sillymidi");
        Assert.True(vm.HasSelectedPlayer);
        Assert.Equal("SillyMIDI", vm.SelectedPlayerLabel);

        fake.RaisePlayerUpdated(new Player { PlayerId = "p_sillymidi", DisplayName = "SillyMIDI", Available = false, HideInUi = false });
        Assert.False(vm.HasSelectedPlayer);
        Assert.Equal("No player", vm.SelectedPlayerLabel);

        fake.RaisePlayerUpdated(new Player { PlayerId = "p_sillymidi", DisplayName = "SillyMIDI", Available = true, HideInUi = false });
        await TestHelpers.WaitUntilAsync(() => vm.HasSelectedPlayer);

        Assert.True(vm.HasSelectedPlayer);
        Assert.Equal("p_sillymidi", vm.SelectedPlayer?.PlayerId);
        Assert.Equal("SillyMIDI", vm.SelectedPlayerLabel);
    }
}
