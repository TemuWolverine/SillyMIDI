using System.ComponentModel;
using System.Text.Json;
using SillyMIDI.Configuration;
using SillyMIDI.Logging;
using SillyMIDI.MusicAssistant;
using SillyMIDI.MusicAssistant.Events;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Playback;
using SillyMIDI.Services;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class Phase1ResilienceTests
{
    private sealed class FailingDisconnectService : IMusicAssistantService
    {
        private readonly FakeMusicAssistantService _inner = new();

        public bool IsConnected => _inner.IsConnected;
        public string? CurrentServerUrl => _inner.CurrentServerUrl;
        public string? CurrentUserName => _inner.CurrentUserName;

        public event Action<Player>? PlayerUpdated { add => _inner.PlayerUpdated += value; remove => _inner.PlayerUpdated -= value; }
        public event Action<string>? PlayerRemoved { add => _inner.PlayerRemoved += value; remove => _inner.PlayerRemoved -= value; }
        public event Action<PlayerQueue>? QueueUpdated { add => _inner.QueueUpdated += value; remove => _inner.QueueUpdated -= value; }
        public event Action<string>? QueueItemsUpdated { add => _inner.QueueItemsUpdated += value; remove => _inner.QueueItemsUpdated -= value; }
        public event Action<QueueTimeUpdatedEvent>? QueueTimeUpdated { add => _inner.QueueTimeUpdated += value; remove => _inner.QueueTimeUpdated -= value; }
        public event Action? Reconnected { add => _inner.Reconnected += value; remove => _inner.Reconnected -= value; }
        public event Action<string?>? Disconnected { add => _inner.Disconnected += value; remove => _inner.Disconnected -= value; }

        public Task<AuthResult> LoginWithCredentialsAsync(string serverUrl, string username, string password, CancellationToken cancellationToken = default)
            => _inner.LoginWithCredentialsAsync(serverUrl, username, password, cancellationToken);
        public Task<AuthResult> ConnectWithTokenAsync(string serverUrl, string token, CancellationToken cancellationToken = default)
            => _inner.ConnectWithTokenAsync(serverUrl, token, cancellationToken);
        public Task DisconnectAsync() => throw new IOException("Simulated disconnect failure");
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
        public Task<IReadOnlyList<Recommendation>> GetRecommendationsAsync() => _inner.GetRecommendationsAsync();
        public Task<IReadOnlyList<Item>> GetRecommendationItemsAsync(string provider, string itemId, CancellationToken cancellationToken = default) => _inner.GetRecommendationItemsAsync(provider, itemId, cancellationToken);
        public Task<IReadOnlyList<Item>> GetRecentlyPlayedAsync(int limit = 20) => _inner.GetRecentlyPlayedAsync(limit);
        public Task<IReadOnlyList<TopItemResult>> GetTopItemsAsync(MediaType mediaType, string period = "month", int limit = 12, CancellationToken cancellationToken = default) => _inner.GetTopItemsAsync(mediaType, period, limit, cancellationToken);
        public Task<Search> SearchAsync(string query, int limit = 25, bool libraryOnly = false) => _inner.SearchAsync(query, limit, libraryOnly);
        public Task<IReadOnlyList<Artist>> GetArtistsAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name, IReadOnlyList<int>? genreIds = null, IReadOnlyList<string>? providers = null, CancellationToken cancellationToken = default)
            => _inner.GetArtistsAsync(limit, offset, favoriteOnly, order, genreIds, providers, cancellationToken);
        public Task<IReadOnlyList<Album>> GetArtistAlbumsAsync(string artistId, string provider) => _inner.GetArtistAlbumsAsync(artistId, provider);
        public Task<IReadOnlyList<Item>> GetArtistTracksAsync(string artistId, string provider) => _inner.GetArtistTracksAsync(artistId, provider);
        public Task<IReadOnlyList<Artist>> GetSimilarArtistsAsync(string artistId, string provider) => _inner.GetSimilarArtistsAsync(artistId, provider);
        public Task<IReadOnlyList<Album>> GetAlbumsAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name, IReadOnlyList<int>? genreIds = null, IReadOnlyList<AlbumType>? albumTypes = null, IReadOnlyList<string>? providers = null, CancellationToken cancellationToken = default)
            => _inner.GetAlbumsAsync(limit, offset, favoriteOnly, order, genreIds, albumTypes, providers, cancellationToken);
        public Task<IReadOnlyList<Item>> GetAlbumTracksAsync(string albumId, string provider) => _inner.GetAlbumTracksAsync(albumId, provider);
        public Task<IReadOnlyList<Item>> GetTracksAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name, IReadOnlyList<int>? genreIds = null, IReadOnlyList<string>? providers = null, CancellationToken cancellationToken = default)
            => _inner.GetTracksAsync(limit, offset, favoriteOnly, order, genreIds, providers, cancellationToken);
        public Task<IReadOnlyList<Playlist>> GetPlaylistsAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name, IReadOnlyList<int>? genreIds = null, IReadOnlyList<string>? providers = null)
            => _inner.GetPlaylistsAsync(limit, offset, favoriteOnly, order, genreIds, providers);
        public Task<IReadOnlyList<Item>> GetPlaylistTracksAsync(string playlistId, string provider) => _inner.GetPlaylistTracksAsync(playlistId, provider);
        public Task<IReadOnlyList<Genre>> GetGenresAsync(MediaType? mediaType = null, CancellationToken cancellationToken = default) => _inner.GetGenresAsync(mediaType, cancellationToken);
        public Task<IReadOnlyList<LibrarySource>> GetLibrarySourcesAsync(CancellationToken cancellationToken = default) => _inner.GetLibrarySourcesAsync(cancellationToken);
        public Task<Track?> GetTrackAsync(string itemId, string providerInstanceIdOrDomain) => _inner.GetTrackAsync(itemId, providerInstanceIdOrDomain);
        public Task<TrackLyricsResult?> GetTrackLyricsAsync(Track track, CancellationToken cancellationToken = default) => _inner.GetTrackLyricsAsync(track, cancellationToken);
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

    private sealed class PartialFailingHomeService : IMusicAssistantService
    {
        private readonly FakeMusicAssistantService _inner = new();
        public bool FailRecommendations { get; set; }
        public IReadOnlyList<Recommendation> Recommendations { get; set; } = [];
        public IReadOnlyList<Item> RecentlyPlayed { get; set; } = [];

        public bool IsConnected => true;
        public string? CurrentServerUrl => "http://10.0.1.20:8095";
        public string? CurrentUserName => "tester";

        public event Action<Player>? PlayerUpdated { add { } remove { } }
        public event Action<string>? PlayerRemoved { add { } remove { } }
        public event Action<PlayerQueue>? QueueUpdated { add { } remove { } }
        public event Action<string>? QueueItemsUpdated { add { } remove { } }
        public event Action<QueueTimeUpdatedEvent>? QueueTimeUpdated { add { } remove { } }
        public event Action? Reconnected { add { } remove { } }
        public event Action<string?>? Disconnected { add { } remove { } }

        public Task<IReadOnlyList<Recommendation>> GetRecommendationsAsync()
            => FailRecommendations ? Task.FromException<IReadOnlyList<Recommendation>>(new IOException("boom")) : Task.FromResult(Recommendations);
        public Task<IReadOnlyList<Item>> GetRecommendationItemsAsync(string provider, string itemId, CancellationToken cancellationToken = default)
            => _inner.GetRecommendationItemsAsync(provider, itemId, cancellationToken);
        public Task<IReadOnlyList<Item>> GetRecentlyPlayedAsync(int limit = 20)
            => Task.FromResult<IReadOnlyList<Item>>(RecentlyPlayed.Take(limit).ToList());
        public Task<IReadOnlyList<TopItemResult>> GetTopItemsAsync(MediaType mediaType, string period = "month", int limit = 12, CancellationToken cancellationToken = default)
            => _inner.GetTopItemsAsync(mediaType, period, limit, cancellationToken);

        public Task<AuthResult> LoginWithCredentialsAsync(string serverUrl, string username, string password, CancellationToken cancellationToken = default) => _inner.LoginWithCredentialsAsync(serverUrl, username, password, cancellationToken);
        public Task<AuthResult> ConnectWithTokenAsync(string serverUrl, string token, CancellationToken cancellationToken = default) => _inner.ConnectWithTokenAsync(serverUrl, token, cancellationToken);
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
        public Task<IReadOnlyList<LibrarySource>> GetLibrarySourcesAsync(CancellationToken cancellationToken = default) => _inner.GetLibrarySourcesAsync(cancellationToken);
        public Task<Track?> GetTrackAsync(string itemId, string providerInstanceIdOrDomain) => _inner.GetTrackAsync(itemId, providerInstanceIdOrDomain);
        public Task<TrackLyricsResult?> GetTrackLyricsAsync(Track track, CancellationToken cancellationToken = default) => _inner.GetTrackLyricsAsync(track, cancellationToken);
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

    [Fact]
    public void MusicAssistantClient_OptionsConstructor_InitializesUrlCaches()
    {
        using var client = new MusicAssistantClient(new MusicAssistantClientOptions
        {
            BaseUri = new Uri("https://music.example.com/ma/")
        });

        Assert.NotNull(client.WithWs());
        Assert.NotNull(client.WithRpc());
        var url = client.GetImageUrl(new Image { Path = "/cover.jpg", Provider = "local" }, 256);
        Assert.Equal("https://music.example.com/ma/imageproxy?path=%2Fcover.jpg&provider=local&size=256", url);
    }

    [Fact]
    public void CurrentMedia_ElapsedTime_RaisesProgressPropertyChanged_AndOmitsProgressInJson()
    {
        var media = new CurrentMedia
        {
            Title = "Song",
            Duration = 100
        };

        var raised = new List<string?>();
        ((INotifyPropertyChanged)media).PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        media.ElapsedTime = 25;

        Assert.Contains(nameof(CurrentMedia.ElapsedTime), raised);
        Assert.Contains(nameof(CurrentMedia.Progress), raised);
        Assert.Equal(25, media.Progress);

        var json = JsonSerializer.Serialize(media, MusicAssistantJsonContext.Default.CurrentMedia);
        Assert.DoesNotContain("\"progress\"", json);
    }

    [Fact]
    public void MediaItem_Serialization_OmitsProgress()
    {
        var item = new MediaItem { Name = "Track", Duration = 200, ElapsedTime = 50 };
        var json = JsonSerializer.Serialize(item, MusicAssistantJsonContext.Default.MediaItem);
        Assert.DoesNotContain("\"progress\"", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PlayerConfigEventResponse_DeserializesTypedPlayerConfig()
    {
        const string json = """
            {"event":"player_config_updated","object_id":"p1","data":{"provider":"sonos","player_id":"p1","enabled":true,"default_name":"Office"}}
            """;

        var parsed = JsonSerializer.Deserialize(json, MusicAssistantJsonContext.Default.PlayerConfigEventResponse);
        Assert.NotNull(parsed);
        Assert.Equal(EventType.PlayerConfigUpdated, parsed!.EventName);
        Assert.NotNull(parsed.Data);
        Assert.Equal("Office", parsed.Data!.DefaultName);
    }

    [Theory]
    [InlineData("https://music.example.com", "https://music.example.com")]
    [InlineData("https://music.example.com/ma/", "https://music.example.com/ma")]
    [InlineData("10.0.1.20:8095", "http://10.0.1.20:8095")]
    [InlineData("wss://music.example.com/ma/ws", "https://music.example.com/ma/ws")]
    public void ImageUrlHelper_NormalizeBaseUrl_PreservesSchemeAndPath(string input, string expected)
    {
        Assert.Equal(expected, ImageUrlHelper.NormalizeBaseUrl(input));
    }

    [Fact]
    public void ImageUrlHelper_ResolveImage_PreservesHttpsAndProxyPrefix()
    {
        var image = new Image { Path = "/art.jpg", Provider = "local", ProxyId = "abc" };
        var url = ImageUrlHelper.ResolveImage(image, "https://music.example.com/ma", 256);
        Assert.Equal("https://music.example.com/ma/imageproxy/abc?size=256", url);
    }

    [Fact]
    public void AudioFormatBuilder_CapsFlacBitDepthAt24_For32BitBackends()
    {
        var formats = AudioFormatBuilder.BuildFormats(new AudioDeviceCapabilities
        {
            NativeSampleRate = 48000,
            NativeBitDepth = 32,
            Channels = 2
        }, preferredCodec: "flac");

        var primaryFlac = formats.First(f => f.Codec == "flac");
        var primaryPcm = formats.First(f => f.Codec == "pcm");

        Assert.Equal(24, primaryFlac.BitDepth);
        Assert.Equal(32, primaryPcm.BitDepth);
    }

    [Fact]
    public async Task AppConfigService_ConcurrentUpdates_PersistLatestState()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-cfg-{Guid.NewGuid()}");
        var path = Path.Combine(tempDir, "config.json");
        try
        {
            using var service = new AppConfigService(new AppConfigStore(path));
            var tasks = Enumerable.Range(1, 25)
                .Select(i => service.UpdateAsync(c => c.LastSelectedPlayerId = $"player-{i}"))
                .ToArray();
            await Task.WhenAll(tasks);

            var reloaded = new AppConfigStore(path).LoadSync();
            Assert.Equal(service.Current.LastSelectedPlayerId, reloaded.LastSelectedPlayerId);
            Assert.False(string.IsNullOrEmpty(reloaded.LastSelectedPlayerId));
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
    public async Task HomeViewModel_DeduplicatesRecentlyPlayed_AndHandlesPartialFailure()
    {
        var service = new PartialFailingHomeService
        {
            RecentlyPlayed = [new Item { ItemId = "t1", Name = "Track 1", MediaType = MediaType.Track }],
            Recommendations =
            [
                new Recommendation { Name = "Recently played", Items = [new Item { ItemId = "t2", Name = "Duplicate" }] },
                new Recommendation { Name = "Discover", Items = [new Item { ItemId = "a1", Name = "Album 1", MediaType = MediaType.Album }] }
            ]
        };

        var vm = new HomeViewModel(service, new FakeNavigationService());
        await vm.ReloadCommand.ExecuteAsync(null);
        Assert.Equal(["Recently played", "Discover"], vm.Recommendations.Select(s => s.Title).ToArray());

        service.FailRecommendations = true;
        await vm.ReloadCommand.ExecuteAsync(null);
        Assert.Single(vm.Recommendations);
        Assert.Equal("Recently played", vm.Recommendations[0].Title);
        Assert.Null(vm.ErrorMessage);
    }

    [Fact]
    public async Task MainWindowViewModel_SignOut_ResetsPlaybackBarEvenWhenDisconnectThrows()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-signout-{Guid.NewGuid()}");
        var configPath = Path.Combine(tempDir, "config.json");
        try
        {
            await new AppConfigStore(configPath).SaveAsync(new AppConfig
            {
                ServerUrl = "10.0.1.20:8095",
                AuthToken = "tok-123",
                AutoCheckForUpdates = false,
                DynamicColorEnabled = false
            });

            using var configService = new AppConfigService(new AppConfigStore(configPath));
            var failingService = new FailingDisconnectService();
            using var artwork = new ArtworkBytesService();
            var theme = new ThemeService();
            var dynamicColor = new DynamicColorService();
            var nav = new FakeNavigationService();
            var login = new LoginViewModel(failingService);
            using var pb = new PlaybackBarViewModel(failingService, artwork, dynamicColor, configService);
            var logSettings = new FileLoggerSettings(Path.Combine(tempDir, "sillymidi.log"));
            using var settings = new SettingsViewModel(new FakeUpdateService(), configService, theme, logSettings, new FakeLogFileLauncher());
            var factory = new LibraryPageFactory(
                () => new HomeViewModel(failingService, nav),
                () => new SearchViewModel(failingService, nav),
                () => new ArtistsViewModel(failingService, nav),
                () => new AlbumsViewModel(failingService, nav),
                () => new TracksViewModel(failingService, nav),
                () => new PlaylistsViewModel(failingService, nav),
                () => new AudiobooksViewModel(failingService, nav),
                () => new PodcastsViewModel(failingService, nav),
                () => new RadioViewModel(failingService, nav),
                () => new GenresViewModel(failingService, nav));

            using var vm = new MainWindowViewModel(
                configService, failingService, theme, dynamicColor, new FakeUpdateService(), nav, login, pb, settings, factory);

            await vm.InitializeAsync();
            Assert.True(vm.IsAuthenticated);
            Assert.True(pb.HasSelectedPlayer);

            await vm.SignOutCommand.ExecuteAsync(null);
            Assert.False(vm.IsAuthenticated);
            Assert.False(pb.HasSelectedPlayer);
            Assert.Empty(pb.Players);
            Assert.Equal("Nothing playing", pb.TrackTitle);
            Assert.Equal(MainWindowViewModel.DefaultWindowTitle, vm.WindowTitle);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
