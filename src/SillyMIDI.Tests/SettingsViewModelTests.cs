using Microsoft.Extensions.Logging;
using SillyMIDI.Configuration;
using SillyMIDI.Logging;
using SillyMIDI.Platform;
using SillyMIDI.Services;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class SettingsViewModelTests : IDisposable
{
    private readonly List<TempDirectory> _tempDirs = [];

    private (AppConfigService Config, FileLoggerSettings LogSettings, FakeLogFileLauncher Launcher) CreateDependencies()
    {
        var tempDir = new TempDirectory();
        _tempDirs.Add(tempDir);
        var configService = new AppConfigService(new AppConfigStore(tempDir.FilePath("config.json")));
        var logSettings = new FileLoggerSettings(tempDir.FilePath("sillymidi.log"));
        var launcher = new FakeLogFileLauncher();
        return (configService, logSettings, launcher);
    }

    public void Dispose()
    {
        foreach (var dir in _tempDirs)
        {
            dir.Dispose();
        }
    }

    [Fact]
    public void ThemeSelection_UpdatesThemeServiceAndConfig_AndUpdatesFlags()
    {
        var updates = new FakeUpdateService();
        var (configService, logSettings, launcher) = CreateDependencies();
        using var _ = configService;
        var themeService = new ThemeService();
        var themeChanges = new List<AppThemeMode>();
        configService.ConfigChanged += c => themeChanges.Add(c.ThemeMode);

        var vm = new SettingsViewModel(updates, configService, themeService, logSettings, launcher);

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
        var (configService, logSettings, launcher) = CreateDependencies();
        using var _ = configService;
        var themeService = new ThemeService();
        var configChanges = 0;
        configService.ConfigChanged += _ => configChanges++;

        var vm = new SettingsViewModel(updates, configService, themeService, logSettings, launcher);

        vm.SyncFromConfig(new AppConfig
        {
            ThemeMode = AppThemeMode.Dark,
            DynamicColorEnabled = false,
            AutoCheckForUpdates = false,
            LoggingEnabled = true,
            FileLogLevel = LogLevel.Warning
        });

        Assert.Equal(AppThemeMode.Dark, vm.ThemeMode);
        Assert.False(vm.DynamicColorEnabled);
        Assert.False(vm.AutoCheckForUpdates);
        Assert.True(vm.LoggingEnabled);
        Assert.Equal(LogLevel.Warning, vm.FileLogLevel);
        Assert.True(logSettings.IsEnabled);
        Assert.Equal(LogLevel.Warning, logSettings.MinimumLevel);
        Assert.Equal(0, configChanges);

        vm.DynamicColorEnabled = true;
        vm.AutoCheckForUpdates = true;

        Assert.Equal(2, configChanges);
        Assert.True(configService.Current.DynamicColorEnabled);
        Assert.True(configService.Current.AutoCheckForUpdates);
    }

    [Fact]
    public void LoggingSettings_UpdateLoggerAndShowFile()
    {
        var updates = new FakeUpdateService();
        var (configService, logSettings, launcher) = CreateDependencies();
        using var _ = configService;
        var themeService = new ThemeService();
        var vm = new SettingsViewModel(updates, configService, themeService, logSettings, launcher)
        {
            LoggingEnabled = true,
            FileLogLevel = LogLevel.Debug
        };

        Assert.True(logSettings.IsEnabled);
        Assert.Equal(LogLevel.Debug, logSettings.MinimumLevel);
        Assert.True(configService.Current.LoggingEnabled);
        Assert.Equal(LogLevel.Debug, configService.Current.FileLogLevel);

        launcher.ShouldSucceed = true;
        vm.ShowLogFileCommand.Execute(null);
        Assert.Equal(logSettings.LogFilePath, launcher.LastShownPath);
        Assert.False(vm.HasLogActionMessage);

        launcher.ShouldSucceed = false;
        launcher.ErrorToReturn = "No log file yet.";
        vm.ShowLogFileCommand.Execute(null);
        Assert.True(vm.HasLogActionMessage);
        Assert.Equal("No log file yet.", vm.LogActionMessage);
    }

    [Fact]
    public async Task UpdateWorkflow_CheckDownloadAndRestart_TransitionsCleanly()
    {
        var updates = new FakeUpdateService
        {
            CheckResult = new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, "2.0.0", "New features!"),
            DownloadResult = new UpdateCheckResult(UpdateCheckStatus.ReadyToRestart, "2.0.0", "New features!")
        };
        var (configService, logSettings, launcher) = CreateDependencies();
        using var _ = configService;
        var themeService = new ThemeService();
        var stateChanges = 0;
        var vm = new SettingsViewModel(updates, configService, themeService, logSettings, launcher);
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
        var (configService, logSettings, launcher) = CreateDependencies();
        using var _ = configService;
        var themeService = new ThemeService();
        var vm = new SettingsViewModel(updates, configService, themeService, logSettings, launcher);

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
        var (configService, logSettings, launcher) = CreateDependencies();
        using var _ = configService;
        var themeService = new ThemeService();
        var vm = new SettingsViewModel(updates, configService, themeService, logSettings, launcher);

        await vm.CheckForUpdatesSilentlyAsync();
        Assert.False(vm.HasUpdateError);
        Assert.False(vm.HasAvailableUpdate);

        updates.CheckResult = new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, "1.5.0");
        await vm.CheckForUpdatesSilentlyAsync();
        Assert.True(vm.HasAvailableUpdate);
        Assert.Equal("1.5.0", vm.AvailableVersion);
    }

    [Fact]
    public void SidebarVisibility_DefaultsToTrue_AndPersistsChanges()
    {
        var updates = new FakeUpdateService();
        var (configService, logSettings, launcher) = CreateDependencies();
        using var _ = configService;
        var themeService = new ThemeService();
        var configChanges = 0;
        configService.ConfigChanged += _ => configChanges++;

        var vm = new SettingsViewModel(updates, configService, themeService, logSettings, launcher);

        Assert.True(vm.ShowSidebarArtists);
        Assert.True(vm.ShowSidebarAlbums);
        Assert.True(vm.ShowSidebarTracks);
        Assert.True(vm.ShowSidebarPlaylists);
        Assert.True(vm.ShowSidebarAudiobooks);
        Assert.True(vm.ShowSidebarPodcasts);
        Assert.True(vm.ShowSidebarRadio);
        Assert.True(vm.ShowSidebarGenres);

        vm.ShowSidebarAudiobooks = false;
        vm.ShowSidebarGenres = false;

        Assert.Equal(2, configChanges);
        Assert.False(configService.Current.SidebarVisibility.ShowAudiobooks);
        Assert.False(configService.Current.SidebarVisibility.ShowGenres);
        Assert.True(configService.Current.SidebarVisibility.ShowArtists);

        vm.SyncFromConfig(new AppConfig
        {
            SidebarVisibility = new SidebarVisibilitySettings
            {
                ShowArtists = false,
                ShowPodcasts = false,
                ShowRadio = false
            }
        });

        Assert.Equal(2, configChanges);
        Assert.False(vm.ShowSidebarArtists);
        Assert.False(vm.ShowSidebarPodcasts);
        Assert.False(vm.ShowSidebarRadio);
        Assert.True(vm.ShowSidebarAlbums);
    }
}
