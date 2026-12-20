using SillyMIDI.Configuration;
using SillyMIDI.Platform;
using SillyMIDI.Services;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class MainWindowViewModelTests
{
    [Fact]
    public async Task InitializeAsync_AutoChecksUpdatesOnlyWhenEnabled()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            var store = new AppConfigStore(tempPath);
            var fakeService = new FakeMusicAssistantService();
            using var artwork = new ArtworkBytesService();
            var theme = new ThemeService();
            var dynamicColor = new DynamicColorService();
            var updatesOn = new FakeUpdateService
            {
                CheckResult = new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, "3.0.0")
            };

            using (var vmOn = new MainWindowViewModel(store, fakeService, artwork, theme, dynamicColor, updatesOn))
            {
                await vmOn.InitializeAsync();
                await Task.Delay(50);

                Assert.Equal(1, updatesOn.CheckCallCount);
                Assert.True(vmOn.HasAvailableUpdate);
                Assert.True(vmOn.ShowUpdateBanner);
            }

            await store.SaveAsync(new AppConfig { AutoCheckForUpdates = false });
            var updatesOff = new FakeUpdateService();
            using (var vmOff = new MainWindowViewModel(store, fakeService, artwork, theme, dynamicColor, updatesOff))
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
            var store = new AppConfigStore(tempPath);
            await store.SaveAsync(new AppConfig
            {
                ServerUrl = "10.0.1.20:8095",
                AuthToken = "tok-123",
                AutoCheckForUpdates = false
            });

            var fakeService = new FakeMusicAssistantService();
            using var artwork = new ArtworkBytesService();
            var theme = new ThemeService();
            var dynamicColor = new DynamicColorService();
            var updates = new FakeUpdateService();

            using var vm = new MainWindowViewModel(store, fakeService, artwork, theme, dynamicColor, updates);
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
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
