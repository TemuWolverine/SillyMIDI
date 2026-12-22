using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class ArtistDetailViewModelTests
{
    private static Artist CreateArtist(string id, string name) => new()
    {
        ItemId = id,
        Name = name,
        Provider = "library"
    };

    private static Album CreateAlbum(string id, string name) => new()
    {
        ItemId = id,
        Name = name,
        Provider = "library"
    };

    private static Item CreateTrack(string id, string name) => new()
    {
        ItemId = id,
        Name = name,
        Provider = "library"
    };

    [Fact]
    public async Task InitializeAsync_LimitsAlbumsTo5_TracksTo20_AndLoadsSimilarArtists()
    {
        var artist = CreateArtist("a1", "Test Artist");
        var albums = Enumerable.Range(1, 8).Select(i => CreateAlbum($"al{i}", $"Album {i}")).ToList();
        var tracks = Enumerable.Range(1, 25).Select(i => CreateTrack($"t{i}", $"Track {i}")).ToList();
        var similar = Enumerable.Range(1, 3).Select(i => CreateArtist($"s{i}", $"Similar {i}")).ToList();

        var service = new FakeMusicAssistantService
        {
            ArtistAlbumsProvider = (_, _) => albums,
            ArtistTracksProvider = (_, _) => tracks,
            SimilarArtistsProvider = (_, _) => similar
        };
        var nav = new FakeNavigationService();

        var vm = new ArtistDetailViewModel(artist, service, nav);
        await vm.InitializeAsync();

        Assert.Equal(5, vm.Albums.Count);
        Assert.Equal(8, vm.AllAlbums.Count);
        Assert.True(vm.HasMoreAlbums);

        Assert.Equal(20, vm.Tracks.Count);
        Assert.Equal(25, vm.AllTracks.Count);
        Assert.True(vm.HasMoreTracks);

        Assert.Equal(3, vm.SimilarArtists.Count);
        Assert.True(vm.HasSimilarArtists);
        Assert.False(vm.IsEmpty);
        Assert.Contains(vm.DisplayItems, item => item is ArtistSimilarArtistsSection);
    }

    [Fact]
    public async Task ViewAllCommands_PushScopedAlbumsAndTracksViewModels_WithoutFilters()
    {
        var artist = CreateArtist("a1", "Test Artist");
        var albums = Enumerable.Range(1, 7).Select(i => CreateAlbum($"al{i}", $"Album {i}")).ToList();
        var tracks = Enumerable.Range(1, 22).Select(i => CreateTrack($"t{i}", $"Track {i}")).ToList();

        var service = new FakeMusicAssistantService
        {
            ArtistAlbumsProvider = (_, _) => albums,
            ArtistTracksProvider = (_, _) => tracks
        };
        var nav = new FakeNavigationService();

        var vm = new ArtistDetailViewModel(artist, service, nav);
        await vm.InitializeAsync();

        vm.ViewAllAlbumsCommand.Execute(null);
        var albumsVm = Assert.IsType<AlbumsViewModel>(nav.CurrentPage);
        Assert.False(albumsVm.ShowFilters);
        Assert.Equal("Test Artist — Albums", albumsVm.Title);
        await albumsVm.InitializeAsync();
        Assert.Equal(7, albumsVm.Albums.Count);
        Assert.False(albumsVm.CanLoadMore);

        vm.ViewAllTracksCommand.Execute(null);
        var tracksVm = Assert.IsType<TracksViewModel>(nav.CurrentPage);
        Assert.False(tracksVm.ShowFilters);
        Assert.Equal("Test Artist — Tracks", tracksVm.Title);
        await tracksVm.InitializeAsync();
        Assert.Equal(22, tracksVm.Tracks.Count);
        Assert.False(tracksVm.CanLoadMore);
    }

    [Fact]
    public async Task InitializeAsync_DoesNotShowViewAll_WhenWithinLimits()
    {
        var artist = CreateArtist("a1", "Test Artist");
        var service = new FakeMusicAssistantService
        {
            ArtistAlbumsProvider = (_, _) => Enumerable.Range(1, 5).Select(i => CreateAlbum($"al{i}", $"Album {i}")).ToList(),
            ArtistTracksProvider = (_, _) => Enumerable.Range(1, 20).Select(i => CreateTrack($"t{i}", $"Track {i}")).ToList()
        };
        var nav = new FakeNavigationService();

        var vm = new ArtistDetailViewModel(artist, service, nav);
        await vm.InitializeAsync();

        Assert.Equal(5, vm.Albums.Count);
        Assert.False(vm.HasMoreAlbums);
        Assert.Equal(20, vm.Tracks.Count);
        Assert.False(vm.HasMoreTracks);
        Assert.False(vm.HasSimilarArtists);
        Assert.DoesNotContain(vm.DisplayItems, item => item is ArtistSimilarArtistsSection);
    }

    [Fact]
    public async Task InitializeAsync_GracefullyHandlesSimilarArtistsFailure()
    {
        var artist = CreateArtist("a1", "Test Artist");
        var service = new FakeMusicAssistantService
        {
            ArtistAlbumsProvider = (_, _) => [CreateAlbum("al1", "Album 1")],
            ArtistTracksProvider = (_, _) => [CreateTrack("t1", "Track 1")],
            SimilarArtistsProvider = (_, _) => throw new InvalidOperationException("Not supported")
        };
        var nav = new FakeNavigationService();

        var vm = new ArtistDetailViewModel(artist, service, nav);
        await vm.InitializeAsync();

        Assert.False(vm.HasError);
        Assert.Single(vm.Albums);
        Assert.Single(vm.Tracks);
        Assert.Empty(vm.SimilarArtists);
        Assert.False(vm.HasSimilarArtists);
    }

    [Fact]
    public void OpenArtistCommand_NavigatesToSimilarArtist()
    {
        var artist = CreateArtist("a1", "Test Artist");
        var similar = CreateArtist("s1", "Similar Artist");
        var service = new FakeMusicAssistantService();
        var nav = new FakeNavigationService();

        var vm = new ArtistDetailViewModel(artist, service, nav);
        vm.OpenArtistCommand.Execute(new MediaCardViewModel(similar, null));

        var opened = Assert.Single(nav.OpenedArtists);
        Assert.Equal("s1", opened.ItemId);
    }
}
