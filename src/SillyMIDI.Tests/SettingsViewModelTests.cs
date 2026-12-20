using SillyMIDI.Configuration;
using SillyMIDI.Platform;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class SettingsViewModelTests
{
    [Fact]
    public void ThemeSelection_InvokesCallback_AndUpdatesFlags()
    {
        var updates = new FakeUpdateService();
        var themeChanges = new List<AppThemeMode>();
        var vm = new SettingsViewModel(
            updates,
            mode => themeChanges.Add(mode),
            _ => Task.CompletedTask,
            _ => { },
            () => Task.CompletedTask);

        vm.SelectLightThemeCommand.Execute(null);
        Assert.True(vm.IsLightTheme);
        Assert.False(vm.IsDarkTheme);
        Assert.False(vm.IsSystemTheme);

        vm.SelectDarkThemeCommand.Execute(null);
        Assert.True(vm.IsDarkTheme);

        vm.SelectSystemThemeCommand.Execute(null);
        Assert.True(vm.IsSystemTheme);

        Assert.Equal([AppThemeMode.Light, AppThemeMode.Dark, AppThemeMode.System], themeChanges);
    }

    [Fact]
    public void SyncFromConfig_DoesNotTriggerPersistenceCallbacks()
    {
        var updates = new FakeUpdateService();
        var themeCalls = 0;
        var dynamicCalls = 0;
        var autoCheckCalls = 0;

        var vm = new SettingsViewModel(
            updates,
            _ => themeCalls++,
            _ => { dynamicCalls++; return Task.CompletedTask; },
            _ => autoCheckCalls++,
            () => Task.CompletedTask);

        vm.SyncFromConfig(new AppConfig
        {
            ThemeMode = AppThemeMode.Dark,
            DynamicColorEnabled = false,
            AutoCheckForUpdates = false
        });

        Assert.Equal(AppThemeMode.Dark, vm.ThemeMode);
        Assert.False(vm.DynamicColorEnabled);
        Assert.False(vm.AutoCheckForUpdates);
        Assert.Equal(0, themeCalls);
        Assert.Equal(0, dynamicCalls);
        Assert.Equal(0, autoCheckCalls);

        vm.DynamicColorEnabled = true;
        vm.AutoCheckForUpdates = true;

        Assert.Equal(1, dynamicCalls);
        Assert.Equal(1, autoCheckCalls);
    }

    [Fact]
    public async Task UpdateWorkflow_CheckDownloadAndRestart_TransitionsCleanly()
    {
        var updates = new FakeUpdateService
        {
            CheckResult = new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, "2.0.0", "New features!"),
            DownloadResult = new UpdateCheckResult(UpdateCheckStatus.ReadyToRestart, "2.0.0", "New features!")
        };
        var stateChanges = 0;
        var vm = new SettingsViewModel(
            updates,
            _ => { },
            _ => Task.CompletedTask,
            _ => { },
            () => Task.CompletedTask,
            onUpdateStateChanged: () => stateChanges++);

        await vm.CheckForUpdatesCommand.ExecuteAsync(null);
        Assert.True(vm.IsUpdateAvailable);
        Assert.True(vm.HasAvailableUpdate);
        Assert.True(vm.HasReleaseNotes);
        Assert.Equal("2.0.0", vm.AvailableVersion);
        Assert.False(vm.HasUpdateError);

        await vm.DownloadUpdateCommand.ExecuteAsync(null);
        Assert.True(vm.IsReadyToRestart);
        Assert.Equal(100, vm.DownloadProgress);
        Assert.Equal(1, updates.DownloadCallCount);

        vm.RestartToApplyUpdateCommand.Execute(null);
        Assert.Equal(1, updates.ApplyCallCount);
        Assert.True(stateChanges >= 2);
    }

    [Theory]
    [InlineData(UpdateCheckStatus.UpToDate, false, false)]
    [InlineData(UpdateCheckStatus.NotInstalled, false, false)]
    [InlineData(UpdateCheckStatus.Unsupported, false, false)]
    [InlineData(UpdateCheckStatus.Error, true, false)]
    public async Task ManualCheck_HandlesTerminalStatuses(UpdateCheckStatus status, bool expectError, bool expectAvailable)
    {
        var updates = new FakeUpdateService
        {
            IsSupported = status != UpdateCheckStatus.Unsupported,
            CheckResult = new UpdateCheckResult(status, ErrorMessage: status == UpdateCheckStatus.Error ? "Network failure" : null)
        };
        var vm = new SettingsViewModel(
            updates,
            _ => { },
            _ => Task.CompletedTask,
            _ => { },
            () => Task.CompletedTask);

        await vm.CheckForUpdatesCommand.ExecuteAsync(null);

        Assert.Equal(expectError, vm.HasUpdateError);
        Assert.Equal(expectAvailable, vm.HasAvailableUpdate);
        Assert.Equal(status, vm.UpdateStatus);
    }

    [Fact]
    public async Task SilentCheck_SuppressesErrorBanner_AndDetectsAvailableUpdate()
    {
        var updates = new FakeUpdateService
        {
            CheckResult = new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: "Offline")
        };
        var vm = new SettingsViewModel(
            updates,
            _ => { },
            _ => Task.CompletedTask,
            _ => { },
            () => Task.CompletedTask);

        await vm.CheckForUpdatesSilentlyAsync();
        Assert.False(vm.HasUpdateError);
        Assert.False(vm.HasAvailableUpdate);

        updates.CheckResult = new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, "1.5.0");
        await vm.CheckForUpdatesSilentlyAsync();
        Assert.True(vm.HasAvailableUpdate);
        Assert.Equal("1.5.0", vm.AvailableVersion);
    }
}
