using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.Tests.Fakes;

internal sealed class FakeMusicAssistantService : IMusicAssistantService
{
    public bool IsConnected { get; set; }
    public string? CurrentServerUrl { get; set; } = "10.0.1.20:8095";
    public string? CurrentUserName { get; set; } = "tester";
    public bool PlayPauseCalled { get; private set; }
    public bool StopCalled { get; private set; }
    public bool LastPlayRadioMode { get; private set; }
    public PlayMode? LastPlayMode { get; private set; }
    public RepeatMode? LastRepeatMode { get; private set; }

    public event Action<Player>? PlayerUpdated;
    public event Action<string>? PlayerRemoved;
    public event Action<PlayerQueue>? QueueUpdated;
    public event Action<string>? QueueItemsUpdated;
    public event Action<QueueTimeUpdatedEvent>? QueueTimeUpdated;
    public event Action? Reconnected;
    public event Action<string?>? Disconnected;

    public Task<AuthResult> LoginWithCredentialsAsync(string serverUrl, string username, string password, CancellationToken cancellationToken = default)
        => Task.FromResult(username == "ok"
            ? new AuthResult(true, Token: "token-xyz")
            : new AuthResult(false, ErrorMessage: "Invalid credentials"));

    public Task<AuthResult> ConnectWithTokenAsync(string serverUrl, string token, CancellationToken cancellationToken = default)
        => Task.FromResult(new AuthResult(true, Token: token));

    public Task DisconnectAsync() => Task.CompletedTask;

    public IReadOnlyList<Player> PlayersToReturn { get; set; } =
    [
        new Player { PlayerId = "p1", DisplayName = "Living Room", Available = true, Powered = true, PlaybackState = PlaybackState.Paused, VolumeLevel = 42 }
    ];

    public Task<IReadOnlyList<Player>> GetPlayersAsync()
        => Task.FromResult(PlayersToReturn);

    public PlayerQueue ActiveQueueToReturn { get; set; } = new PlayerQueue { QueueId = "q1", ShuffleEnabled = false, RepeatMode = RepeatMode.Off };
    public Task<PlayerQueue?> GetActiveQueueAsync(string playerId)
        => Task.FromResult<PlayerQueue?>(ActiveQueueToReturn);

    public IReadOnlyList<QueuedItem> QueueItemsToReturn { get; set; } = [];
    public int GetQueueItemsCallCount { get; private set; }
    public List<(string QueueId, string IndexOrItemId)> PlayedQueueItems { get; } = [];
    public List<(string QueueId, string ItemIdOrIndex)> RemovedQueueItems { get; } = [];
    public List<string> ClearedQueues { get; } = [];
    public List<(string QueueId, string QueueItemId, int PosShift)> MovedQueueItems { get; } = [];
    public Task<IReadOnlyList<QueuedItem>> GetQueueItemsAsync(string queueId, int limit = 200, int offset = 0)
    {
        GetQueueItemsCallCount++;
        return Task.FromResult<IReadOnlyList<QueuedItem>>(QueueItemsToReturn.Skip(offset).Take(limit).ToList());
    }
    public Task PlayQueueItemAsync(string queueId, string indexOrItemId)
    {
        PlayedQueueItems.Add((queueId, indexOrItemId));
        return Task.CompletedTask;
    }
    public Task RemoveQueueItemAsync(string queueId, string itemIdOrIndex)
    {
        RemovedQueueItems.Add((queueId, itemIdOrIndex));
        return Task.CompletedTask;
    }
    public Task ClearQueueAsync(string queueId)
    {
        ClearedQueues.Add(queueId);
        return Task.CompletedTask;
    }
    public Task MoveQueueItemAsync(string queueId, string queueItemId, int posShift)
    {
        MovedQueueItems.Add((queueId, queueItemId, posShift));
        return Task.CompletedTask;
    }

