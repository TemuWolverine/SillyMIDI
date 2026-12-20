using Avalonia.Media;
using SillyMIDI.Configuration;
using SillyMIDI.Logging;
using SillyMIDI.Platform;
using SillyMIDI.Services;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class MainWindowViewModelTests
{
    private static (MainWindowViewModel ViewModel, AppConfigService ConfigService, ArtworkBytesService Artwork, PlaybackBarViewModel PlaybackBar)
        CreateShell(string configPath, FakeUpdateService updates)
    {
        var configService = new AppConfigService(new AppConfigStore(configPath));
        var fakeService = new FakeMusicAssistantService();
        var artwork = new ArtworkBytesService();
        var theme = new ThemeService();
        var dynamicColor = new DynamicColorService();
        var navigation = new FakeNavigationService();
        var login = new LoginViewModel(fakeService);
        var playbackBar = new PlaybackBarViewModel(fakeService, artwork, dynamicColor, configService);
        var logSettings = new FileLoggerSettings(Path.Combine(Path.GetDirectoryName(configPath) ?? Path.GetTempPath(), "sillymidi.log"));
        var logLauncher = new FakeLogFileLauncher();
        var settings = new SettingsViewModel(updates, configService, theme, logSettings, logLauncher);
        var libraryFactory = new LibraryPageFactory(
            () => new HomeViewModel(fakeService, navigation),
            () => new SearchViewModel(fakeService, navigation),
            () => new ArtistsViewModel(fakeService, navigation),
            () => new AlbumsViewModel(fakeService, navigation),
            () => new TracksViewModel(fakeService, navigation),
            () => new PlaylistsViewModel(fakeService, navigation));

        var vm = new MainWindowViewModel(
            configService,
            fakeService,
            theme,
            dynamicColor,
            updates,
            navigation,
            login,
            playbackBar,
            settings,
            libraryFactory);

        return (vm, configService, artwork, playbackBar);
    }

    [Fact]
    public async Task InitializeAsync_AutoChecksUpdatesOnlyWhenEnabled()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            var updatesOn = new FakeUpdateService
            {
                CheckResult = new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, "3.0.0")
            };

            var (vmOn, cfgOn, artOn, pbOn) = CreateShell(tempPath, updatesOn);
            using (vmOn)
            using (cfgOn)
            using (artOn)
            using (pbOn)
            {
                await vmOn.InitializeAsync();
                await Task.Delay(50);

                Assert.Equal(1, updatesOn.CheckCallCount);
                Assert.True(vmOn.HasAvailableUpdate);
                Assert.True(vmOn.ShowUpdateBanner);
            }

            await new AppConfigStore(tempPath).SaveAsync(new AppConfig { AutoCheckForUpdates = false });
            var updatesOff = new FakeUpdateService();
            var (vmOff, cfgOff, artOff, pbOff) = CreateShell(tempPath, updatesOff);
            using (vmOff)
            using (cfgOff)
            using (artOff)
            using (pbOff)
            {
                await vmOff.InitializeAsync();
                await Task.Delay(50);

                Assert.Equal(0, updatesOff.CheckCallCount);
                Assert.False(vmOff.HasAvailableUpdate);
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
    public async Task OpenSettings_AndReturnToLibrary_UpdatesSelectionState()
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

            var updates = new FakeUpdateService();
            var (vm, cfg, art, pb) = CreateShell(tempPath, updates);
            using (vm)
            using (cfg)
            using (art)
            using (pb)
            {
                await vm.InitializeAsync();

                Assert.True(vm.IsAuthenticated);
                Assert.Equal(0, vm.SelectedNavIndex);
                Assert.False(vm.IsSettingsSelected);

                vm.OpenSettingsCommand.Execute(null);
                Assert.True(vm.IsSettingsSelected);
                Assert.Equal(-1, vm.SelectedNavIndex);
                Assert.Same(vm.Settings, vm.CurrentPage);
                Assert.False(vm.ShowUpdateBanner);

                vm.SelectedNavIndex = 2;
                Assert.False(vm.IsSettingsSelected);
                Assert.IsType<ArtistsViewModel>(vm.CurrentPage);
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
    public async Task ShowArtworkGradient_TracksArtworkColorsAndDynamicColorSetting()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            var updates = new FakeUpdateService();
            var (vm, cfg, art, pb) = CreateShell(tempPath, updates);
            using (vm)
            using (cfg)
            using (art)
            using (pb)
            {
                Assert.False(vm.ShowArtworkGradient);

                var setA = new ArtworkColorSet(
                    Color.FromRgb(200, 40, 60),
                    Color.FromRgb(120, 30, 80),
                    Color.FromRgb(40, 20, 60),
                    Color.FromRgb(120, 30, 66),
                    [Color.FromRgb(200, 40, 60), Color.FromRgb(120, 30, 80), Color.FromRgb(40, 20, 60)]);

                var setB = new ArtworkColorSet(
                    Color.FromRgb(20, 140, 200),
                    Color.FromRgb(15, 90, 150),
                    Color.FromRgb(10, 45, 90),
                    Color.FromRgb(15, 92, 147),
                    [Color.FromRgb(20, 140, 200), Color.FromRgb(15, 90, 150), Color.FromRgb(10, 45, 90)]);

                vm.ArtworkColors.ApplyColorSet(setA);
                Assert.True(vm.ShowArtworkGradient);
                Assert.True(vm.ArtworkColors.IsSlotAActive);
                Assert.False(vm.ArtworkColors.IsSlotBActive);

                vm.ArtworkColors.ApplyColorSet(setB);
                Assert.True(vm.ShowArtworkGradient);
                Assert.True(vm.ArtworkColors.IsSlotBActive);
                Assert.False(vm.ArtworkColors.IsSlotAActive);

                await cfg.UpdateAsync(c => c.DynamicColorEnabled = false);
                Assert.False(vm.ShowArtworkGradient);

                await cfg.UpdateAsync(c => c.DynamicColorEnabled = true);
                Assert.True(vm.ShowArtworkGradient);

                vm.ArtworkColors.Clear();
                Assert.False(vm.ShowArtworkGradient);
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
}
