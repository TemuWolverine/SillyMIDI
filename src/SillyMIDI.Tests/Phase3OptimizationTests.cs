using Microsoft.Extensions.Logging;
using SillyMIDI.Configuration;
using SillyMIDI.Logging;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.Platform;
using SillyMIDI.Services;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class Phase3OptimizationTests
{
    [Fact]
    public void FileLoggerProvider_FlushesBufferedLines_AndRotatesWhenExceedingMaxBytes()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-p3-log-{Guid.NewGuid()}");
        var logPath = Path.Combine(tempDir, "sillymidi.log");
        try
        {
            var settings = new FileLoggerSettings(logPath)
            {
                IsEnabled = true,
                MinimumLevel = LogLevel.Information
            };

            using (var provider = new FileLoggerProvider(settings, maxFileBytes: 120))
            {
                var logger = provider.CreateLogger("Rotate");
                for (var i = 0; i < 6; i++)
                {
                    logger.LogInformation("Buffered entry number {Index} with padding text", i);
                }

                provider.Flush();
            }

            Assert.True(File.Exists(logPath));
            Assert.True(File.Exists(logPath + ".1"));
            var combined = File.ReadAllText(logPath + ".1") + Environment.NewLine + File.ReadAllText(logPath);
            Assert.Contains("Buffered entry number 5", combined);
            Assert.True(combined.Contains("Buffered entry number 4", StringComparison.Ordinal));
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
    public async Task AppConfigService_TracksIsLoaded_AndUpdateAsyncMutatesConcurrentlyWithoutCorruption()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-p3-cfg-{Guid.NewGuid()}");
        var configPath = Path.Combine(tempDir, "config.json");
        try
        {
            using var service = new AppConfigService(new AppConfigStore(configPath));
            Assert.False(service.IsLoaded);

            service.LoadSync();
            Assert.True(service.IsLoaded);

            var tasks = Enumerable.Range(1, 20)
                .Select(i => service.UpdateAsync(c =>
                {
                    c.LastSelectedPlayerId = $"player-{i}";
                    c.WindowPlacement = new WindowPlacementSettings { X = i, Y = i * 2, Width = 1200, Height = 800 };
                }))
                .ToArray();

            await Task.WhenAll(tasks);

            var reloaded = await new AppConfigStore(configPath).LoadAsync();
            Assert.NotNull(reloaded.LastSelectedPlayerId);
            Assert.NotNull(reloaded.WindowPlacement);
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
    public async Task MainWindowViewModel_CreatesLibraryPagesLazily_AndDoesNotDoubleNavigateHomeOnReLogin()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-p3-main-{Guid.NewGuid()}");
        var configPath = Path.Combine(tempDir, "config.json");
        try
        {
            await new AppConfigStore(configPath).SaveAsync(new AppConfig
            {
                ServerUrl = "10.0.1.20:8095",
                AuthToken = "tok-123",
                AutoCheckForUpdates = false
            });

            var homeCreated = 0;
            var searchCreated = 0;
            var artistsCreated = 0;
            var albumsCreated = 0;
            var tracksCreated = 0;
            var playlistsCreated = 0;

            using var configService = new AppConfigService(new AppConfigStore(configPath));
            configService.LoadSync();

            var fakeService = new FakeMusicAssistantService();
            using var artwork = new ArtworkBytesService();
            var theme = new ThemeService();
            var dynamicColor = new DynamicColorService();
            var nav = new FakeNavigationService();
            var login = new LoginViewModel(fakeService);
            using var playbackBar = new PlaybackBarViewModel(fakeService, artwork, dynamicColor, configService);
            var logSettings = new FileLoggerSettings(Path.Combine(tempDir, "sillymidi.log"));
            var settings = new SettingsViewModel(new FakeUpdateService(), configService, theme, logSettings, new FakeLogFileLauncher());
            var libraryFactory = new LibraryPageFactory(
                () => { homeCreated++; return new HomeViewModel(fakeService, nav); },
                () => { searchCreated++; return new SearchViewModel(fakeService, nav); },
                () => { artistsCreated++; return new ArtistsViewModel(fakeService, nav); },
                () => { albumsCreated++; return new AlbumsViewModel(fakeService, nav); },
                () => { tracksCreated++; return new TracksViewModel(fakeService, nav); },
                () => { playlistsCreated++; return new PlaylistsViewModel(fakeService, nav); },
                () => new AudiobooksViewModel(fakeService, nav),
                () => new PodcastsViewModel(fakeService, nav),
                () => new RadioViewModel(fakeService, nav),
                () => new GenresViewModel(fakeService, nav));

            using var vm = new MainWindowViewModel(
                configService,
                fakeService,
                theme,
                dynamicColor,
                new FakeUpdateService(),
                nav,
                login,
                playbackBar,
                settings,
                libraryFactory);

            await vm.InitializeAsync();
            Assert.True(vm.IsAuthenticated);
            Assert.Equal(1, homeCreated);
            Assert.Equal(0, searchCreated);
            Assert.Equal(0, artistsCreated);
            Assert.Equal(0, albumsCreated);
            Assert.Equal(0, tracksCreated);
            Assert.Equal(0, playlistsCreated);

            // Navigate to Artists -> only Artists created.
            vm.NavigateToDestinationCommand.Execute(SidebarNavDestination.Artists);
            Assert.Equal(1, artistsCreated);
            Assert.Equal(0, albumsCreated);

            // Sign out and sign back in -> Home is created exactly once.
            await vm.SignOutCommand.ExecuteAsync(null);
            login.ServerUrl = "10.0.1.20:8095";
            login.Username = "ok";
            login.Password = "secret";
            await login.SignInCommand.ExecuteAsync(null);
            await Task.Delay(50);

            Assert.True(vm.IsAuthenticated);
            Assert.Equal(2, homeCreated);
            Assert.Equal(1, artistsCreated);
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
    public void ImageUrlHelper_NormalizeHost_FastPathReturnsSameReferenceForNormalizedHost()
    {
        const string normalized = "10.0.1.20:8095";
        Assert.Same(normalized, ImageUrlHelper.NormalizeHost(normalized));
        Assert.Equal("10.0.1.20:8095", ImageUrlHelper.NormalizeHost("  10.0.1.20:8095/  "));
        Assert.Equal("music.local:443", ImageUrlHelper.NormalizeHost("https://music.local/"));
        Assert.Equal(string.Empty, ImageUrlHelper.NormalizeHost("   "));
    }

    [Fact]
    public void LrcParser_ParseLrcAndPlainLyrics_HandlesMixedLineEndingsAndWordTags()
    {
        const string lrc = "[offset:250]\r\n[00:01.00]First\r[00:02.50][00:05.00]Echo <00:02.75>line\n[ti:Ignored]";
        var lines = LrcParser.ParseLrc(lrc);
        Assert.Equal(3, lines.Count);
        Assert.Equal(TimeSpan.FromMilliseconds(1250), lines[0].Timestamp);
        Assert.Equal("First", lines[0].Text);
        Assert.Equal(TimeSpan.FromMilliseconds(2750), lines[1].Timestamp);
        Assert.Equal("Echo line", lines[1].Text);
        Assert.Equal(TimeSpan.FromMilliseconds(5250), lines[2].Timestamp);
        Assert.Equal("Echo line", lines[2].Text);

        const string plain = "\r\n  \nLine A   \rLine B\r\n\n";
        var plainLines = LrcParser.ParsePlainLyrics(plain);
        Assert.Equal(2, plainLines.Count);
        Assert.Equal("Line A", plainLines[0].Text);
        Assert.Equal("Line B", plainLines[1].Text);
    }
}