    public Task PlayMediaAsync(string queueId, MediaItemBase item, PlayMode mode = PlayMode.Play, bool radioMode = false)
    {
        LastPlayMode = mode;
        LastPlayRadioMode = radioMode;
        return Task.CompletedTask;
    }
    public Task PlayPauseAsync(string playerId) { PlayPauseCalled = true; return Task.CompletedTask; }
    public Task StopAsync(string playerId) { StopCalled = true; return Task.CompletedTask; }
    public Task NextAsync(string playerId) => Task.CompletedTask;
    public Task PreviousAsync(string playerId) => Task.CompletedTask;
    public int? LastSeekPositionSeconds { get; private set; }
    public Task SeekAsync(string queueId, int positionSeconds) { LastSeekPositionSeconds = positionSeconds; return Task.CompletedTask; }
    public List<(string PlayerId, int VolumeLevel)> VolumeCalls { get; } = [];
    public List<(string PlayerId, bool Muted)> MuteCalls { get; } = [];
    public List<(string PlayerId, int VolumeLevel)> GroupVolumeCalls { get; } = [];
    public List<(string PlayerId, bool Muted)> GroupMuteCalls { get; } = [];
    public List<(string TargetPlayerId, string MemberPlayerId)> AddedToGroupCalls { get; } = [];
    public List<(string TargetPlayerId, string MemberPlayerId)> RemovedFromGroupCalls { get; } = [];
    public List<(string SourceQueueId, string TargetQueueId, bool? AutoPlay)> TransferQueueCalls { get; } = [];

    public Task SetVolumeAsync(string playerId, int volumeLevel)
    {
        VolumeCalls.Add((playerId, volumeLevel));
        return Task.CompletedTask;
    }

    public Task SetMuteAsync(string playerId, bool muted)
    {
        MuteCalls.Add((playerId, muted));
        return Task.CompletedTask;
    }

    public Task SetGroupVolumeAsync(string playerId, int volumeLevel)
    {
        GroupVolumeCalls.Add((playerId, volumeLevel));
        return Task.CompletedTask;
    }

    public Task SetGroupMuteAsync(string playerId, bool muted)
    {
        GroupMuteCalls.Add((playerId, muted));
        return Task.CompletedTask;
    }

    public Task AddPlayerToGroupAsync(string targetPlayerId, string memberPlayerId)
    {
        AddedToGroupCalls.Add((targetPlayerId, memberPlayerId));
        return Task.CompletedTask;
    }

    public Task RemovePlayerFromGroupAsync(string targetPlayerId, string memberPlayerId)
    {
        RemovedFromGroupCalls.Add((targetPlayerId, memberPlayerId));
        return Task.CompletedTask;
    }

    public Task TransferQueueAsync(string sourceQueueId, string targetQueueId, bool? autoPlay = null, CancellationToken cancellationToken = default)
    {
        TransferQueueCalls.Add((sourceQueueId, targetQueueId, autoPlay));
        return Task.CompletedTask;
    }
    public bool LastCrossfadeEnabled { get; private set; }
    public bool LastAutoplayEnabled { get; private set; }
    public double LastPlaybackSpeed { get; private set; } = 1.0;
    public Task SetShuffleAsync(string queueId, bool shuffleEnabled) => Task.CompletedTask;
    public Task SetRepeatAsync(string queueId, RepeatMode repeatMode) { LastRepeatMode = repeatMode; return Task.CompletedTask; }
    public Task SetCrossfadeAsync(string queueId, bool enabled) { LastCrossfadeEnabled = enabled; return Task.CompletedTask; }
    public Task SetAutoplayAsync(string queueId, bool enabled) { LastAutoplayEnabled = enabled; return Task.CompletedTask; }
    public Task SetPlaybackSpeedAsync(string queueId, double speed) { LastPlaybackSpeed = speed; return Task.CompletedTask; }
    public List<(string PlayerId, int? Seconds, SleepTimerMode? Mode)> SleepTimerSetCalls { get; } = [];
    public List<string> SleepTimerClearCalls { get; } = [];
    public double? SleepTimerExpiresAtToReturn { get; set; }

