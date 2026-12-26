using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using SillyMIDI.Views;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class HomeViewModelTests
{
    [Fact]
    public async Task ReloadCommand_MarksRecentlyPlayedAsWrap_AndOtherRecommendationsAsHorizontal()
    {
        var fake = new FakeMusicAssistantService
        {
            RecentlyPlayedToReturn =
            [
                new Item { ItemId = "r1", Name = "Recent Album", MediaType = MediaType.Album }
            ],
            RecommendationsToReturn =
            [
                new Recommendation
                {
                    ItemId = "rec1",
                    Name = "In progress",
                    Items = [new Item { ItemId = "i1", Name = "Track A", MediaType = MediaType.Track }]
                },
                new Recommendation
                {
                    ItemId = "rec2",
                    Name = "Random albums",
                    Items = [new Item { ItemId = "a1", Name = "Album B", MediaType = MediaType.Album }]
                }
            ]
        };
        var vm = new HomeViewModel(fake, new FakeNavigationService());

        await vm.ReloadCommand.ExecuteAsync(null);

        Assert.Equal(3, vm.Recommendations.Count);
        Assert.Equal("Recently played", vm.Recommendations[0].Title);
        Assert.True(vm.Recommendations[0].UseWrapLayout);
        Assert.Equal("In progress", vm.Recommendations[1].Title);
        Assert.False(vm.Recommendations[1].UseWrapLayout);
        Assert.Equal("Random albums", vm.Recommendations[2].Title);
        Assert.False(vm.Recommendations[2].UseWrapLayout);
    }

    [Fact]
    public async Task ReloadCommand_MarksRecommendationNamedRecentlyPlayedAsWrap_CaseInsensitive()
    {
        var fake = new FakeMusicAssistantService
        {
            RecommendationsToReturn =
            [
                new Recommendation
                {
                    ItemId = "rec-rp",
                    Name = "  Recently Played  ",
                    Items = [new Item { ItemId = "a1", Name = "Album A", MediaType = MediaType.Album }]
                },
                new Recommendation
                {
                    ItemId = "rec-other",
                    Name = "Suggested artists",
                    Items = [new Item { ItemId = "ar1", Name = "Artist 1", MediaType = MediaType.Artist }]
                }
            ]
        };
        var vm = new HomeViewModel(fake, new FakeNavigationService());

        await vm.ReloadCommand.ExecuteAsync(null);

        Assert.Equal(2, vm.Recommendations.Count);
        Assert.True(vm.Recommendations[0].UseWrapLayout);
        Assert.False(vm.Recommendations[1].UseWrapLayout);
    }

    [Fact]
    public void HomeSectionTemplateSelector_MatchesSection_AndDispatchesByUseWrapLayout()
    {
        var wrapStub = new StubDataTemplate();
        var horizontalStub = new StubDataTemplate();
        var selector = new HomeSectionTemplateSelector
        {
            WrapTemplate = wrapStub,
            HorizontalTemplate = horizontalStub
        };

        var wrapSection = new RecommendationSectionViewModel("Recently played", null, [], useWrapLayout: true);
        var horizontalSection = new RecommendationSectionViewModel("In progress", null, [], useWrapLayout: false);

        Assert.True(selector.Match(wrapSection));
        Assert.True(selector.Match(horizontalSection));
        Assert.False(selector.Match("not-a-section"));
        Assert.False(selector.Match(null));

        Assert.Null(selector.Build(wrapSection));
        Assert.Equal(1, wrapStub.BuildCount);
        Assert.Same(wrapSection, wrapStub.LastArg);
        Assert.Equal(0, horizontalStub.BuildCount);

        Assert.Null(selector.Build(horizontalSection));
        Assert.Equal(1, wrapStub.BuildCount);
        Assert.Equal(1, horizontalStub.BuildCount);
        Assert.Same(horizontalSection, horizontalStub.LastArg);

        Assert.Null(selector.Build("not-a-section"));
        Assert.Equal(1, wrapStub.BuildCount);
        Assert.Equal(1, horizontalStub.BuildCount);
    }

    [Fact]
    public async Task ReloadCommand_FetchesTwoStepRecommendationItems_PreservesOrder_SkipsDuplicateRecentlyPlayed_AndIsolatesRowErrors()
    {
        var fake = new FakeMusicAssistantService
        {
            RecentlyPlayedToReturn =
            [
                new Item { ItemId = "rp1", Name = "Last Track", MediaType = MediaType.Track }
            ],
            RecommendationsToReturn =
            [
                new Recommendation { ItemId = "rec-rp", Provider = "library", Name = "Recently played", Items = [] },
                new Recommendation { ItemId = "rec-1", Provider = "spotify", Name = "Made for you", Items = null },
                new Recommendation { ItemId = "rec-fail", Provider = "broken", Name = "Broken row", Items = [] },
                new Recommendation { ItemId = "rec-2", Provider = "library", Name = "Fresh picks", Items = [] }
            ],
            RecommendationItemsProvider = (provider, itemId) => (provider, itemId) switch
            {
                ("spotify", "rec-1") => [new Item { ItemId = "sp1", Name = "Daily Mix", MediaType = MediaType.Playlist }],
                ("broken", "rec-fail") => throw new IOException("provider timeout"),
                ("library", "rec-2") => [new Item { ItemId = "lib1", Name = "Library Album", MediaType = MediaType.Album }],
                _ => []
            }
        };

        var vm = new HomeViewModel(fake, new FakeNavigationService());
        await vm.ReloadCommand.ExecuteAsync(null);

        Assert.Equal(["Recently played", "Made for you", "Fresh picks"], vm.Recommendations.Select(s => s.Title).ToArray());
        Assert.DoesNotContain(fake.RecommendationItemCalls, c => c.ItemId == "rec-rp");
        Assert.Contains(("spotify", "rec-1"), fake.RecommendationItemCalls);
        Assert.Contains(("broken", "rec-fail"), fake.RecommendationItemCalls);
        Assert.Contains(("library", "rec-2"), fake.RecommendationItemCalls);
        Assert.Null(vm.ErrorMessage);
    }

    [Fact]
    public async Task ReloadCommand_AddsTopSectionsBetweenRecentlyPlayedAndRecommendations_FormatsPlayCounts_AndSynthesizesUri()
    {
        using var artistsDoc = JsonDocument.Parse("""[{"item_id":"ar1","provider":"library","name":"Pink Floyd"}]""");
        var fake = new FakeMusicAssistantService
        {
            CurrentUserName = "Paul",
            RecentlyPlayedToReturn =
            [
                new Item { ItemId = "rp1", Name = "Recent", MediaType = MediaType.Track }
            ],
            RecommendationsToReturn =
            [
                new Recommendation
                {
                    ItemId = "rec1",
                    Name = "Discover",
                    Items = [new Item { ItemId = "d1", Name = "Discover Album", MediaType = MediaType.Album }]
                }
            ],
            TopItemsProvider = (mediaType, period, limit) => mediaType switch
            {
                MediaType.Artist =>
                [
                    new TopItemResult
                    {
                        PlayCount = 12,
                        Item = new ItemMapping { ItemId = "ar1", Provider = "library", Name = "Pink Floyd", MediaType = MediaType.Artist }
                    }
                ],
                MediaType.Album =>
                [
                    new TopItemResult
                    {
                        PlayCount = 1,
                        Item = new ItemMapping
                        {
                            ItemId = "al1",
                            Provider = "library",
                            Name = "Wish You Were Here",
                            MediaType = MediaType.Album,
                            AdditionalProperties = new Dictionary<string, JsonElement>
                            {
                                ["artists"] = artistsDoc.RootElement.Clone()
                            }
                        }
                    }
                ],
                MediaType.Track =>
                [
                    new TopItemResult
                    {
                        PlayCount = 5,
                        Item = new ItemMapping
                        {
                            ItemId = "tr1",
                            Provider = "library",
                            Name = "Time",
                            MediaType = MediaType.Track,
                            Uri = null,
                            AdditionalProperties = new Dictionary<string, JsonElement>
                            {
                                ["artists"] = artistsDoc.RootElement.Clone()
                            }
                        }
                    }
                ],
                _ => []
            }
        };

        var nav = new FakeNavigationService();
        var vm = new HomeViewModel(fake, nav);
        await vm.ReloadCommand.ExecuteAsync(null);

        Assert.Equal("Welcome back, Paul", vm.GreetingSubtitle);
        Assert.True(vm.HasTopItems);
        Assert.Equal(
            ["Recently played", "Top artists", "Top albums", "Top tracks", "Discover"],
            vm.Recommendations.Select(s => s.Title).ToArray());

        var artistCard = vm.Recommendations[1].Items[0];
        var albumCard = vm.Recommendations[2].Items[0];
        var trackCard = vm.Recommendations[3].Items[0];

        Assert.Equal("12 plays", artistCard.Subtitle);
        Assert.Equal("library://artist/ar1", artistCard.Item.Uri);
        Assert.Equal("Pink Floyd · 1 play", albumCard.Subtitle);
        Assert.Equal("library://album/al1", albumCard.Item.Uri);
        Assert.Equal("Pink Floyd · 5 plays", trackCard.Subtitle);
        Assert.Equal("library://track/tr1", trackCard.Item.Uri);

        await vm.OpenCardCommand.ExecuteAsync(artistCard);
        await vm.OpenCardCommand.ExecuteAsync(albumCard);
        await vm.OpenCardCommand.ExecuteAsync(trackCard);

        Assert.Single(nav.OpenedArtists);
        Assert.Equal("ar1", nav.OpenedArtists[0].ItemId);
        Assert.Single(nav.OpenedAlbums);
        Assert.Equal("al1", nav.OpenedAlbums[0].ItemId);
        Assert.Single(nav.PlayedItems);
        Assert.Equal("library://track/tr1", nav.PlayedItems[0].Item.Uri);
    }

    [Fact]
    public async Task SelectTopPeriodCommand_RequeriesOnlyTopItems_AndUpdatesTopSections()
    {
        var fake = new FakeMusicAssistantService
        {
            RecentlyPlayedToReturn =
            [
                new Item { ItemId = "rp1", Name = "Recent", MediaType = MediaType.Track }
            ],
            RecommendationsToReturn =
            [
                new Recommendation
                {
                    ItemId = "rec1",
                    Name = "Discover",
                    Items = [new Item { ItemId = "d1", Name = "Discover Album", MediaType = MediaType.Album }]
                }
            ],
            TopItemsProvider = (mediaType, period, _) => mediaType == MediaType.Artist
                ?
                [
                    new TopItemResult
                    {
                        PlayCount = period == HomeViewModel.PeriodYear ? 99 : 10,
                        Item = new ItemMapping
                        {
                            ItemId = $"ar-{period}",
                            Provider = "library",
                            Name = $"Artist {period}",
                            MediaType = MediaType.Artist
                        }
                    }
                ]
                : []
        };

        var vm = new HomeViewModel(fake, new FakeNavigationService());
        await vm.ReloadCommand.ExecuteAsync(null);

        Assert.Equal(HomeViewModel.PeriodMonth, vm.SelectedTopPeriod);
        Assert.True(vm.IsTopPeriodMonth);
        Assert.Equal("Artist month", vm.Recommendations[1].Items[0].Title);
        Assert.Equal(1, fake.GetRecommendationsCallCount);
        Assert.Equal(1, fake.GetRecentlyPlayedCallCount);

        fake.TopItemCalls.Clear();
        await vm.SelectTopPeriodCommand.ExecuteAsync(HomeViewModel.PeriodYear);

        Assert.Equal(HomeViewModel.PeriodYear, vm.SelectedTopPeriod);
        Assert.True(vm.IsTopPeriodYear);
        Assert.False(vm.IsTopPeriodMonth);
        Assert.False(vm.IsTopItemsLoading);
        Assert.Equal(1, fake.GetRecommendationsCallCount);
        Assert.Equal(1, fake.GetRecentlyPlayedCallCount);
        Assert.Equal(3, fake.TopItemCalls.Count);
        Assert.All(fake.TopItemCalls, c => Assert.Equal(HomeViewModel.PeriodYear, c.Period));
        Assert.Equal("Artist year", vm.Recommendations[1].Items[0].Title);
        Assert.Equal("99 plays", vm.Recommendations[1].Items[0].Subtitle);
        Assert.Equal("Most played this year", vm.Recommendations[1].Subtitle);
    }

    [Fact]
    public async Task ReloadCommand_ToleratesTopItemsFailure_AndReportsErrorOnlyWhenAllSourcesFail()
    {
        var partialFake = new FakeMusicAssistantService
        {
            RecentlyPlayedToReturn = [new Item { ItemId = "rp1", Name = "Recent", MediaType = MediaType.Track }],
            RecommendationsToReturn =
            [
                new Recommendation
                {
                    ItemId = "rec1",
                    Name = "Discover",
                    Items = [new Item { ItemId = "d1", Name = "Album", MediaType = MediaType.Album }]
                }
            ],
            TopItemsProvider = (_, _, _) => throw new IOException("stats unavailable")
        };

        var partialVm = new HomeViewModel(partialFake, new FakeNavigationService());
        await partialVm.ReloadCommand.ExecuteAsync(null);

        Assert.Equal(["Recently played", "Discover"], partialVm.Recommendations.Select(s => s.Title).ToArray());
        Assert.False(partialVm.HasTopItems);
        Assert.Null(partialVm.ErrorMessage);

        var totalFake = new FailingAllHomeService();
        var totalVm = new HomeViewModel(totalFake, new FakeNavigationService());
        await totalVm.ReloadCommand.ExecuteAsync(null);

        Assert.Empty(totalVm.Recommendations);
        Assert.True(totalVm.IsEmpty);
        Assert.NotNull(totalVm.ErrorMessage);
    }

    private sealed class FailingAllHomeService : SillyMIDI.Services.IMusicAssistantService
    {
        private readonly FakeMusicAssistantService _inner = new();
        public bool IsConnected => true;
        public string? CurrentServerUrl => "http://10.0.1.20:8095";
        public string? CurrentUserName => "tester";
        public event Action<Player>? PlayerUpdated { add { } remove { } }
        public event Action<string>? PlayerRemoved { add { } remove { } }
        public event Action<PlayerQueue>? QueueUpdated { add { } remove { } }
        public event Action<string>? QueueItemsUpdated { add { } remove { } }
        public event Action<SillyMIDI.Services.QueueTimeUpdatedEvent>? QueueTimeUpdated { add { } remove { } }
        public event Action? Reconnected { add { } remove { } }
        public event Action<string?>? Disconnected { add { } remove { } }
        public Task<SillyMIDI.Services.AuthResult> LoginWithCredentialsAsync(string serverUrl, string username, string password, CancellationToken cancellationToken = default) => _inner.LoginWithCredentialsAsync(serverUrl, username, password, cancellationToken);
        public Task<SillyMIDI.Services.AuthResult> ConnectWithTokenAsync(string serverUrl, string token, CancellationToken cancellationToken = default) => _inner.ConnectWithTokenAsync(serverUrl, token, cancellationToken);
        public Task DisconnectAsync() => _inner.DisconnectAsync();
        public Task<IReadOnlyList<Player>> GetPlayersAsync() => _inner.GetPlayersAsync();
        public Task<PlayerQueue?> GetActiveQueueAsync(string playerId) => _inner.GetActiveQueueAsync(playerId);
        public Task<IReadOnlyList<QueuedItem>> GetQueueItemsAsync(string queueId, int limit = 200, int offset = 0) => _inner.GetQueueItemsAsync(queueId, limit, offset);
        public Task PlayQueueItemAsync(string queueId, string indexOrItemId) => _inner.PlayQueueItemAsync(queueId, indexOrItemId);
        public Task RemoveQueueItemAsync(string queueId, string itemIdOrIndex) => _inner.RemoveQueueItemAsync(queueId, itemIdOrIndex);
        public Task ClearQueueAsync(string queueId) => _inner.ClearQueueAsync(queueId);
        public Task MoveQueueItemAsync(string queueId, string queueItemId, int posShift) => _inner.MoveQueueItemAsync(queueId, queueItemId, posShift);
        public Task PlayMediaAsync(string queueId, MediaItemBase item, PlayMode mode = PlayMode.Play, bool radioMode = false) => _inner.PlayMediaAsync(queueId, item, mode, radioMode);
        public Task PlayPauseAsync(string playerId) => _inner.PlayPauseAsync(playerId);
        public Task StopAsync(string playerId) => _inner.StopAsync(playerId);
        public Task NextAsync(string playerId) => _inner.NextAsync(playerId);
        public Task PreviousAsync(string playerId) => _inner.PreviousAsync(playerId);
        public Task SeekAsync(string queueId, int positionSeconds) => _inner.SeekAsync(queueId, positionSeconds);
        public Task SetVolumeAsync(string playerId, int volumeLevel) => _inner.SetVolumeAsync(playerId, volumeLevel);
        public Task SetMuteAsync(string playerId, bool muted) => _inner.SetMuteAsync(playerId, muted);
        public Task SetGroupVolumeAsync(string playerId, int volumeLevel) => _inner.SetGroupVolumeAsync(playerId, volumeLevel);
        public Task SetGroupMuteAsync(string playerId, bool muted) => _inner.SetGroupMuteAsync(playerId, muted);
        public Task AddPlayerToGroupAsync(string targetPlayerId, string memberPlayerId) => _inner.AddPlayerToGroupAsync(targetPlayerId, memberPlayerId);
        public Task RemovePlayerFromGroupAsync(string targetPlayerId, string memberPlayerId) => _inner.RemovePlayerFromGroupAsync(targetPlayerId, memberPlayerId);
        public Task SetShuffleAsync(string queueId, bool shuffleEnabled) => _inner.SetShuffleAsync(queueId, shuffleEnabled);
        public Task SetRepeatAsync(string queueId, RepeatMode repeatMode) => _inner.SetRepeatAsync(queueId, repeatMode);
        public Task SetCrossfadeAsync(string queueId, bool enabled) => _inner.SetCrossfadeAsync(queueId, enabled);
        public Task SetAutoplayAsync(string queueId, bool enabled) => _inner.SetAutoplayAsync(queueId, enabled);
        public Task SetPlaybackSpeedAsync(string queueId, double speed) => _inner.SetPlaybackSpeedAsync(queueId, speed);
        public Task SetPowerAsync(string playerId, bool powered) => _inner.SetPowerAsync(playerId, powered);
        public Task<IReadOnlyList<Recommendation>> GetRecommendationsAsync() => Task.FromException<IReadOnlyList<Recommendation>>(new IOException("rec failed"));
        public Task<IReadOnlyList<Item>> GetRecommendationItemsAsync(string provider, string itemId, CancellationToken cancellationToken = default) => Task.FromException<IReadOnlyList<Item>>(new IOException("rec items failed"));
        public Task<IReadOnlyList<Item>> GetRecentlyPlayedAsync(int limit = 20) => Task.FromException<IReadOnlyList<Item>>(new IOException("recent failed"));
        public Task<IReadOnlyList<TopItemResult>> GetTopItemsAsync(MediaType mediaType, string period = "month", int limit = 12, CancellationToken cancellationToken = default) => Task.FromException<IReadOnlyList<TopItemResult>>(new IOException("top failed"));
        public Task<Search> SearchAsync(string query, int limit = 25, bool libraryOnly = false) => _inner.SearchAsync(query, limit, libraryOnly);
        public Task<IReadOnlyList<Artist>> GetArtistsAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name, IReadOnlyList<int>? genreIds = null, IReadOnlyList<string>? providers = null, CancellationToken cancellationToken = default) => _inner.GetArtistsAsync(limit, offset, favoriteOnly, order, genreIds, providers, cancellationToken);
        public Task<IReadOnlyList<Album>> GetArtistAlbumsAsync(string artistId, string provider) => _inner.GetArtistAlbumsAsync(artistId, provider);
        public Task<IReadOnlyList<Item>> GetArtistTracksAsync(string artistId, string provider) => _inner.GetArtistTracksAsync(artistId, provider);
        public Task<IReadOnlyList<Artist>> GetSimilarArtistsAsync(string artistId, string provider) => _inner.GetSimilarArtistsAsync(artistId, provider);
        public Task<IReadOnlyList<Album>> GetAlbumsAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name, IReadOnlyList<int>? genreIds = null, IReadOnlyList<AlbumType>? albumTypes = null, IReadOnlyList<string>? providers = null, CancellationToken cancellationToken = default) => _inner.GetAlbumsAsync(limit, offset, favoriteOnly, order, genreIds, albumTypes, providers, cancellationToken);
        public Task<IReadOnlyList<Item>> GetAlbumTracksAsync(string albumId, string provider) => _inner.GetAlbumTracksAsync(albumId, provider);
        public Task<IReadOnlyList<Item>> GetTracksAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name, IReadOnlyList<int>? genreIds = null, IReadOnlyList<string>? providers = null, CancellationToken cancellationToken = default) => _inner.GetTracksAsync(limit, offset, favoriteOnly, order, genreIds, providers, cancellationToken);
        public Task<IReadOnlyList<Playlist>> GetPlaylistsAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name, IReadOnlyList<int>? genreIds = null, IReadOnlyList<string>? providers = null) => _inner.GetPlaylistsAsync(limit, offset, favoriteOnly, order, genreIds, providers);
        public Task<IReadOnlyList<Item>> GetPlaylistTracksAsync(string playlistId, string provider) => _inner.GetPlaylistTracksAsync(playlistId, provider);
        public Task<IReadOnlyList<Genre>> GetGenresAsync(MediaType? mediaType = null, CancellationToken cancellationToken = default) => _inner.GetGenresAsync(mediaType, cancellationToken);
        public Task<IReadOnlyList<SillyMIDI.Services.LibrarySource>> GetLibrarySourcesAsync(CancellationToken cancellationToken = default) => _inner.GetLibrarySourcesAsync(cancellationToken);
        public Task<Track?> GetTrackAsync(string itemId, string providerInstanceIdOrDomain) => _inner.GetTrackAsync(itemId, providerInstanceIdOrDomain);
        public Task<SillyMIDI.Services.TrackLyricsResult?> GetTrackLyricsAsync(Track track, CancellationToken cancellationToken = default) => _inner.GetTrackLyricsAsync(track, cancellationToken);
        public Task<IReadOnlyList<double>?> GetWaveformAsync(string itemId, string providerInstanceIdOrDomain, CancellationToken cancellationToken = default) => _inner.GetWaveformAsync(itemId, providerInstanceIdOrDomain, cancellationToken);
        public Task<bool> PairSendspinPlayerAsync(string pairingToken, CancellationToken cancellationToken = default) => _inner.PairSendspinPlayerAsync(pairingToken, cancellationToken);
        public Task ToggleFavoriteAsync(MediaItemBase item) => _inner.ToggleFavoriteAsync(item);
        public Task<Playlist?> CreatePlaylistAsync(string name, CancellationToken cancellationToken = default) => _inner.CreatePlaylistAsync(name, cancellationToken);
        public Task<Playlist?> UpdatePlaylistAsync(Playlist playlist, string newName, string? description = null, CancellationToken cancellationToken = default) => _inner.UpdatePlaylistAsync(playlist, newName, description, cancellationToken);
        public Task DeletePlaylistAsync(string itemId, CancellationToken cancellationToken = default) => _inner.DeletePlaylistAsync(itemId, cancellationToken);
        public Task AddTracksToPlaylistAsync(string playlistId, IReadOnlyList<string> uris, CancellationToken cancellationToken = default) => _inner.AddTracksToPlaylistAsync(playlistId, uris, cancellationToken);
        public Task RemoveTracksFromPlaylistAsync(string playlistId, IReadOnlyList<int> positions, CancellationToken cancellationToken = default) => _inner.RemoveTracksFromPlaylistAsync(playlistId, positions, cancellationToken);
        public Task MovePlaylistTrackAsync(string playlistId, int fromPosition, int toPosition, string? uri = null, CancellationToken cancellationToken = default) => _inner.MovePlaylistTrackAsync(playlistId, fromPosition, toPosition, uri, cancellationToken);
        public Task SaveQueueAsPlaylistAsync(string queueId, string name, CancellationToken cancellationToken = default) => _inner.SaveQueueAsPlaylistAsync(queueId, name, cancellationToken);
        public Task AddToLibraryAsync(MediaItemBase item, CancellationToken cancellationToken = default) => _inner.AddToLibraryAsync(item, cancellationToken);
        public Task RemoveFromLibraryAsync(MediaItemBase item, CancellationToken cancellationToken = default) => _inner.RemoveFromLibraryAsync(item, cancellationToken);
    }

    private sealed class StubDataTemplate : IDataTemplate
    {
        public int BuildCount { get; private set; }
        public object? LastArg { get; private set; }

        public Control? Build(object? param)
        {
            BuildCount++;
            LastArg = param;
            return null;
        }

        public bool Match(object? data) => data is RecommendationSectionViewModel;
    }
}
