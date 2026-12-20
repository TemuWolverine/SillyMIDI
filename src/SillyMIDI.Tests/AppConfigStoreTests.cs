using SillyMIDI.Configuration;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class AppConfigStoreTests
{
    [Fact]
    public async Task LoadAsync_ReturnsDefaults_WhenFileDoesNotExist()
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}", "config.json");
        var store = new AppConfigStore(tempPath);

        var config = await store.LoadAsync();

        Assert.Null(config.ServerUrl);
        Assert.Null(config.AuthToken);
        Assert.Equal(AppThemeMode.System, config.ThemeMode);
        Assert.True(config.DynamicColorEnabled);
        Assert.True(config.AutoCheckForUpdates);
    }

    [Fact]
    public async Task LoadAsync_DefaultsAutoCheckForUpdatesToTrue_WhenOmittedInJson()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            Directory.CreateDirectory(tempDir);
            await File.WriteAllTextAsync(tempPath, """{"themeMode":"Dark","dynamicColorEnabled":false}""");
            var store = new AppConfigStore(tempPath);

            var loaded = await store.LoadAsync();

            Assert.Equal(AppThemeMode.Dark, loaded.ThemeMode);
            Assert.False(loaded.DynamicColorEnabled);
            Assert.True(loaded.AutoCheckForUpdates);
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
    public async Task SaveAndLoadAsync_RoundTripsWithoutPasswordField()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            var store = new AppConfigStore(tempPath);
            var original = new AppConfig
            {
                ServerUrl = "10.0.1.99:8095",
                AuthToken = "tok-example-123",
                LastSelectedPlayerId = "player-1",
                ThemeMode = AppThemeMode.Dark,
                DynamicColorEnabled = false,
                AutoCheckForUpdates = false
            };

            await store.SaveAsync(original);
            var rawJson = await File.ReadAllTextAsync(tempPath);
            var loaded = await store.LoadAsync();

            Assert.DoesNotContain("password", rawJson, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("10.0.1.99:8095", loaded.ServerUrl);
            Assert.Equal("tok-example-123", loaded.AuthToken);
            Assert.Equal("player-1", loaded.LastSelectedPlayerId);
            Assert.Equal(AppThemeMode.Dark, loaded.ThemeMode);
            Assert.False(loaded.DynamicColorEnabled);
            Assert.False(loaded.AutoCheckForUpdates);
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