    public Task<double?> SetSleepTimerAsync(string playerId, int? seconds = null, SleepTimerMode? mode = null, CancellationToken cancellationToken = default)
    {
        SleepTimerSetCalls.Add((playerId, seconds, mode));
        return Task.FromResult(SleepTimerExpiresAtToReturn ?? (seconds is > 0 ? DateTimeOffset.UtcNow.AddSeconds(seconds.Value).ToUnixTimeMilliseconds() / 1000.0 : null));
    }

    public Task<double?> GetSleepTimerAsync(string playerId, CancellationToken cancellationToken = default)
        => Task.FromResult(SleepTimerExpiresAtToReturn);

    public Task ClearSleepTimerAsync(string playerId, CancellationToken cancellationToken = default)
    {
        SleepTimerClearCalls.Add(playerId);
        SleepTimerExpiresAtToReturn = null;
        return Task.CompletedTask;
    }

    public Task SetPowerAsync(string playerId, bool powered) => Task.CompletedTask;
    public IReadOnlyList<Recommendation> RecommendationsToReturn { get; set; } = [];
    public int GetRecommendationsCallCount { get; private set; }
    public Task<IReadOnlyList<Recommendation>> GetRecommendationsAsync()
    {
        GetRecommendationsCallCount++;
        return Task.FromResult(RecommendationsToReturn);
    }

    public IReadOnlyList<Item> RecommendationItemsToReturn { get; set; } = [];
    public Func<string, string, IReadOnlyList<Item>>? RecommendationItemsProvider { get; set; }
    public List<(string Provider, string ItemId)> RecommendationItemCalls { get; } = [];
    public Task<IReadOnlyList<Item>> GetRecommendationItemsAsync(string provider, string itemId, CancellationToken cancellationToken = default)
    {
        lock (_queryLock)
        {
            RecommendationItemCalls.Add((provider, itemId));
        }

        return Task.FromResult(RecommendationItemsProvider is not null
            ? RecommendationItemsProvider(provider, itemId)
            : RecommendationItemsToReturn);
    }

    public IReadOnlyList<Item> RecentlyPlayedToReturn { get; set; } = [];
    public int GetRecentlyPlayedCallCount { get; private set; }
    public Task<IReadOnlyList<Item>> GetRecentlyPlayedAsync(int limit = 20)
    {
        GetRecentlyPlayedCallCount++;
        return Task.FromResult<IReadOnlyList<Item>>(RecentlyPlayedToReturn.Take(limit).ToList());
    }

    public IReadOnlyList<TopItemResult> TopItemsToReturn { get; set; } = [];
    public Func<MediaType, string, int, IReadOnlyList<TopItemResult>>? TopItemsProvider { get; set; }
    public List<(MediaType MediaType, string Period, int Limit)> TopItemCalls { get; } = [];
    public Task<IReadOnlyList<TopItemResult>> GetTopItemsAsync(MediaType mediaType, string period = "month", int limit = 12, CancellationToken cancellationToken = default)
    {
        lock (_queryLock)
        {
            TopItemCalls.Add((mediaType, period, limit));
        }

        return Task.FromResult(TopItemsProvider is not null
            ? TopItemsProvider(mediaType, period, limit)
            : TopItemsToReturn);
    }
    public Task<Search> SearchAsync(string query, int limit = 25, bool libraryOnly = false) => Task.FromResult(new Search());
    public sealed record RecordedLibraryQuery(
        int Limit,
        int Offset,
        bool FavoriteOnly,
        OrderBy OrderBy,
        IReadOnlyList<int>? GenreIds,
        IReadOnlyList<AlbumType>? AlbumTypes,
        IReadOnlyList<string>? Providers);

