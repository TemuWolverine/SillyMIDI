using SillyMIDI.Configuration;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class PlayerGroupingTests : IDisposable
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
    public async Task SinglePlayer_MarksLeaderLocked_AndFiltersIncompatibleSpeakers()
    {
        var fake = new FakeMusicAssistantService
        {
            PlayersToReturn =
            [
                new Player
                {
                    PlayerId = "p_office",
                    DisplayName = "Office",
                    Available = true,
                    Powered = true,
                    VolumeLevel = 45,
                    CanGroupWith = ["p_kitchen"],
                    SupportedFeatures = [PlayerFeature.SetMembers]
                },
                new Player
                {
                    PlayerId = "p_kitchen",
                    DisplayName = "Kitchen",
                    Available = true,
                    Powered = true,
                    VolumeLevel = 30
                },
                new Player
                {
                    PlayerId = "p_patio",
                    DisplayName = "Patio",
                    Available = true,
                    Powered = true,
                    VolumeLevel = 20
                }
            ]
        };

        using var artwork = new ArtworkBytesService();
        using var config = CreateConfigService();
        config.Current.DynamicColorEnabled = false;
        using var vm = new PlaybackBarViewModel(fake, artwork, new DynamicColorService(), config);

        await vm.LoadPlayersAsync("p_office");

        var office = vm.Players.Single(p => p.PlayerId == "p_office");
        var kitchen = vm.Players.Single(p => p.PlayerId == "p_kitchen");
        var patio = vm.Players.Single(p => p.PlayerId == "p_patio");

        Assert.False(vm.IsGroupActive);
        Assert.Equal(1, vm.ActiveGroupMemberCount);
        Assert.Equal("Office", vm.SelectedPlayerLabel);

        Assert.True(office.IsInCurrentGroup);
        Assert.False(office.CanToggleGroupMembership);
        Assert.True(office.ShowIndividualVolume);

        Assert.False(kitchen.IsInCurrentGroup);
        Assert.True(kitchen.CanToggleGroupMembership);
        Assert.False(kitchen.ShowIndividualVolume);

        Assert.False(patio.IsInCurrentGroup);
        Assert.False(patio.CanToggleGroupMembership);

        vm.VolumeLevel = 60;
        Assert.Contains(("p_office", 60), fake.VolumeCalls);
        Assert.Empty(fake.GroupVolumeCalls);
    }

    [Fact]
    public async Task ToggleGroupMembership_CallsAddAndRemoveCommands()
    {
        var fake = new FakeMusicAssistantService
        {
            PlayersToReturn =
            [
                new Player
                {
                    PlayerId = "p_living",
                    DisplayName = "Living Room",
                    Available = true,
                    GroupMembers = ["p_living", "p_dining"],
                    CanGroupWith = ["p_kitchen"],
                    SupportedFeatures = [PlayerFeature.SetMembers]
                },
                new Player
                {
                    PlayerId = "p_dining",
                    DisplayName = "Dining",
                    Available = true,
                    SyncedTo = "p_living"
                },
                new Player
                {
                    PlayerId = "p_kitchen",
                    DisplayName = "Kitchen",
                    Available = true
                }
            ]
        };

        using var artwork = new ArtworkBytesService();
        using var config = CreateConfigService();
        config.Current.DynamicColorEnabled = false;
        using var vm = new PlaybackBarViewModel(fake, artwork, new DynamicColorService(), config);

        await vm.LoadPlayersAsync("p_living");

        var dining = vm.Players.Single(p => p.PlayerId == "p_dining");
        var kitchen = vm.Players.Single(p => p.PlayerId == "p_kitchen");

        Assert.True(dining.IsInCurrentGroup);
        Assert.True(dining.CanToggleGroupMembership);
        Assert.False(kitchen.IsInCurrentGroup);
        Assert.True(kitchen.CanToggleGroupMembership);

        await vm.TogglePlayerGroupMembershipCommand.ExecuteAsync(kitchen);
        Assert.Equal([("p_living", "p_kitchen")], fake.AddedToGroupCalls);

        await vm.TogglePlayerGroupMembershipCommand.ExecuteAsync(dining);
        Assert.Equal([("p_living", "p_dining")], fake.RemovedFromGroupCalls);
    }

    [Fact]
    public async Task GroupPlayer_RoutesOverallAndIndividualVolumeAndMute_WithoutEchoingServerUpdates()
    {
        var fake = new FakeMusicAssistantService
        {
            PlayersToReturn =
            [
                new Player
                {
                    PlayerId = "g_downstairs",
                    DisplayName = "Downstairs",
                    Type = PlayerType.Group,
                    Available = true,
                    GroupMembers = ["p_kitchen", "p_living"],
                    StaticGroupMembers = ["p_kitchen"],
                    GroupVolume = 55,
                    GroupVolumeMuted = false
                },
                new Player
                {
                    PlayerId = "p_kitchen",
                    DisplayName = "Kitchen",
                    Available = true,
                    ActiveGroup = "g_downstairs",
                    VolumeLevel = 40,
                    VolumeMuted = false
                },
                new Player
                {
                    PlayerId = "p_living",
                    DisplayName = "Living Room",
                    Available = true,
                    ActiveGroup = "g_downstairs",
                    VolumeLevel = 70,
                    VolumeMuted = false
                }
            ]
        };

        using var artwork = new ArtworkBytesService();
        using var config = CreateConfigService();
        config.Current.DynamicColorEnabled = false;
        using var vm = new PlaybackBarViewModel(fake, artwork, new DynamicColorService(), config);

        await vm.LoadPlayersAsync("g_downstairs");

        Assert.True(vm.IsGroupActive);
        Assert.Equal(2, vm.ActiveGroupMemberCount);
        Assert.Equal("Downstairs", vm.SelectedPlayerLabel);
        Assert.Equal(55, vm.VolumeLevel);
        Assert.Equal("2 speakers", vm.ActiveGroupMembersLabel);

        var kitchen = vm.Players.Single(p => p.PlayerId == "p_kitchen");
        var living = vm.Players.Single(p => p.PlayerId == "p_living");

        Assert.True(kitchen.IsInCurrentGroup);
        Assert.False(kitchen.CanToggleGroupMembership); // static group member
        Assert.True(living.IsInCurrentGroup);
        Assert.True(living.CanToggleGroupMembership);

        // Server update should NOT echo back as a volume command.
        fake.RaisePlayerUpdated(new Player
        {
            PlayerId = "p_living",
            DisplayName = "Living Room",
            Available = true,
            ActiveGroup = "g_downstairs",
            VolumeLevel = 65,
            VolumeMuted = false
        });
        Assert.Empty(fake.VolumeCalls);
        Assert.Equal(65, living.VolumeLevel);

        // Main bar slider & mute control group volume/mute.
        vm.VolumeLevel = 80;
        await vm.ToggleMuteCommand.ExecuteAsync(null);
        Assert.Equal([("g_downstairs", 80)], fake.GroupVolumeCalls);
        Assert.Equal([("g_downstairs", true)], fake.GroupMuteCalls);

        // Individual member slider & mute control only that speaker.
        living.VolumeLevel = 35;
        await vm.TogglePlayerMuteCommand.ExecuteAsync(kitchen);
        Assert.Equal([("p_living", 35)], fake.VolumeCalls);
        Assert.Equal([("p_kitchen", true)], fake.MuteCalls);
    }

    [Fact]
    public async Task SyncGroup_UpdatesSelectedLabelLive_WhenMembersJoinOrLeave()
    {
        var fake = new FakeMusicAssistantService
        {
            PlayersToReturn =
            [
                new Player
                {
                    PlayerId = "p_office",
                    DisplayName = "Office",
                    Available = true,
                    VolumeLevel = 50,
                    GroupVolume = 50,
                    GroupMembers = ["p_office"]
                },
                new Player
                {
                    PlayerId = "p_kitchen",
                    DisplayName = "Kitchen",
                    Available = true,
                    VolumeLevel = 40
                }
            ]
        };

        using var artwork = new ArtworkBytesService();
        using var config = CreateConfigService();
        config.Current.DynamicColorEnabled = false;
        using var vm = new PlaybackBarViewModel(fake, artwork, new DynamicColorService(), config);

        await vm.LoadPlayersAsync("p_office");
        Assert.False(vm.IsGroupActive);
        Assert.Equal("Office", vm.SelectedPlayerLabel);

        fake.RaisePlayerUpdated(new Player
        {
            PlayerId = "p_office",
            DisplayName = "Office",
            Available = true,
            VolumeLevel = 50,
            GroupVolume = 48,
            GroupMembers = ["p_office", "p_kitchen"]
        });

        Assert.True(vm.IsGroupActive);
        Assert.Equal(2, vm.ActiveGroupMemberCount);
        Assert.Equal("Office +1", vm.SelectedPlayerLabel);
        Assert.Equal(48, vm.VolumeLevel);
    }
}
