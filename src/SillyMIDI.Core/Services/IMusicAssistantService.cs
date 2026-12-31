using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;

namespace SillyMIDI.Services;

public interface IMusicAssistantService
{
    bool IsConnected { get; }
    string? CurrentServerUrl { get; }
    string? CurrentUserName { get; }

    event Action<Player>? PlayerUpdated;
    event Action<string>? PlayerRemoved;
    event Action<PlayerQueue>? QueueUpdated;
    event Action<string>? QueueItemsUpdated;
    event Action<QueueTimeUpdatedEvent>? QueueTimeUpdated;
    event Action? Reconnected;
    event Action<string?>? Disconnected;

    Task<AuthResult> LoginWithCredentialsAsync(string serverUrl, string username, string password, CancellationToken cancellationToken = default);
    Task<AuthResult> ConnectWithTokenAsync(string serverUrl, string token, CancellationToken cancellationToken = default);
    Task DisconnectAsync();

    // Players & Queues
    Task<IReadOnlyList<Player>> GetPlayersAsync();
    Task<PlayerQueue?> GetActiveQueueAsync(string playerId);
    Task<IReadOnlyList<QueuedItem>> GetQueueItemsAsync(string queueId, int limit = 200, int offset = 0);
    Task PlayQueueItemAsync(string queueId, string indexOrItemId);
    Task RemoveQueueItemAsync(string queueId, string itemIdOrIndex);
    Task ClearQueueAsync(string queueId);
    Task MoveQueueItemAsync(string queueId, string queueItemId, int posShift);
    Task PlayMediaAsync(string queueId, MediaItemBase item, PlayMode mode = PlayMode.Play, bool radioMode = false);
    Task PlayPauseAsync(string playerId);
    Task StopAsync(string playerId);
    Task NextAsync(string playerId);
    Task PreviousAsync(string playerId);
    Task SeekAsync(string queueId, int positionSeconds);
    Task SetVolumeAsync(string playerId, int volumeLevel);
    Task SetMuteAsync(string playerId, bool muted);
    Task SetGroupVolumeAsync(string playerId, int volumeLevel);
    Task SetGroupMuteAsync(string playerId, bool muted);
    Task AddPlayerToGroupAsync(string targetPlayerId, string memberPlayerId);
    Task RemovePlayerFromGroupAsync(string targetPlayerId, string memberPlayerId);
    Task TransferQueueAsync(string sourceQueueId, string targetQueueId, bool? autoPlay = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
    Task SetShuffleAsync(string queueId, bool shuffleEnabled);
    Task SetRepeatAsync(string queueId, RepeatMode repeatMode);
    Task SetCrossfadeAsync(string queueId, bool enabled);
    Task SetAutoplayAsync(string queueId, bool enabled);
    Task SetPlaybackSpeedAsync(string queueId, double speed);
    Task SetPowerAsync(string playerId, bool powered);
    Task<double?> SetSleepTimerAsync(string playerId, int? seconds = null, SleepTimerMode? mode = null, CancellationToken cancellationToken = default) => Task.FromResult<double?>(null);
    Task<double?> GetSleepTimerAsync(string playerId, CancellationToken cancellationToken = default) => Task.FromResult<double?>(null);
    Task ClearSleepTimerAsync(string playerId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    // Core Music Library
    Task<IReadOnlyList<Recommendation>> GetRecommendationsAsync();
    Task<IReadOnlyList<Item>> GetRecommendationItemsAsync(string provider, string itemId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Item>> GetRecentlyPlayedAsync(int limit = 20);
    Task<IReadOnlyList<TopItemResult>> GetTopItemsAsync(MediaType mediaType, string period = "month", int limit = 12, CancellationToken cancellationToken = default);
    Task<Search> SearchAsync(string query, int limit = 25, bool libraryOnly = false);
    Task<IReadOnlyList<Artist>> GetArtistsAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name, IReadOnlyList<int>? genreIds = null, IReadOnlyList<string>? providers = null, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Album>> GetArtistAlbumsAsync(string artistId, string provider);
    Task<IReadOnlyList<Item>> GetArtistTracksAsync(string artistId, string provider);
    Task<IReadOnlyList<Artist>> GetSimilarArtistsAsync(string artistId, string provider);
    Task<IReadOnlyList<Album>> GetAlbumsAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name, IReadOnlyList<int>? genreIds = null, IReadOnlyList<AlbumType>? albumTypes = null, IReadOnlyList<string>? providers = null, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Item>> GetAlbumTracksAsync(string albumId, string provider);
    Task<IReadOnlyList<Item>> GetTracksAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name, IReadOnlyList<int>? genreIds = null, IReadOnlyList<string>? providers = null, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Playlist>> GetPlaylistsAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name, IReadOnlyList<int>? genreIds = null, IReadOnlyList<string>? providers = null);
    Task<IReadOnlyList<Item>> GetPlaylistTracksAsync(string playlistId, string provider);
    Task<IReadOnlyList<Audiobook>> GetAudiobooksAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name, IReadOnlyList<int>? genreIds = null, IReadOnlyList<string>? providers = null) => Task.FromResult<IReadOnlyList<Audiobook>>([]);
    Task<Audiobook?> GetAudiobookAsync(string itemId, string providerInstanceIdOrDomain, CancellationToken cancellationToken = default) => Task.FromResult<Audiobook?>(null);
    Task<IReadOnlyList<Podcast>> GetPodcastsAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name, IReadOnlyList<int>? genreIds = null, IReadOnlyList<string>? providers = null) => Task.FromResult<IReadOnlyList<Podcast>>([]);
    Task<Podcast?> GetPodcastAsync(string itemId, string providerInstanceIdOrDomain, CancellationToken cancellationToken = default) => Task.FromResult<Podcast?>(null);
    Task<IReadOnlyList<PodcastEpisode>> GetPodcastEpisodesAsync(string itemId, string providerInstanceIdOrDomain, bool? fullyPlayed = null, int limit = 100, int offset = 0, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<PodcastEpisode>>([]);
    Task MarkPlayedAsync(MediaItemBase item, bool fullyPlayed = true, int? secondsPlayed = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
    Task MarkUnplayedAsync(MediaItemBase item, CancellationToken cancellationToken = default) => Task.CompletedTask;
    Task<IReadOnlyList<Radio>> GetRadiosAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name, IReadOnlyList<int>? genreIds = null, IReadOnlyList<string>? providers = null) => Task.FromResult<IReadOnlyList<Radio>>([]);
    Task<IReadOnlyList<Genre>> GetGenresPageAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name, IReadOnlyList<string>? providers = null) => Task.FromResult<IReadOnlyList<Genre>>([]);
    Task<IReadOnlyList<Artist>> GetGenreArtistsAsync(string genreId, int limit = 50, int offset = 0, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Artist>>([]);
    Task<IReadOnlyList<Album>> GetGenreAlbumsAsync(string genreId, int limit = 50, int offset = 0, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Album>>([]);
    Task<IReadOnlyList<MediaItemBase>> GetGenreTracksAsync(string genreId, int limit = 50, int offset = 0, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<MediaItemBase>>([]);
    Task<IReadOnlyList<Genre>> GetGenresAsync(MediaType? mediaType = null, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LibrarySource>> GetLibrarySourcesAsync(CancellationToken cancellationToken = default);
    Task<int?> GetLibraryItemCountAsync(MediaType mediaType, bool favoriteOnly = false, IReadOnlyList<AlbumType>? albumTypes = null, CancellationToken cancellationToken = default) => Task.FromResult<int?>(null);
    Task<Track?> GetTrackAsync(string itemId, string providerInstanceIdOrDomain);
    Task<TrackLyricsResult?> GetTrackLyricsAsync(Track track, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<double>?> GetWaveformAsync(string itemId, string providerInstanceIdOrDomain, CancellationToken cancellationToken = default);
    Task<bool> PairSendspinPlayerAsync(string pairingToken, CancellationToken cancellationToken = default);
    Task ToggleFavoriteAsync(MediaItemBase item);

    // Playlists & Library Management
    Task<Playlist?> CreatePlaylistAsync(string name, CancellationToken cancellationToken = default);
    Task<Playlist?> UpdatePlaylistAsync(Playlist playlist, string newName, string? description = null, CancellationToken cancellationToken = default);
    Task DeletePlaylistAsync(string itemId, CancellationToken cancellationToken = default);
    Task AddTracksToPlaylistAsync(string playlistId, IReadOnlyList<string> uris, CancellationToken cancellationToken = default);
    Task RemoveTracksFromPlaylistAsync(string playlistId, IReadOnlyList<int> positions, CancellationToken cancellationToken = default);
    Task MovePlaylistTrackAsync(string playlistId, int fromPosition, int toPosition, string? uri = null, CancellationToken cancellationToken = default);
    Task SaveQueueAsPlaylistAsync(string queueId, string name, CancellationToken cancellationToken = default);
    Task AddToLibraryAsync(MediaItemBase item, CancellationToken cancellationToken = default);
    Task RemoveFromLibraryAsync(MediaItemBase item, CancellationToken cancellationToken = default);
}