    private readonly object _queryLock = new();
    public object QueryLock => _queryLock;
    public List<RecordedLibraryQuery> ArtistQueries { get; } = [];
    public List<RecordedLibraryQuery> AlbumQueries { get; } = [];
    public List<RecordedLibraryQuery> TrackQueries { get; } = [];
    public List<RecordedLibraryQuery> PlaylistQueries { get; } = [];

    public RecordedLibraryQuery GetLastQuery(List<RecordedLibraryQuery> queries)
    {
        lock (_queryLock)
        {
            return queries[^1];
        }
    }

    public int GetQueryCount(List<RecordedLibraryQuery> queries)
    {
        lock (_queryLock)
        {
            return queries.Count;
        }
    }
    public List<RecordedLibraryQuery> AudiobookQueries { get; } = [];
    public List<RecordedLibraryQuery> PodcastQueries { get; } = [];
    public List<RecordedLibraryQuery> RadioQueries { get; } = [];
    public List<RecordedLibraryQuery> GenrePageQueries { get; } = [];

    public IReadOnlyList<Genre> GenresToReturn { get; set; } = [];
    public MediaType? LastGenreMediaType { get; private set; }
    public IReadOnlyList<LibrarySource> LibrarySourcesToReturn { get; set; } = [];
    public Func<int, int, bool, IReadOnlyList<Artist>>? ArtistsProvider { get; set; }
    public Func<int, int, bool, IReadOnlyList<Album>>? AlbumsProvider { get; set; }
    public Func<int, int, bool, IReadOnlyList<Playlist>>? PlaylistsProvider { get; set; }
    public Func<int, int, bool, IReadOnlyList<Audiobook>>? AudiobooksProvider { get; set; }
    public Func<int, int, bool, IReadOnlyList<Podcast>>? PodcastsProvider { get; set; }
    public Func<int, int, bool, IReadOnlyList<Radio>>? RadiosProvider { get; set; }
    public Func<int, int, bool, IReadOnlyList<Genre>>? GenresPageProvider { get; set; }

