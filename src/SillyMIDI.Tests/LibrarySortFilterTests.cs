using System.Text.Json;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class LibrarySortFilterTests
{
    private static async Task WaitForQueryCountAsync(FakeMusicAssistantService fake, List<FakeMusicAssistantService.RecordedLibraryQuery> queries, int expectedCount)
    {
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (DateTime.UtcNow < deadline)
        {
            if (fake.GetQueryCount(queries) >= expectedCount)
            {
                return;
            }

            await Task.Delay(10);
        }

        var actual = fake.GetQueryCount(queries);
        Assert.True(actual >= expectedCount, $"Expected at least {expectedCount} queries, got {actual}.");
    }

    [Fact]
    public void LibrarySortOptions_ContainsAllEightOptionsInOrder_WithAlphabeticalDefault()
    {
        Assert.Equal(OrderBy.name, LibrarySortOptions.Default.Value);
        Assert.Equal("Alphabetical (A-Z)", LibrarySortOptions.Default.Label);

        var expected = new (OrderBy Value, string Label)[]
        {
            (OrderBy.name, "Alphabetical (A-Z)"),
            (OrderBy.name_desc, "Alphabetical (Z-A)"),
            (OrderBy.timestamp_added, "Timestamp Added"),
            (OrderBy.timestamp_added_desc, "Timestamp Added (Desc)"),
            (OrderBy.last_played, "Last Played"),
            (OrderBy.last_played_desc, "Last Played (Desc)"),
            (OrderBy.duration, "Duration"),
            (OrderBy.duration_desc, "Duration (Desc)")
        };

        Assert.Equal(expected.Length, LibrarySortOptions.All.Count);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i].Value, LibrarySortOptions.All[i].Value);
            Assert.Equal(expected[i].Label, LibrarySortOptions.All[i].Label);
        }
    }

    [Fact]
    public async Task AlbumsViewModel_SortsFiltersPaginates_AndClearsWithSingleReload()
    {
        var fake = new FakeMusicAssistantService
        {
            GenresToReturn =
            [
                new Genre { ItemId = "12", Name = "Rock" },
                new Genre { ItemId = "3", Name = "Ambient" },
                new Genre { ItemId = "12", Name = "Rock Duplicate" },
                new Genre { ItemId = "not-an-int", Name = "Ignored" },
                new Genre { ItemId = "99", Name = "   " }
            ],
            LibrarySourcesToReturn =
            [
                new LibrarySource("tidal--2", "Tidal"),
                new LibrarySource("filesystem_local--1", "Local Files"),
                new LibrarySource("tidal--2", "Tidal Dup")
            ],
            AlbumsProvider = (limit, offset, _) =>
                Enumerable.Range(offset + 1, limit)
                    .Select(i => new Album { ItemId = $"alb-{i}", Name = $"Album {i}", MediaType = MediaType.Album })
                    .ToList()
        };

        var vm = new AlbumsViewModel(fake, new FakeNavigationService());
        Assert.True(vm.SupportsAlbumTypeFilter);
        Assert.Equal(OrderBy.name, vm.CurrentOrderBy);
        Assert.Equal("Filters", vm.FilterButtonText);
        Assert.False(vm.HasActiveFilters);

        await vm.InitializeAsync();
        Assert.Equal(MediaType.Album, fake.LastGenreMediaType);
        Assert.Equal(["Ambient", "Rock"], vm.GenreOptions.Select(g => g.Label).ToArray());
        Assert.Equal(["Local Files", "Tidal"], vm.SourceOptions.Select(s => s.Label).ToArray());
        Assert.Single(fake.AlbumQueries);
        Assert.Equal(OrderBy.name, fake.AlbumQueries[0].OrderBy);
        Assert.False(fake.AlbumQueries[0].FavoriteOnly);
        Assert.Null(fake.AlbumQueries[0].GenreIds);
        Assert.Null(fake.AlbumQueries[0].AlbumTypes);
        Assert.Null(fake.AlbumQueries[0].Providers);

        // Toggle sort order to Duration (Desc)
        var durationDesc = LibrarySortOptions.All.Single(o => o.Value == OrderBy.duration_desc);
        vm.SelectedSortOption = durationDesc;
        await WaitForQueryCountAsync(fake, fake.AlbumQueries, 2);
        Assert.Equal(OrderBy.duration_desc, fake.AlbumQueries[^1].OrderBy);

        // Check favorites, genre, album type, and library source checkboxes
        vm.FavoritesOnly = true;
        await WaitForQueryCountAsync(fake, fake.AlbumQueries, 3);
        vm.GenreOptions.Single(g => g.Label == "Rock").IsSelected = true;
        await WaitForQueryCountAsync(fake, fake.AlbumQueries, 4);
        vm.AlbumTypeOptions.Single(t => t.AlbumType == AlbumType.Ep).IsSelected = true;
        await WaitForQueryCountAsync(fake, fake.AlbumQueries, 5);
        vm.SourceOptions.Single(s => s.Label == "Tidal").IsSelected = true;
        await WaitForQueryCountAsync(fake, fake.AlbumQueries, 6);

        Assert.Equal(4, vm.ActiveFilterCount);
        Assert.True(vm.HasActiveFilters);
        Assert.Equal("Filters (4)", vm.FilterButtonText);

        var filteredQuery = fake.AlbumQueries[^1];
        Assert.True(filteredQuery.FavoriteOnly);
        Assert.Equal(OrderBy.duration_desc, filteredQuery.OrderBy);
        Assert.Equal([12], filteredQuery.GenreIds);
        Assert.Equal([AlbumType.Ep], filteredQuery.AlbumTypes);
        Assert.Equal(["tidal--2"], filteredQuery.Providers);

        // LoadMore preserves active sort & filter state
        await vm.LoadMoreCommand.ExecuteAsync(null);
        Assert.Equal(7, fake.AlbumQueries.Count);
        var loadMoreQuery = fake.AlbumQueries[^1];
        Assert.Equal(50, loadMoreQuery.Offset);
        Assert.True(loadMoreQuery.FavoriteOnly);
        Assert.Equal(OrderBy.duration_desc, loadMoreQuery.OrderBy);
        Assert.Equal([12], loadMoreQuery.GenreIds);
        Assert.Equal([AlbumType.Ep], loadMoreQuery.AlbumTypes);
        Assert.Equal(["tidal--2"], loadMoreQuery.Providers);

        // Clear filters resets all checkboxes and fires exactly one reload
        var countBeforeClear = fake.AlbumQueries.Count;
        vm.ClearFiltersCommand.Execute(null);
        await WaitForQueryCountAsync(fake, fake.AlbumQueries, countBeforeClear + 1);
        await Task.Delay(30);

        Assert.Equal(countBeforeClear + 1, fake.AlbumQueries.Count);
        Assert.Equal(0, vm.ActiveFilterCount);
        Assert.False(vm.HasActiveFilters);
        Assert.Equal("Filters", vm.FilterButtonText);

        var clearedQuery = fake.AlbumQueries[^1];
        Assert.False(clearedQuery.FavoriteOnly);
        Assert.Null(clearedQuery.GenreIds);
        Assert.Null(clearedQuery.AlbumTypes);
        Assert.Null(clearedQuery.Providers);
        // Sort order stays preserved when clearing filters
        Assert.Equal(OrderBy.duration_desc, clearedQuery.OrderBy);
    }

    [Fact]
    public async Task ArtistsTracksAndPlaylists_SupportSortingAndFilters_WithoutAlbumTypeFilter()
    {
        var fake = new FakeMusicAssistantService
        {
            GenresToReturn = [new Genre { ItemId = "7", Name = "Jazz" }],
            LibrarySourcesToReturn = [new LibrarySource("spotify--1", "Spotify")]
        };
        var nav = new FakeNavigationService();

        var artists = new ArtistsViewModel(fake, nav);
        var tracks = new TracksViewModel(fake, nav);
        var playlists = new PlaylistsViewModel(fake, nav);

        Assert.False(artists.SupportsAlbumTypeFilter);
        Assert.False(tracks.SupportsAlbumTypeFilter);
        Assert.False(playlists.SupportsAlbumTypeFilter);

        await artists.InitializeAsync();
        await tracks.InitializeAsync();
        await playlists.InitializeAsync();

        // Check album type count is ignored when unsupported
        artists.AlbumTypeOptions[0].IsSelected = true;
        Assert.Equal(0, artists.ActiveFilterCount);

        // Apply sort, favorite, genre, source on Artists
        artists.SelectedSortOption = LibrarySortOptions.All.Single(o => o.Value == OrderBy.last_played_desc);
        await WaitForQueryCountAsync(fake, fake.ArtistQueries, 2);
        artists.GenreOptions[0].IsSelected = true;
        await WaitForQueryCountAsync(fake, fake.ArtistQueries, 3);
        artists.SourceOptions[0].IsSelected = true;
        await WaitForQueryCountAsync(fake, fake.ArtistQueries, 4);
        artists.FavoritesOnly = true;
        await WaitForQueryCountAsync(fake, fake.ArtistQueries, 5);

        var artistQuery = fake.ArtistQueries[^1];
        Assert.Equal(OrderBy.last_played_desc, artistQuery.OrderBy);
        Assert.True(artistQuery.FavoriteOnly);
        Assert.Equal([7], artistQuery.GenreIds);
        Assert.Equal(["spotify--1"], artistQuery.Providers);

        // Tracks
        tracks.SelectedSortOption = LibrarySortOptions.All.Single(o => o.Value == OrderBy.timestamp_added_desc);
        await WaitForQueryCountAsync(fake, fake.TrackQueries, 2);
        tracks.GenreOptions[0].IsSelected = true;
        await WaitForQueryCountAsync(fake, fake.TrackQueries, 3);
        tracks.SourceOptions[0].IsSelected = true;
        await WaitForQueryCountAsync(fake, fake.TrackQueries, 4);
        tracks.FavoritesOnly = true;
        await WaitForQueryCountAsync(fake, fake.TrackQueries, 5);

        var trackQuery = fake.TrackQueries[^1];
        Assert.Equal(OrderBy.timestamp_added_desc, trackQuery.OrderBy);
        Assert.True(trackQuery.FavoriteOnly);
        Assert.Equal([7], trackQuery.GenreIds);
        Assert.Equal(["spotify--1"], trackQuery.Providers);

        // Playlists
        playlists.SelectedSortOption = LibrarySortOptions.All.Single(o => o.Value == OrderBy.name_desc);
        await WaitForQueryCountAsync(fake, fake.PlaylistQueries, 2);
        playlists.GenreOptions[0].IsSelected = true;
        await WaitForQueryCountAsync(fake, fake.PlaylistQueries, 3);
        playlists.SourceOptions[0].IsSelected = true;
        await WaitForQueryCountAsync(fake, fake.PlaylistQueries, 4);
        playlists.FavoritesOnly = true;
        await WaitForQueryCountAsync(fake, fake.PlaylistQueries, 5);

        var playlistQuery = fake.PlaylistQueries[^1];
        Assert.Equal(OrderBy.name_desc, playlistQuery.OrderBy);
        Assert.True(playlistQuery.FavoriteOnly);
        Assert.Equal([7], playlistQuery.GenreIds);
        Assert.Equal(["spotify--1"], playlistQuery.Providers);
    }

    [Fact]
    public async Task AllLibraryViewModels_PassEverySortOptionToService()
    {
        var fake = new FakeMusicAssistantService();
        var vm = new AlbumsViewModel(fake, new FakeNavigationService());
        await vm.InitializeAsync();

        var expectedCount = 1;
        foreach (var option in LibrarySortOptions.All)
        {
            if (vm.SelectedSortOption == option)
            {
                Assert.Equal(option.Value, fake.GetLastQuery(fake.AlbumQueries).OrderBy);
                continue;
            }

            vm.SelectedSortOption = option;
            expectedCount++;
            await WaitForQueryCountAsync(fake, fake.AlbumQueries, expectedCount);
            Assert.Equal(option.Value, fake.GetLastQuery(fake.AlbumQueries).OrderBy);
        }
    }

    [Fact]
    public void ParseMusicProvidersJsonElement_FiltersDeduplicatesFallsBackAndSorts()
    {
        const string json = """
        [
          { "instance_id": "tidal--1", "domain": "tidal", "name": "Tidal HiFi", "type": "music", "available": true },
          { "instance_id": "tidal--1", "domain": "tidal", "name": "Duplicate", "type": "music", "available": true },
          { "instance_id": "fs--1", "domain": "filesystem_local", "name": "", "default_name": "Local Library", "type": "music", "available": true },
          { "instance_id": "sub--1", "domain": "subsonic_server", "type": "music", "available": true },
          { "instance_id": "raw--1", "type": "music", "available": true },
          { "instance_id": "offline--1", "domain": "spotify", "name": "Offline", "type": "music", "available": false },
          { "instance_id": "player--1", "domain": "chromecast", "name": "Cast", "type": "player", "available": true }
        ]
        """;

        using var doc = JsonDocument.Parse(json);
        var sources = MusicAssistantService.ParseMusicProvidersJsonElement(doc.RootElement);

        Assert.Equal(4, sources.Count);
        Assert.Equal("Local Library", sources[0].DisplayName);
        Assert.Equal("fs--1", sources[0].InstanceId);
        Assert.Equal("raw--1", sources[1].DisplayName);
        Assert.Equal("Subsonic Server", sources[2].DisplayName);
        Assert.Equal("Tidal HiFi", sources[3].DisplayName);
    }

    [Fact]
    public void ParseMusicProvidersJsonElement_SupportsObjectPayloads()
    {
        const string json = """
        {
          "p1": { "instance_id": "plex--1", "name": "Plex Music", "type": "music", "available": true },
          "p2": { "instance_id": "bandcamp--1", "name": "Bandcamp", "type": "music", "available": true }
        }
        """;

        using var doc = JsonDocument.Parse(json);
        var sources = MusicAssistantService.ParseMusicProvidersJsonElement(doc.RootElement);

        Assert.Equal(["Bandcamp", "Plex Music"], sources.Select(s => s.DisplayName).ToArray());
    }

    [Fact]
    public async Task GenreDropdown_UpdatesSummaryFiltersBySearch_AndClosesWithoutClearingSelections()
    {
        var fake = new FakeMusicAssistantService
        {
            GenresToReturn =
            [
                new Genre { ItemId = "1", Name = "Rock" },
                new Genre { ItemId = "2", Name = "Ambient" },
                new Genre { ItemId = "3", Name = "Blues" },
                new Genre { ItemId = "4", Name = "British Blues" }
            ]
        };

        var vm = new AlbumsViewModel(fake, new FakeNavigationService());
        Assert.Equal("No genres available", vm.GenreSummaryText);

        await vm.InitializeAsync();
        Assert.Equal("Any genre", vm.GenreSummaryText);
        Assert.Equal(4, vm.FilteredGenreOptions.Count);
        Assert.True(vm.HasFilteredGenreOptions);
        Assert.False(vm.ShowNoMatchingGenresMessage);

        // Selecting 1, 2, then 3 genres updates summary text
        vm.GenreOptions.Single(g => g.Label == "Rock").IsSelected = true;
        Assert.Equal("Rock", vm.GenreSummaryText);

        vm.GenreOptions.Single(g => g.Label == "Ambient").IsSelected = true;
        Assert.Equal("Ambient, Rock", vm.GenreSummaryText);

        vm.GenreOptions.Single(g => g.Label == "Blues").IsSelected = true;
        Assert.Equal("3 genres selected", vm.GenreSummaryText);

        // Search filters case-insensitively without losing selections
        vm.IsGenreDropdownOpen = true;
        vm.GenreSearchText = "blues";
        Assert.Equal(["Blues", "British Blues"], vm.FilteredGenreOptions.Select(g => g.Label).ToArray());
        Assert.True(vm.HasFilteredGenreOptions);
        Assert.False(vm.ShowNoMatchingGenresMessage);
        Assert.Equal("3 genres selected", vm.GenreSummaryText);
        Assert.True(vm.GenreOptions.Single(g => g.Label == "Rock").IsSelected);

        // Non-matching search shows empty message
        vm.GenreSearchText = "zzzzz";
        Assert.Empty(vm.FilteredGenreOptions);
        Assert.False(vm.HasFilteredGenreOptions);
        Assert.True(vm.ShowNoMatchingGenresMessage);

        // Clearing search restores all options
        vm.GenreSearchText = string.Empty;
        Assert.Equal(4, vm.FilteredGenreOptions.Count);
        Assert.True(vm.HasFilteredGenreOptions);
        Assert.False(vm.ShowNoMatchingGenresMessage);

        // CloseGenreDropdown closes popup & clears search while keeping selections
        vm.GenreSearchText = "amb";
        vm.CloseGenreDropdown();
        Assert.False(vm.IsGenreDropdownOpen);
        Assert.Equal(string.Empty, vm.GenreSearchText);
        Assert.Equal(4, vm.FilteredGenreOptions.Count);
        Assert.Equal("3 genres selected", vm.GenreSummaryText);

        // ClearFilters resets summary back to Any genre
        vm.ClearFiltersCommand.Execute(null);
        Assert.Equal("Any genre", vm.GenreSummaryText);
    }
}
