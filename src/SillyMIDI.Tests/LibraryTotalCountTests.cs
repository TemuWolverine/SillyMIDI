using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class LibraryTotalCountTests
{
    [Fact]
    public async Task ArtistsViewModel_LoadsAndFormatsTotalCount()
    {
        var service = new FakeMusicAssistantService
        {
            LibraryItemCountProvider = (type, fav, _) => type == MediaType.Artist && !fav ? 533 : null
        };
        var vm = new ArtistsViewModel(service, new FakeNavigationService());

        await vm.InitializeAsync();

        Assert.True(vm.HasTotalCount);
        Assert.Equal(533, vm.TotalCount);
        Assert.Equal("533", vm.TotalCountText);
    }

    [Fact]
    public async Task AlbumsViewModel_LoadsFormattedCount_WithThousandsSeparator()
    {
        var service = new FakeMusicAssistantService
        {
            LibraryItemCountProvider = (type, _, _) => type == MediaType.Album ? 1234 : null
        };
        var vm = new AlbumsViewModel(service, new FakeNavigationService());

        await vm.InitializeAsync();

        Assert.True(vm.HasTotalCount);
        Assert.Equal(1234, vm.TotalCount);
        Assert.Equal(1234.ToString("N0"), vm.TotalCountText);
    }

    [Fact]
    public async Task TracksAndPlaylistsViewModels_LoadTotalCounts()
    {
        var service = new FakeMusicAssistantService
        {
            LibraryItemCountProvider = (type, _, _) => type switch
            {
                MediaType.Track => 4200,
                MediaType.Playlist => 18,
                _ => null
            }
        };
        var nav = new FakeNavigationService();

        var tracksVm = new TracksViewModel(service, nav);
        await tracksVm.InitializeAsync();
        Assert.Equal(4200, tracksVm.TotalCount);

        var playlistsVm = new PlaylistsViewModel(service, nav);
        await playlistsVm.InitializeAsync();
        Assert.Equal(18, playlistsVm.TotalCount);
    }

    [Fact]
    public async Task FavoritesOnlyFilter_PassesFlagToCountEndpoint()
    {
        bool? seenFav = null;
        var service = new FakeMusicAssistantService
        {
            LibraryItemCountProvider = (_, fav, _) =>
            {
                seenFav = fav;
                return fav ? 12 : 533;
            }
        };
        var vm = new ArtistsViewModel(service, new FakeNavigationService())
        {
            FilterReloadDebounceDelay = TimeSpan.Zero
        };

        await vm.InitializeAsync();
        Assert.Equal(533, vm.TotalCount);
        Assert.False(seenFav);

        vm.FavoritesOnly = true;
        await TestHelpers.WaitUntilAsync(() => vm.TotalCount == 12);
        Assert.True(seenFav);
    }
}