    public Task<IReadOnlyList<Artist>> GetArtistsAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<int>? genreIds = null,
        IReadOnlyList<string>? providers = null,
        CancellationToken cancellationToken = default)
    {
        lock (_queryLock)
        {
            ArtistQueries.Add(new RecordedLibraryQuery(limit, offset, favoriteOnly, order, genreIds, null, providers));
        }

        return Task.FromResult(ArtistsProvider is not null ? ArtistsProvider(limit, offset, favoriteOnly) : []);
    }

    public Func<string, string, IReadOnlyList<Album>>? ArtistAlbumsProvider { get; set; }
    public Func<string, string, IReadOnlyList<Item>>? ArtistTracksProvider { get; set; }
    public Func<string, string, IReadOnlyList<Artist>>? SimilarArtistsProvider { get; set; }
    public Func<string, IReadOnlyList<Artist>>? GenreArtistsProvider { get; set; }
    public Func<string, IReadOnlyList<Album>>? GenreAlbumsProvider { get; set; }
    public Func<string, IReadOnlyList<MediaItemBase>>? GenreTracksProvider { get; set; }

    public Task<IReadOnlyList<Artist>> GetGenreArtistsAsync(string genreId, int limit = 50, int offset = 0, CancellationToken cancellationToken = default)
        => Task.FromResult(GenreArtistsProvider is not null ? GenreArtistsProvider(genreId) : []);

    public Task<IReadOnlyList<Album>> GetGenreAlbumsAsync(string genreId, int limit = 50, int offset = 0, CancellationToken cancellationToken = default)
        => Task.FromResult(GenreAlbumsProvider is not null ? GenreAlbumsProvider(genreId) : []);

    public Task<IReadOnlyList<MediaItemBase>> GetGenreTracksAsync(string genreId, int limit = 50, int offset = 0, CancellationToken cancellationToken = default)
        => Task.FromResult(GenreTracksProvider is not null ? GenreTracksProvider(genreId) : []);

    public Func<MediaType, bool, IReadOnlyList<AlbumType>?, int?>? LibraryItemCountProvider { get; set; }

    public Task<int?> GetLibraryItemCountAsync(
        MediaType mediaType,
        bool favoriteOnly = false,
        IReadOnlyList<AlbumType>? albumTypes = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult(LibraryItemCountProvider?.Invoke(mediaType, favoriteOnly, albumTypes));

    public Task<IReadOnlyList<Album>> GetArtistAlbumsAsync(string artistId, string provider)
        => Task.FromResult(ArtistAlbumsProvider is not null ? ArtistAlbumsProvider(artistId, provider) : []);
    public Task<IReadOnlyList<Item>> GetArtistTracksAsync(string artistId, string provider)
        => Task.FromResult(ArtistTracksProvider is not null ? ArtistTracksProvider(artistId, provider) : []);
    public Task<IReadOnlyList<Artist>> GetSimilarArtistsAsync(string artistId, string provider)
        => Task.FromResult(SimilarArtistsProvider is not null ? SimilarArtistsProvider(artistId, provider) : []);

    public Task<IReadOnlyList<Album>> GetAlbumsAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<int>? genreIds = null,
        IReadOnlyList<AlbumType>? albumTypes = null,
        IReadOnlyList<string>? providers = null,
        CancellationToken cancellationToken = default)
    {
        lock (_queryLock)
        {
            AlbumQueries.Add(new RecordedLibraryQuery(limit, offset, favoriteOnly, order, genreIds, albumTypes, providers));
        }

        return Task.FromResult(AlbumsProvider is not null ? AlbumsProvider(limit, offset, favoriteOnly) : []);
    }

    public Task<IReadOnlyList<Item>> GetAlbumTracksAsync(string albumId, string provider) => Task.FromResult<IReadOnlyList<Item>>([]);
    public int? LastGetTracksThreadId { get; private set; }
    public Func<int, int, bool, IReadOnlyList<Item>>? TracksProvider { get; set; }

    public Task<IReadOnlyList<Item>> GetTracksAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<int>? genreIds = null,
        IReadOnlyList<string>? providers = null,
        CancellationToken cancellationToken = default)
    {
        LastGetTracksThreadId = Environment.CurrentManagedThreadId;
        lock (_queryLock)
        {
            TrackQueries.Add(new RecordedLibraryQuery(limit, offset, favoriteOnly, order, genreIds, null, providers));
        }

        if (TracksProvider is not null)
        {
            return Task.FromResult(TracksProvider(limit, offset, favoriteOnly));
        }

        IReadOnlyList<Item> items =
        [
            new Item { ItemId = "t1", Name = "Track 1", MediaType = MediaType.Track },
            new Item { ItemId = "t2", Name = "Track 2", MediaType = MediaType.Track },
            new Item { ItemId = "t3", Name = "Track 3", MediaType = MediaType.Track }
        ];
        return Task.FromResult(items);
    }

    public Task<IReadOnlyList<Playlist>> GetPlaylistsAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<int>? genreIds = null,
        IReadOnlyList<string>? providers = null)
    {
        lock (_queryLock)
        {
            PlaylistQueries.Add(new RecordedLibraryQuery(limit, offset, favoriteOnly, order, genreIds, null, providers));
        }

        return Task.FromResult(PlaylistsProvider is not null ? PlaylistsProvider(limit, offset, favoriteOnly) : []);
    }

    public Task<IReadOnlyList<Audiobook>> GetAudiobooksAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<int>? genreIds = null,
        IReadOnlyList<string>? providers = null)
    {
        lock (_queryLock)
        {
            AudiobookQueries.Add(new RecordedLibraryQuery(limit, offset, favoriteOnly, order, genreIds, null, providers));
        }

        return Task.FromResult(AudiobooksProvider is not null ? AudiobooksProvider(limit, offset, favoriteOnly) : []);
    }

    public Task<IReadOnlyList<Podcast>> GetPodcastsAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<int>? genreIds = null,
        IReadOnlyList<string>? providers = null)
    {
        lock (_queryLock)
        {
            PodcastQueries.Add(new RecordedLibraryQuery(limit, offset, favoriteOnly, order, genreIds, null, providers));
        }

        return Task.FromResult(PodcastsProvider is not null ? PodcastsProvider(limit, offset, favoriteOnly) : []);
    }

    public Task<IReadOnlyList<Radio>> GetRadiosAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<int>? genreIds = null,
        IReadOnlyList<string>? providers = null)
    {
        lock (_queryLock)
        {
            RadioQueries.Add(new RecordedLibraryQuery(limit, offset, favoriteOnly, order, genreIds, null, providers));
        }

        return Task.FromResult(RadiosProvider is not null ? RadiosProvider(limit, offset, favoriteOnly) : []);
    }

    public Task<IReadOnlyList<Genre>> GetGenresPageAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<string>? providers = null)
    {
        lock (_queryLock)
        {
            GenrePageQueries.Add(new RecordedLibraryQuery(limit, offset, favoriteOnly, order, null, null, providers));
        }

        return Task.FromResult(GenresPageProvider is not null ? GenresPageProvider(limit, offset, favoriteOnly) : []);
    }

    public Task<IReadOnlyList<Genre>> GetGenresAsync(MediaType? mediaType = null, CancellationToken cancellationToken = default)
    {
        LastGenreMediaType = mediaType;
        return Task.FromResult(GenresToReturn);
    }

    public Task<IReadOnlyList<LibrarySource>> GetLibrarySourcesAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(LibrarySourcesToReturn);
    public Track? TrackToReturn { get; set; }
    public int GetTrackCallCount { get; private set; }
    public Task<Track?> GetTrackAsync(string itemId, string providerInstanceIdOrDomain)
    {
        GetTrackCallCount++;
        return Task.FromResult(TrackToReturn);
    }

    public TrackLyricsResult? TrackLyricsToReturn { get; set; }
    public int GetTrackLyricsCallCount { get; private set; }
    public Task<TrackLyricsResult?> GetTrackLyricsAsync(Track track, CancellationToken cancellationToken = default)
    {
        GetTrackLyricsCallCount++;
        return Task.FromResult(TrackLyricsToReturn);
    }

    public IReadOnlyList<double>? WaveformToReturn { get; set; }
    public Func<string, string, int, IReadOnlyList<double>?>? WaveformProvider { get; set; }
    public List<(string ItemId, string Provider)> WaveformCalls { get; } = [];
    public Task<IReadOnlyList<double>?> GetWaveformAsync(string itemId, string providerInstanceIdOrDomain, CancellationToken cancellationToken = default)
    {
        WaveformCalls.Add((itemId, providerInstanceIdOrDomain));
        if (WaveformProvider is not null)
        {
            return Task.FromResult(WaveformProvider(itemId, providerInstanceIdOrDomain, WaveformCalls.Count));
        }

        return Task.FromResult(WaveformToReturn);
    }
    public Task<IReadOnlyList<Item>> GetPlaylistTracksAsync(string playlistId, string provider) => Task.FromResult<IReadOnlyList<Item>>([]);
    public bool PairSendspinResult { get; set; } = true;
    public List<string> PairingTokensSubmitted { get; } = [];
    public Task<bool> PairSendspinPlayerAsync(string pairingToken, CancellationToken cancellationToken = default)
    {
        PairingTokensSubmitted.Add(pairingToken);
        return Task.FromResult(PairSendspinResult);
    }
    public Task ToggleFavoriteAsync(MediaItemBase item) { item.Favorite = !item.Favorite; return Task.CompletedTask; }

    public List<string> CreatedPlaylists { get; } = [];
    public List<string> DeletedPlaylists { get; } = [];
    public List<(string PlaylistId, IReadOnlyList<string> Uris)> AddedPlaylistTracks { get; } = [];
    public List<(string PlaylistId, IReadOnlyList<int> Positions)> RemovedPlaylistTracks { get; } = [];
    public List<(string PlaylistId, int From, int To)> MovedPlaylistTracks { get; } = [];
    public List<(string QueueId, string Name)> SavedQueuesAsPlaylist { get; } = [];
    public List<MediaItemBase> AddedToLibrary { get; } = [];
    public List<MediaItemBase> RemovedFromLibrary { get; } = [];

    public Task<Playlist?> CreatePlaylistAsync(string name, CancellationToken cancellationToken = default)
    {
        CreatedPlaylists.Add(name);
        return Task.FromResult<Playlist?>(new Playlist { ItemId = $"pl-new-{CreatedPlaylists.Count}", Name = name, Provider = "library", IsEditable = true, MediaType = MediaType.Playlist });
    }

    public Task<Playlist?> UpdatePlaylistAsync(Playlist playlist, string newName, string? description = null, CancellationToken cancellationToken = default)
    {
        playlist.Name = newName;
        return Task.FromResult<Playlist?>(playlist);
    }

    public Task DeletePlaylistAsync(string itemId, CancellationToken cancellationToken = default)
    {
        DeletedPlaylists.Add(itemId);
        return Task.CompletedTask;
    }

    public Task AddTracksToPlaylistAsync(string playlistId, IReadOnlyList<string> uris, CancellationToken cancellationToken = default)
    {
        AddedPlaylistTracks.Add((playlistId, uris));
        return Task.CompletedTask;
    }

    public Task RemoveTracksFromPlaylistAsync(string playlistId, IReadOnlyList<int> positions, CancellationToken cancellationToken = default)
    {
        RemovedPlaylistTracks.Add((playlistId, positions));
        return Task.CompletedTask;
    }

    public Task MovePlaylistTrackAsync(string playlistId, int fromPosition, int toPosition, string? uri = null, CancellationToken cancellationToken = default)
    {
        MovedPlaylistTracks.Add((playlistId, fromPosition, toPosition));
        return Task.CompletedTask;
    }

    public Task SaveQueueAsPlaylistAsync(string queueId, string name, CancellationToken cancellationToken = default)
    {
        SavedQueuesAsPlaylist.Add((queueId, name));
        return Task.CompletedTask;
    }

    public Task AddToLibraryAsync(MediaItemBase item, CancellationToken cancellationToken = default)
    {
        AddedToLibrary.Add(item);
        return Task.CompletedTask;
    }

    public Task RemoveFromLibraryAsync(MediaItemBase item, CancellationToken cancellationToken = default)
    {
        RemovedFromLibrary.Add(item);
        return Task.CompletedTask;
    }

    public void RaisePlayerUpdated(Player player) => PlayerUpdated?.Invoke(player);
    public void RaisePlayerRemoved(string playerId) => PlayerRemoved?.Invoke(playerId);
    public void RaiseQueueUpdated(PlayerQueue queue) => QueueUpdated?.Invoke(queue);
    public void RaiseQueueItemsUpdated(string queueId) => QueueItemsUpdated?.Invoke(queueId);
    public void RaiseReconnected() => Reconnected?.Invoke();
    public void RaiseDisconnected(string? reason = null) => Disconnected?.Invoke(reason);
    public void Suppress() { PlayerUpdated?.ToString(); PlayerRemoved?.ToString(); QueueUpdated?.ToString(); QueueItemsUpdated?.ToString(); QueueTimeUpdated?.ToString(); Reconnected?.ToString(); Disconnected?.ToString(); }
}
