using SillyMIDI.Configuration;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class ViewModelTests
{
    private static AppConfigService CreateConfigService()
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}", "config.json");
        return new AppConfigService(new AppConfigStore(tempPath));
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
        var fake = new FakeMusicAssistantService();
        using var artworkBytes = new ArtworkBytesService();
        var dynamicColor = new DynamicColorService();
        using var configService = CreateConfigService();
        configService.Current.DynamicColorEnabled = false;
        using var vm = new PlaybackBarViewModel(fake, artworkBytes, dynamicColor, configService);

        await vm.LoadPlayersAsync();
        await vm.PlayPauseCommand.ExecuteAsync(null);
        await vm.CycleRepeatCommand.ExecuteAsync(null);

        Assert.True(vm.HasSelectedPlayer);
        Assert.Equal("Living Room", vm.SelectedPlayerLabel);
        Assert.True(fake.PlayPauseCalled);
        Assert.Equal(RepeatMode.All, fake.LastRepeatMode);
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
        await Task.Delay(50);

        Assert.Equal([0.1, 0.5, 0.9, 0.3], vm.WaveformPeaks);
        Assert.Single(fake.WaveformCalls);
        Assert.Equal(("trk-1", "tidal--abc"), fake.WaveformCalls[0]);
        Assert.Equal(25.0, vm.ProgressPercent, precision: 3);

        fake.RaiseQueueUpdated(queue);
        await Task.Delay(50);
        Assert.Single(fake.WaveformCalls);

        await vm.CommitSeekPercentCommand.ExecuteAsync(50.0);
        Assert.Equal(100, fake.LastSeekPositionSeconds);
    }
}
