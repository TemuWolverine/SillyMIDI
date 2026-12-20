using SillyMIDI.Configuration;
using SillyMIDI.Platform;
using SillyMIDI.Services;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class SettingsViewModelTests
{
    private static AppConfigService CreateConfigService()
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}", "config.json");
        return new AppConfigService(new AppConfigStore(tempPath));
    }

    [Fact]
    public void ThemeSelection_UpdatesThemeServiceAndConfig_AndUpdatesFlags()
    {
        var updates = new FakeUpdateService();
        using var configService = CreateConfigService();
        var themeService = new ThemeService();
        var themeChanges = new List<AppThemeMode>();
        configService.ConfigChanged += c => themeChanges.Add(c.ThemeMode);

        var vm = new SettingsViewModel(updates, configService, themeService);

        vm.SelectLightThemeCommand.Execute(null);
        Assert.True(vm.IsLightTheme);
        Assert.False(vm.IsDarkTheme);
        Assert.False(vm.IsSystemTheme);
        Assert.Equal(AppThemeMode.Light, themeService.CurrentMode);

        vm.SelectDarkThemeCommand.Execute(null);
        Assert.True(vm.IsDarkTheme);
        Assert.Equal(AppThemeMode.Dark, themeService.CurrentMode);

        vm.SelectSystemThemeCommand.Execute(null);
        Assert.True(vm.IsSystemTheme);
        Assert.Equal(AppThemeMode.System, themeService.CurrentMode);

        Assert.Equal([AppThemeMode.Light, AppThemeMode.Dark, AppThemeMode.System], themeChanges);
    }

    [Fact]
    public void SyncFromConfig_DoesNotTriggerPersistenceCallbacks()
    {
        var updates = new FakeUpdateService();
        using var configService = CreateConfigService();
        var themeService = new ThemeService();
        var configChanges = 0;
        configService.ConfigChanged += _ => configChanges++;

        var vm = new SettingsViewModel(updates, configService, themeService);

        vm.SyncFromConfig(new AppConfig
        {
            ThemeMode = AppThemeMode.Dark,
            DynamicColorEnabled = false,
            AutoCheckForUpdates = false
        });

        Assert.Equal(AppThemeMode.Dark, vm.ThemeMode);
        Assert.False(vm.DynamicColorEnabled);
        Assert.False(vm.AutoCheckForUpdates);
        Assert.Equal(0, configChanges);

        vm.DynamicColorEnabled = true;
        vm.AutoCheckForUpdates = true;

        Assert.Equal(2, configChanges);
        Assert.True(configService.Current.DynamicColorEnabled);
        Assert.True(configService.Current.AutoCheckForUpdates);
    }

    [Fact]
    public async Task UpdateWorkflow_CheckDownloadAndRestart_TransitionsCleanly()
    {
        var updates = new FakeUpdateService
        {
            CheckResult = new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, "2.0.0", "New features!"),
            DownloadResult = new UpdateCheckResult(UpdateCheckStatus.ReadyToRestart, "2.0.0", "New features!")
        };
        using var configService = CreateConfigService();
        var themeService = new ThemeService();
        var stateChanges = 0;
        var vm = new SettingsViewModel(updates, configService, themeService);
        vm.UpdateStateChanged += () => stateChanges++;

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
        using var configService = CreateConfigService();
        var themeService = new ThemeService();
        var vm = new SettingsViewModel(updates, configService, themeService);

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
        using var configService = CreateConfigService();
        var themeService = new ThemeService();
        var vm = new SettingsViewModel(updates, configService, themeService);

        await vm.CheckForUpdatesSilentlyAsync();
        Assert.False(vm.HasUpdateError);
        Assert.False(vm.HasAvailableUpdate);

        updates.CheckResult = new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, "1.5.0");
        await vm.CheckForUpdatesSilentlyAsync();
        Assert.True(vm.HasAvailableUpdate);
        Assert.Equal("1.5.0", vm.AvailableVersion);
    }
}
