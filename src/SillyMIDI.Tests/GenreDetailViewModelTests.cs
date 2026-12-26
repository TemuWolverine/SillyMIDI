using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class GenreDetailViewModelTests
{
    [Fact]
    public async Task InitializeAsync_LoadsArtistsAlbumsAndTracks()
    {
        var service = new FakeMusicAssistantService
        {
            GenreArtistsProvider = _ => [new Artist { ItemId = "ar1", Name = "Miles Davis", Provider = "library" }],
            GenreAlbumsProvider = _ => [new Album { ItemId = "al1", Name = "Kind of Blue", Provider = "library" }],
            GenreTracksProvider = _ => [new Track { ItemId = "tr1", Name = "So What", Provider = "library" }]
        };
        var nav = new FakeNavigationService();
        var genre = new Genre { ItemId = "42", Name = "Jazz", Provider = "library" };

        var vm = new GenreDetailViewModel(genre, service, nav);
        await vm.InitializeAsync();

        Assert.False(vm.IsLoading);
        Assert.False(vm.IsEmpty);
        Assert.False(vm.HasError);
        Assert.True(vm.HasArtists);
        Assert.True(vm.HasAlbums);
        Assert.True(vm.HasTracks);
        Assert.Single(vm.Artists);
        Assert.Single(vm.Albums);
        Assert.Single(vm.Tracks);
    }

    [Fact]
    public async Task InitializeAsync_WhenEmpty_SetsIsEmpty()
    {
        var service = new FakeMusicAssistantService();
        var nav = new FakeNavigationService();
        var genre = new Genre { ItemId = "99", Name = "Empty Genre", Provider = "library" };

        var vm = new GenreDetailViewModel(genre, service, nav);
        await vm.InitializeAsync();

        Assert.True(vm.IsEmpty);
        Assert.False(vm.HasArtists);
        Assert.False(vm.HasAlbums);
        Assert.False(vm.HasTracks);
    }

    [Fact]
    public async Task GenresViewModel_OpenGenre_NavigatesToDetailInsteadOfPlaying()
    {
        var genre = new Genre { ItemId = "7", Name = "Rock", Provider = "library" };
        var service = new FakeMusicAssistantService
        {
            GenresPageProvider = (_, _, _) => [genre]
        };
        var nav = new FakeNavigationService();
        var vm = new GenresViewModel(service, nav);
        await vm.InitializeAsync();

        var card = Assert.Single(vm.Genres);
        ((IMediaCardHost)vm).OpenCardCommand.Execute(card);

        Assert.Single(nav.OpenedGenres);
        Assert.Equal("Rock", nav.OpenedGenres[0].Name);
        Assert.Empty(nav.PlayedItems);
    }

    [Fact]
    public async Task InitializeAsync_StaleReloadDoesNotOverwriteNewerData()
    {
        var firstEntered = new TaskCompletionSource();
        var releaseFirst = new TaskCompletionSource();
        var callCount = 0;

        var service = new FakeMusicAssistantService
        {
            GenreArtistsProvider = _ =>
            {
                var call = Interlocked.Increment(ref callCount);
                if (call == 1)
                {
                    firstEntered.SetResult();
                    releaseFirst.Task.GetAwaiter().GetResult();
                    return [new Artist { ItemId = "stale", Name = "Stale Artist", Provider = "library" }];
                }

                return [new Artist { ItemId = "fresh", Name = "Fresh Artist", Provider = "library" }];
            }
        };
        var nav = new FakeNavigationService();
        var vm = new GenreDetailViewModel(new Genre { ItemId = "1", Name = "Synthwave", Provider = "library" }, service, nav);

        var firstLoad = vm.InitializeAsync();
        await firstEntered.Task;

        var secondLoad = vm.InitializeAsync();
        await secondLoad;

        releaseFirst.SetResult();
        await firstLoad;

        Assert.Single(vm.Artists);
        Assert.Equal("Fresh Artist", vm.Artists[0].Title);
    }
}
