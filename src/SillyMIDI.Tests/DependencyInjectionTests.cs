using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SillyMIDI.Logging;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.Platform;
using SillyMIDI.Playback;
using SillyMIDI.Services;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class DependencyInjectionTests
{
    [Fact]
    public async Task BuildServiceProvider_ValidatesDefaultsAndResolvesShellGraph()
    {
        await using var provider = App.BuildServiceProvider();

        var paths = provider.GetRequiredService<IPlatformPaths>();
        var audio = provider.GetRequiredService<IAudioPlaybackService>();
        var updates = provider.GetRequiredService<IUpdateService>();
        var main = provider.GetRequiredService<MainWindowViewModel>();
        var libraryFactory = provider.GetRequiredService<ILibraryPageFactory>();
        var detailFactory = provider.GetRequiredService<IDetailViewModelFactory>();
        var navigation = provider.GetRequiredService<INavigationService>();
        var loggerFactory = provider.GetRequiredService<ILoggerFactory>();
        var logger = provider.GetRequiredService<ILogger>();
        var typedLogger = provider.GetRequiredService<ILogger<MainWindowViewModel>>();
        var loggerSettings = provider.GetRequiredService<FileLoggerSettings>();
        var artworkColors = provider.GetRequiredService<IArtworkColorService>();

        Assert.NotNull(loggerFactory);
        Assert.NotNull(logger);
        Assert.NotNull(typedLogger);
        Assert.EndsWith("sillymidi.log", loggerSettings.LogFilePath);
        Assert.Same(artworkColors, main.ArtworkColors);
        Assert.Same(artworkColors, main.PlaybackBar.ArtworkColors);

        Assert.IsType<DefaultPlatformPaths>(paths);
        Assert.IsType<NullAudioPlaybackService>(audio);
        var sendspin = provider.GetRequiredService<ISendspinPlaybackService>();
        Assert.False(sendspin.IsSupported);
        Assert.Same(NullUpdateService.Instance, updates);
        Assert.NotNull(main);
        Assert.NotNull(main.Login);
        Assert.NotNull(main.PlaybackBar);
        Assert.NotNull(main.Settings);

        // Library pages are transient (fresh instance per resolution).
        var home1 = libraryFactory.CreateHome();
        var home2 = libraryFactory.CreateHome();
        Assert.NotSame(home1, home2);
        Assert.NotNull(libraryFactory.CreateSearch());
        Assert.NotNull(libraryFactory.CreateArtists());
        Assert.NotNull(libraryFactory.CreateAlbums());
        Assert.NotNull(libraryFactory.CreateTracks());
        Assert.NotNull(libraryFactory.CreatePlaylists());
        Assert.NotNull(libraryFactory.CreateAudiobooks());
        Assert.NotNull(libraryFactory.CreatePodcasts());
        Assert.NotNull(libraryFactory.CreateRadio());
        Assert.NotNull(libraryFactory.CreateGenres());

        // Detail factories produce typed detail ViewModels.
        Assert.NotNull(detailFactory.CreateArtistDetail(new Artist { Name = "A" }, navigation));
        Assert.NotNull(detailFactory.CreateAlbumDetail(new Album { Name = "B" }, navigation));
        Assert.NotNull(detailFactory.CreatePlaylistDetail(new Playlist { Name = "C" }, navigation));

        await audio.InitializeAsync();
    }

    [Fact]
    public async Task BuildServiceProvider_HostOverridesTakePrecedenceOverDefaults()
    {
        var paths = new FakePlatformPaths("/tmp/sillymidi-config", "/tmp/sillymidi-cache");
        var audio = new FakeAudioPlaybackService("FakeBackend");
        var updates = new FakeUpdateService();

        await using var provider = App.BuildServiceProvider(services =>
        {
            services.AddSingleton<IPlatformPaths>(_ => paths);
            services.AddSingleton<IAudioPlaybackService>(_ => audio);
            services.AddSingleton<IUpdateService>(_ => updates);
        });

        Assert.Same(paths, provider.GetRequiredService<IPlatformPaths>());
        Assert.Same(audio, provider.GetRequiredService<IAudioPlaybackService>());
        Assert.Same(updates, provider.GetRequiredService<IUpdateService>());
    }
}
