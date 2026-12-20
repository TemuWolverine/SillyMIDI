using Microsoft.Extensions.Logging;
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
        Assert.False(config.LoggingEnabled);
        Assert.Equal(LogLevel.Information, config.FileLogLevel);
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
            Assert.False(loaded.LoggingEnabled);
            Assert.Equal(LogLevel.Information, loaded.FileLogLevel);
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
                AutoCheckForUpdates = false,
                LoggingEnabled = true,
                FileLogLevel = LogLevel.Debug
            };

            await store.SaveAsync(original);
            var rawJson = await File.ReadAllTextAsync(tempPath);
            var loaded = await store.LoadAsync();

            Assert.DoesNotContain("password", rawJson, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("\"fileLogLevel\": \"Debug\"", rawJson);
            Assert.Equal("10.0.1.99:8095", loaded.ServerUrl);
            Assert.Equal("tok-example-123", loaded.AuthToken);
            Assert.Equal("player-1", loaded.LastSelectedPlayerId);
            Assert.Equal(AppThemeMode.Dark, loaded.ThemeMode);
            Assert.False(loaded.DynamicColorEnabled);
            Assert.False(loaded.AutoCheckForUpdates);
            Assert.True(loaded.LoggingEnabled);
            Assert.Equal(LogLevel.Debug, loaded.FileLogLevel);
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
    public async Task SaveAndLoadSync_RoundTripsWindowPlacement_AndDefaultsToNullWhenOmitted()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            Directory.CreateDirectory(tempDir);
            await File.WriteAllTextAsync(tempPath, """{"themeMode":"Dark"}""");
            var store = new AppConfigStore(tempPath);

            var withoutPlacement = store.LoadSync();
            Assert.Null(withoutPlacement.WindowPlacement);

            var original = new AppConfig
            {
                ThemeMode = AppThemeMode.Dark,
                WindowPlacement = new WindowPlacementSettings
                {
                    X = 140,
                    Y = 80,
                    Width = 1440,
                    Height = 900,
                    IsMaximized = true
                }
            };

            store.SaveSync(original);

            var loadedSync = store.LoadSync();
            Assert.NotNull(loadedSync.WindowPlacement);
            Assert.Equal(140, loadedSync.WindowPlacement!.X);
            Assert.Equal(80, loadedSync.WindowPlacement.Y);
            Assert.Equal(1440, loadedSync.WindowPlacement.Width);
            Assert.Equal(900, loadedSync.WindowPlacement.Height);
            Assert.True(loadedSync.WindowPlacement.IsMaximized);

            var loadedAsync = await store.LoadAsync();
            Assert.NotNull(loadedAsync.WindowPlacement);
            Assert.Equal(140, loadedAsync.WindowPlacement!.X);
            Assert.Equal(80, loadedAsync.WindowPlacement.Y);
            Assert.Equal(1440, loadedAsync.WindowPlacement.Width);
            Assert.Equal(900, loadedAsync.WindowPlacement.Height);
            Assert.True(loadedAsync.WindowPlacement.IsMaximized);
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
