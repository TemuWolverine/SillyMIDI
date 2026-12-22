using SillyMIDI.Configuration;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class SleepTimerTests : IDisposable
{
    private readonly List<TempDirectory> _tempDirs = [];

    private PlaybackBarViewModel CreatePlaybackBar(FakeMusicAssistantService service)
    {
        var tempDir = new TempDirectory();
        _tempDirs.Add(tempDir);
        var configService = new AppConfigService(new AppConfigStore(tempDir.FilePath("config.json")));
        configService.Current.DynamicColorEnabled = false;
        return new PlaybackBarViewModel(service, new ArtworkBytesService(), new DynamicColorService(), configService);
    }

    public void Dispose()
    {
        foreach (var dir in _tempDirs)
        {
            dir.Dispose();
        }
    }

    [Fact]
    public async Task SetSleepTimerMinutes_CallsMusicAssistant_AndActivatesCountdown()
    {
        var fake = new FakeMusicAssistantService();
        using var vm = CreatePlaybackBar(fake);
        await vm.LoadPlayersAsync();

        await vm.SetSleepTimerMinutesAsync(15);

        var call = Assert.Single(fake.SleepTimerSetCalls);
        Assert.Equal("p1", call.PlayerId);
        Assert.Equal(900, call.Seconds);
        Assert.Equal(SleepTimerMode.Duration, call.Mode);
        Assert.True(vm.IsSleepTimerActive);
        Assert.False(string.IsNullOrWhiteSpace(vm.SleepTimerText));
    }

    [Fact]
    public async Task SetSleepTimerEndOfTrack_CallsMusicAssistantWithEndOfItemMode()
    {
        var fake = new FakeMusicAssistantService();
        using var vm = CreatePlaybackBar(fake);
        await vm.LoadPlayersAsync();

        await vm.SetSleepTimerEndOfTrackAsync();

        var call = Assert.Single(fake.SleepTimerSetCalls);
        Assert.Equal("p1", call.PlayerId);
        Assert.Null(call.Seconds);
        Assert.Equal(SleepTimerMode.EndOfItem, call.Mode);
        Assert.True(vm.IsSleepTimerActive);
        Assert.Equal("End of track", vm.SleepTimerText);
    }

    [Fact]
    public async Task CancelSleepTimer_CallsMusicAssistantClear_AndDeactivatesTimer()
    {
        var fake = new FakeMusicAssistantService();
        using var vm = CreatePlaybackBar(fake);
        await vm.LoadPlayersAsync();
        await vm.SetSleepTimerMinutesAsync(30);

        await vm.CancelSleepTimerAsync();

        Assert.Equal(["p1"], fake.SleepTimerClearCalls);
        Assert.False(vm.IsSleepTimerActive);
        Assert.Equal(string.Empty, vm.SleepTimerText);
    }

    [Fact]
    public async Task PlayerUpdated_SyncsSleepTimerFromServer()
    {
        var fake = new FakeMusicAssistantService();
        using var vm = CreatePlaybackBar(fake);
        await vm.LoadPlayersAsync();

        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeMilliseconds() / 1000.0;
        fake.RaisePlayerUpdated(new Player
        {
            PlayerId = "p1",
            DisplayName = "Living Room",
            Available = true,
            Powered = true,
            SleepTimerExpiresAt = expiresAt,
            SleepTimerMode = SleepTimerMode.Duration
        });

        Assert.True(vm.IsSleepTimerActive);
        Assert.False(string.IsNullOrWhiteSpace(vm.SleepTimerText));

        fake.RaisePlayerUpdated(new Player
        {
            PlayerId = "p1",
            DisplayName = "Living Room",
            Available = true,
            Powered = true,
            SleepTimerExpiresAt = null,
            SleepTimerMode = null
        });

        Assert.False(vm.IsSleepTimerActive);
        Assert.Equal(string.Empty, vm.SleepTimerText);
    }
}
