using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class NewLibraryPagesViewModelTests
{
    [Fact]
    public async Task AudiobooksViewModel_LoadsItemsAndTotalCount()
    {
        var service = new FakeMusicAssistantService
        {
            AudiobooksProvider = (_, _, _) =>
            [
                new Audiobook { ItemId = "ab1", Name = "Dune", Authors = ["Frank Herbert"], MediaType = MediaType.Audiobook },
                new Audiobook { ItemId = "ab2", Name = "Foundation", Publisher = "Gnome Press", MediaType = MediaType.Audiobook }
            ],
            LibraryItemCountProvider = (mt, _, _) => mt == MediaType.Audiobook ? 42 : null
        };
        var nav = new FakeNavigationService();
        var vm = new AudiobooksViewModel(service, nav);

        await vm.InitializeAsync();

        Assert.Equal("Audiobooks", vm.Title);
        Assert.Equal(2, vm.Audiobooks.Count);
        Assert.Equal("Frank Herbert", vm.Audiobooks[0].Subtitle);
        Assert.Equal("Gnome Press", vm.Audiobooks[1].Subtitle);
        Assert.Equal(42, vm.TotalCount);
        Assert.False(vm.IsEmpty);
        Assert.False(vm.CanLoadMore);
    }

    [Fact]
    public async Task PodcastsViewModel_LoadsItemsAndEmptyState()
    {
        var service = new FakeMusicAssistantService
        {
            PodcastsProvider = (_, _, _) => [],
            LibraryItemCountProvider = (mt, _, _) => mt == MediaType.Podcast ? 0 : null
        };
        var nav = new FakeNavigationService();
        var vm = new PodcastsViewModel(service, nav);

        await vm.InitializeAsync();

        Assert.Equal("Podcasts", vm.Title);
        Assert.Empty(vm.Podcasts);
        Assert.Equal(0, vm.TotalCount);
        Assert.True(vm.IsEmpty);
    }

    [Fact]
    public async Task RadioViewModel_LoadsItemsAndPaginates()
    {
        var service = new FakeMusicAssistantService
        {
            RadiosProvider = (limit, offset, _) =>
                offset == 0
                    ? Enumerable.Range(0, limit).Select(i => new Radio { ItemId = $"r{i}", Name = $"Station {i}", MediaType = MediaType.Radio }).ToList()
                    : [new Radio { ItemId = "r50", Name = "Station 50", MediaType = MediaType.Radio }],
            LibraryItemCountProvider = (mt, _, _) => mt == MediaType.Radio ? 51 : null
        };
        var nav = new FakeNavigationService();
        var vm = new RadioViewModel(service, nav);

        await vm.InitializeAsync();

        Assert.Equal(50, vm.Radios.Count);
        Assert.Equal("Radio", vm.Radios[0].Subtitle);
        Assert.True(vm.CanLoadMore);
        Assert.Equal(51, vm.TotalCount);

        await vm.LoadMoreCommand.ExecuteAsync(null);

        Assert.Equal(51, vm.Radios.Count);
        Assert.False(vm.CanLoadMore);
    }

    [Fact]
    public async Task GenresViewModel_LoadsItemsAndOpensDetailPageOnOpen()
    {
        var rock = new Genre { ItemId = "1", Name = "Rock", MediaType = MediaType.Genre };
        var service = new FakeMusicAssistantService
        {
            GenresPageProvider = (_, _, _) => [rock],
            LibraryItemCountProvider = (mt, _, _) => mt == MediaType.Genre ? 12 : null
        };
        var nav = new FakeNavigationService();
        var vm = new GenresViewModel(service, nav);

        await vm.InitializeAsync();

        Assert.Equal("Genres", vm.Title);
        Assert.Single(vm.Genres);
        Assert.Equal("Genre", vm.Genres[0].Subtitle);
        Assert.Equal(12, vm.TotalCount);

        vm.OpenGenreCommand.Execute(vm.Genres[0]);
        Assert.Single(nav.OpenedGenres);
        Assert.Same(rock, nav.OpenedGenres[0]);
        Assert.Empty(nav.PlayedItems);
    }
}
