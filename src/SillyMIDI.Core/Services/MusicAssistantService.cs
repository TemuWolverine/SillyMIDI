using System.Collections.Concurrent;
using System.Text.Json;
using Avalonia;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SillyMIDI.MusicAssistant;
using SillyMIDI.MusicAssistant.Events;
using SillyMIDI.MusicAssistant.Helpers;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.MusicAssistant.WsExtensions;

namespace SillyMIDI.Services;

public sealed class MusicAssistantService : IMusicAssistantService, IDisposable, IAsyncDisposable
{
    private static readonly TimeSpan DisconnectDisposeTimeout = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan ShutdownDisposeTimeout = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan MetadataCacheTtl = TimeSpan.FromMinutes(5);

    private readonly ILogger<MusicAssistantService> _logger;
    private readonly ILoggerFactory _loggerFactory;
    private readonly SemaphoreSlim _connectionGate = new(1, 1);
    private readonly Lock _metadataCacheLock = new();
    private readonly ConcurrentDictionary<int, (DateTimeOffset ExpiresUtc, IReadOnlyList<Genre> Items)> _genresCache = new();
    private (DateTimeOffset ExpiresUtc, IReadOnlyList<LibrarySource> Items)? _librarySourcesCache;
    private MusicAssistantClient? _client;
    private MusicAssistantClientWs? _subscribedWs;
    private IDisposable? _eventSubscription;
    private string? _currentServerUrl;
    private string? _currentUserName;
    private volatile bool _isConnected;

    public MusicAssistantService(
        ILogger<MusicAssistantService>? logger = null,
        ILoggerFactory? loggerFactory = null)
    {
        _logger = logger ?? NullLogger<MusicAssistantService>.Instance;
        _loggerFactory = loggerFactory ?? NullLoggerFactory.Instance;
    }

    public bool IsConnected
    {
        get
        {
            if (!_isConnected || _client is not { } client)
            {
                return false;
            }

            try
            {
                var ws = client.WithWs();
                return ws.IsConnected && ws.IsAuthenticated;
            }
            catch
            {
                return false;
            }
        }
    }

    public string? CurrentServerUrl => _currentServerUrl;
    public string? CurrentUserName => _currentUserName;

    public event Action<Player>? PlayerUpdated;
    public event Action<string>? PlayerRemoved;
    public event Action<PlayerQueue>? QueueUpdated;
    public event Action<string>? QueueItemsUpdated;
    public event Action<QueueTimeUpdatedEvent>? QueueTimeUpdated;
    public event Action? Reconnected;
    public event Action<string?>? Disconnected;

    private static Task<T> RunOffUiAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken = default)
        => Task.Run(work, cancellationToken);

    private static Task RunOffUiAsync(Func<Task> work, CancellationToken cancellationToken = default)
        => Task.Run(work, cancellationToken);

    public Task<AuthResult> LoginWithCredentialsAsync(
        string serverUrl,
        string username,
        string password,
        CancellationToken cancellationToken = default)
    {
        return RunOffUiAsync(async () =>
        {
            var normalized = ImageUrlHelper.NormalizeBaseUrl(serverUrl);
            if (string.IsNullOrWhiteSpace(normalized))
            {
                return new AuthResult(false, ErrorMessage: "Please enter a Music Assistant server address (e.g. 10.0.1.20:8095).");
            }

            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                return new AuthResult(false, ErrorMessage: "Please enter both username and password.");
            }

            await _connectionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            MusicAssistantClient? client = null;
            var assigned = false;
            try
            {
                await DisconnectCoreAsync().ConfigureAwait(false);

                client = new MusicAssistantClient(normalized, new MusicAssistantClientOptions
                {
                    LoggerFactory = _loggerFactory
                });
                var authResult = await client.WithRpc().LoginRestAsync(username.Trim(), password, cancellationToken: cancellationToken).ConfigureAwait(false);
                if (authResult is null || !authResult.Success || string.IsNullOrWhiteSpace(authResult.Token))
                {
                    _logger.LogWarning("REST login rejected for server {ServerUrl}.", normalized);
                    return new AuthResult(false, ErrorMessage: "Invalid username or password.");
                }

                var token = authResult.Token;
                _ = client.WithWs();
                client.SetToken(token);

                var connected = await client.WithWs().ConnectAsync(cancellationToken).ConfigureAwait(false);
                if (!connected)
                {
                    _logger.LogWarning("WebSocket connection failed after login to {ServerUrl}.", normalized);
                    return new AuthResult(false, ErrorMessage: "Signed in, but could not establish WebSocket connection.");
                }

                _client = client;
                assigned = true;
                _currentServerUrl = normalized;
                _currentUserName = authResult.User?.DisplayName ?? authResult.User?.Username ?? username.Trim();
                _isConnected = true;
                SubscribeEvents(client);
                _logger.LogInformation("Signed in to Music Assistant server {ServerUrl} as {UserName}.", normalized, _currentUserName);

                return new AuthResult(true, Token: token);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Login failed for server {ServerUrl}.", normalized);
                return new AuthResult(false, ErrorMessage: $"Connection failed: {ex.Message}");
            }
            finally
            {
                if (!assigned && client is not null)
                {
                    await DisposeClientBestEffortAsync(client, DisconnectDisposeTimeout).ConfigureAwait(false);
                }
                _connectionGate.Release();
            }
        }, cancellationToken);
    }

    public Task<AuthResult> ConnectWithTokenAsync(
        string serverUrl,
        string token,
        CancellationToken cancellationToken = default)
    {
        return RunOffUiAsync(async () =>
        {
            var normalized = ImageUrlHelper.NormalizeBaseUrl(serverUrl);
            if (string.IsNullOrWhiteSpace(normalized) || string.IsNullOrWhiteSpace(token))
            {
                return new AuthResult(false, ErrorMessage: "Missing saved server address or token.");
            }

            await _connectionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            MusicAssistantClient? client = null;
            var assigned = false;
            try
            {
                await DisconnectCoreAsync().ConfigureAwait(false);

                client = new MusicAssistantClient(normalized, new MusicAssistantClientOptions
                {
                    LoggerFactory = _loggerFactory
                });
                _ = client.WithWs();
                client.SetToken(token);

                var connected = await client.WithWs().ConnectAsync(cancellationToken).ConfigureAwait(false);
                if (!connected)
                {
                    _logger.LogWarning("Token reconnect WebSocket failed for {ServerUrl}.", normalized);
                    return new AuthResult(false, ErrorMessage: "Saved token is invalid or server is unreachable.");
                }

                var me = await client.WithWs().AuthMeAsync(cancellationToken).ConfigureAwait(false);
                if (me?.Result is null)
                {
                    _logger.LogWarning("Saved session expired for {ServerUrl}.", normalized);
                    return new AuthResult(false, ErrorMessage: "Saved session expired. Please sign in again.");
                }

                _client = client;
                assigned = true;
                _currentServerUrl = normalized;
                _currentUserName = me.Result.DisplayName ?? me.Result.Username;
                _isConnected = true;
                SubscribeEvents(client);
                _logger.LogInformation("Reconnected to Music Assistant server {ServerUrl} as {UserName}.", normalized, _currentUserName);

                return new AuthResult(true, Token: token);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Token reconnect failed for server {ServerUrl}.", normalized);
                return new AuthResult(false, ErrorMessage: $"Could not reconnect with saved token: {ex.Message}");
            }
            finally
            {
                if (!assigned && client is not null)
                {
                    await DisposeClientBestEffortAsync(client, DisconnectDisposeTimeout).ConfigureAwait(false);
                }
                _connectionGate.Release();
            }
        }, cancellationToken);
    }

    public Task DisconnectAsync() => RunOffUiAsync(async () =>
    {
        await _connectionGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await DisconnectCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _connectionGate.Release();
        }
    });

    private async Task DisconnectCoreAsync()
    {
        _isConnected = false;
        ClearMetadataCaches();
        UnsubscribeEvents();

        var client = Interlocked.Exchange(ref _client, null);
        _currentUserName = null;

        if (client is not null)
        {
            await DisposeClientBestEffortAsync(client, DisconnectDisposeTimeout).ConfigureAwait(false);
            _logger.LogInformation("Disconnected from Music Assistant.");
        }
    }

    private async Task DisposeClientBestEffortAsync(MusicAssistantClient client, TimeSpan timeout)
    {
        try
        {
            await Task.Run(async () => await client.DisposeAsync().ConfigureAwait(false))
                .WaitAsync(timeout)
                .ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            _logger.LogDebug("Timed out waiting {TimeoutMs}ms for Music Assistant client async disposal; forcing synchronous dispose.", timeout.TotalMilliseconds);
            _ = Task.Run(() =>
            {
                try
                {
                    client.Dispose();
                }
                catch
                {
                    // Best-effort teardown.
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Ignored error while disposing Music Assistant client.");
            // Best-effort teardown.
        }
    }

    private void SubscribeEvents(MusicAssistantClient client)
    {
        UnsubscribeEvents();
        var ws = client.WithWs();
        _subscribedWs = ws;
        ws.Disconnected += OnWsDisconnected;
        ws.Reconnected += OnWsReconnected;
        ws.AuthenticationFailed += OnWsAuthenticationFailed;
        _eventSubscription = ws.Events.Subscribe(DispatchWsEvent);
    }

    private void UnsubscribeEvents()
    {
        _eventSubscription?.Dispose();
        _eventSubscription = null;

        if (_subscribedWs is { } ws)
        {
            ws.Disconnected -= OnWsDisconnected;
            ws.Reconnected -= OnWsReconnected;
            ws.AuthenticationFailed -= OnWsAuthenticationFailed;
            _subscribedWs = null;
        }
    }

    private void OnWsDisconnected(Exception? ex)
    {
        _logger.LogWarning(ex, "Music Assistant WebSocket disconnected.");
        DispatchToUi(() => Disconnected?.Invoke(ex?.Message));
    }

    private void ClearMetadataCaches()
    {
        _genresCache.Clear();
        lock (_metadataCacheLock)
        {
            _librarySourcesCache = null;
        }
    }

    private void OnWsReconnected()
    {
        _logger.LogInformation("Music Assistant WebSocket reconnected.");
        ClearMetadataCaches();
        DispatchToUi(() => Reconnected?.Invoke());
    }

    private void OnWsAuthenticationFailed(Exception? ex)
    {
        _logger.LogWarning(ex, "Music Assistant WebSocket re-authentication failed.");
        DispatchToUi(() => Disconnected?.Invoke(ex?.Message ?? "Authentication failed."));
    }

    internal void DispatchWsEvent(BaseEventResponse? ev)
    {
        if (ev is null)
        {
            return;
        }

        switch (ev)
        {
            case PlayerEventResponse playerEvent when playerEvent.EventName == EventType.PlayerRemoved && !string.IsNullOrEmpty(playerEvent.ObjectId):
                DispatchToUi(() => PlayerRemoved?.Invoke(playerEvent.ObjectId));
                break;

            case PlayerEventResponse playerEvent when playerEvent.EventName is EventType.PlayerAdded or EventType.PlayerUpdated && playerEvent.Data is not null:
                DispatchToUi(() => PlayerUpdated?.Invoke(playerEvent.Data));
                break;

            case PlayerQueueEventResponse queueEvent when queueEvent.Data is not null:
                var queueData = queueEvent.Data;
                var updatedQueueId = queueEvent.EventName == EventType.QueueItemsUpdated
                    ? (queueData.QueueId ?? queueEvent.ObjectId)
                    : null;
                DispatchToUi(() =>
                {
                    QueueUpdated?.Invoke(queueData);
                    if (!string.IsNullOrEmpty(updatedQueueId))
                    {
                        QueueItemsUpdated?.Invoke(updatedQueueId);
                    }
                });
                break;

            case PlayerQueueTimeUpdatedEventResponse timeEvent when !string.IsNullOrEmpty(timeEvent.ObjectId):
                DispatchToUi(() => QueueTimeUpdated?.Invoke(new QueueTimeUpdatedEvent(timeEvent.ObjectId, timeEvent.Data)));
                break;
        }
    }

    private static void DispatchToUi(Action action)
    {
        if (Application.Current is null || Dispatcher.UIThread.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.UIThread.Post(action);
        }
    }

    private MusicAssistantClientWs RequireWs()
    {
        if (_client is null || !_isConnected)
        {
            throw new InvalidOperationException("Not connected to Music Assistant.");
        }

        return _client.WithWs();
    }

    public async Task<IReadOnlyList<Player>> GetPlayersAsync()
    {
        var response = await RequireWs().PlayersAllAsync(returnUnavailable: false, returnDisabled: false).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<PlayerQueue?> GetActiveQueueAsync(string playerId)
    {
        var response = await RequireWs().PlayerQueuesGetActiveQueueAsync(playerId).ConfigureAwait(false);
        return response.Result;
    }

    public async Task<IReadOnlyList<QueuedItem>> GetQueueItemsAsync(string queueId, int limit = 200, int offset = 0)
    {
        var response = await RequireWs().PlayerQueuesItemsAsync(queueId, limit: limit, offset: offset).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task PlayQueueItemAsync(string queueId, string indexOrItemId)
    {
        await RequireWs().PlayerQueuesPlayIndexAsync(queueId, indexOrItemId).ConfigureAwait(false);
    }

    public async Task RemoveQueueItemAsync(string queueId, string itemIdOrIndex)
    {
        await RequireWs().PlayerQueuesDeleteItemAsync(queueId, itemIdOrIndex).ConfigureAwait(false);
    }

    public async Task ClearQueueAsync(string queueId)
    {
        await RequireWs().PlayerQueuesClearAsync(queueId).ConfigureAwait(false);
    }

    public async Task MoveQueueItemAsync(string queueId, string queueItemId, int posShift)
    {
        await RequireWs().PlayerQueuesMoveItemAsync(queueId, queueItemId, posShift).ConfigureAwait(false);
    }

    public async Task PlayMediaAsync(string queueId, MediaItemBase item, PlayMode mode = PlayMode.Play, bool radioMode = false)
    {
        await RequireWs().PlayAsync(queueId, item, mode, radioMode).ConfigureAwait(false);
    }

    public async Task PlayPauseAsync(string playerId)
    {
        await RequireWs().PlayersCmdPlayPauseAsync(playerId).ConfigureAwait(false);
    }

    public async Task StopAsync(string playerId)
    {
        await RequireWs().PlayersCmdStopAsync(playerId).ConfigureAwait(false);
    }

    public async Task NextAsync(string playerId)
    {
        await RequireWs().PlayersCmdNextAsync(playerId).ConfigureAwait(false);
    }

    public async Task PreviousAsync(string playerId)
    {
        await RequireWs().PlayersCmdPreviousAsync(playerId).ConfigureAwait(false);
    }

    public async Task SeekAsync(string queueId, int positionSeconds)
    {
        await RequireWs().PlayerQueuesSeekAsync(queueId, Math.Max(0, positionSeconds)).ConfigureAwait(false);
    }

    public async Task SetVolumeAsync(string playerId, int volumeLevel)
    {
        await RequireWs().PlayersCmdVolumeSetAsync(playerId, Math.Clamp(volumeLevel, 0, 100)).ConfigureAwait(false);
    }

    public async Task SetMuteAsync(string playerId, bool muted)
    {
        await RequireWs().PlayersCmdVolumeMuteAsync(playerId, muted).ConfigureAwait(false);
    }

    public async Task SetGroupVolumeAsync(string playerId, int volumeLevel)
    {
        await RequireWs().PlayersCmdGroupVolumeAsync(playerId, Math.Clamp(volumeLevel, 0, 100)).ConfigureAwait(false);
    }

    public async Task SetGroupMuteAsync(string playerId, bool muted)
    {
        await RequireWs().PlayersCmdGroupVolumeMuteAsync(playerId, muted).ConfigureAwait(false);
    }

    public async Task AddPlayerToGroupAsync(string targetPlayerId, string memberPlayerId)
    {
        // PlayersCmdGroupAsync takes (playerId: joining member, targetPlayer: leader/group).
        await RequireWs().PlayersCmdGroupAsync(memberPlayerId, targetPlayerId).ConfigureAwait(false);
        _logger.LogInformation("Added player {MemberPlayerId} to group {TargetPlayerId}.", memberPlayerId, targetPlayerId);
    }

    public async Task RemovePlayerFromGroupAsync(string targetPlayerId, string memberPlayerId)
    {
        await RequireWs().PlayersCmdSetMembersAsync(targetPlayerId, playerIdsToRemove: [memberPlayerId]).ConfigureAwait(false);
        _logger.LogInformation("Removed player {MemberPlayerId} from group {TargetPlayerId}.", memberPlayerId, targetPlayerId);
    }

    public async Task SetShuffleAsync(string queueId, bool shuffleEnabled)
    {
        await RequireWs().PlayerQueuesShuffleAsync(queueId, shuffleEnabled).ConfigureAwait(false);
    }

    public async Task SetRepeatAsync(string queueId, RepeatMode repeatMode)
    {
        await RequireWs().PlayerQueuesRepeatAsync(queueId, repeatMode).ConfigureAwait(false);
    }

    public async Task SetCrossfadeAsync(string queueId, bool enabled)
    {
        await RequireWs().PlayerQueuesCrossfadeAsync(queueId, enabled).ConfigureAwait(false);
    }

    public async Task SetAutoplayAsync(string queueId, bool enabled)
    {
        await RequireWs().PlayerQueuesAutoplayAsync(queueId, enabled).ConfigureAwait(false);
    }

    public async Task SetPlaybackSpeedAsync(string queueId, double speed)
    {
        await RequireWs().PlayerQueuesSetPlaybackSpeedAsync(queueId, Math.Clamp(speed, 0.5, 2.0)).ConfigureAwait(false);
    }

    public async Task SetPowerAsync(string playerId, bool powered)
    {
        await RequireWs().PlayersCmdPowerAsync(playerId, powered).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Recommendation>> GetRecommendationsAsync()
    {
        var response = await RequireWs().MusicRecommendationsAsync().ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Item>> GetRecommendationItemsAsync(string provider, string itemId, CancellationToken cancellationToken = default)
    {
        var response = await RequireWs().MusicRecommendationsItemsAsync(provider, itemId, cancellationToken: cancellationToken).ConfigureAwait(false);
        return ParseRecommendationItems(response.Result);
    }

    internal static IReadOnlyList<Item> ParseRecommendationItems(IReadOnlyList<JsonElement>? elements)
    {
        if (elements is null || elements.Count == 0)
        {
            return [];
        }

        var items = new List<Item>(elements.Count);
        foreach (var element in elements)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            try
            {
                var item = element.Deserialize(MusicAssistantJsonContext.Default.Item);
                if (item is not null)
                {
                    items.Add(item);
                }
            }
            catch (JsonException)
            {
                // Skip individual malformed or unexpected recommendation item payloads.
            }
        }

        return items;
    }

    public async Task<IReadOnlyList<Item>> GetRecentlyPlayedAsync(int limit = 20)
    {
        var response = await RequireWs().MusicRecentlyPlayedItemsAsync(limit: limit).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<TopItemResult>> GetTopItemsAsync(MediaType mediaType, string period = "month", int limit = 12, CancellationToken cancellationToken = default)
    {
        var response = await RequireWs().StatisticsTopItemsAsync(mediaType, period: period, limit: limit, cancellationToken: cancellationToken).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<Search> SearchAsync(string query, int limit = 25, bool libraryOnly = false)
    {
        var response = await RequireWs().MusicSearchAsync(query, limit: limit, libraryOnly: libraryOnly).ConfigureAwait(false);
        return response.Result ?? new Search();
    }

    public async Task<IReadOnlyList<Artist>> GetArtistsAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<int>? genreIds = null,
        IReadOnlyList<string>? providers = null)
    {
        var response = await RequireWs().MusicArtistsLibraryItemsAsync(
            favorite: favoriteOnly ? true : null,
            limit: limit,
            offset: offset,
            orderBy: order == OrderBy.Unknown ? null : order.ToString(),
            provider: providers is { Count: > 0 } ? [.. providers] : null,
            genre: genreIds is { Count: > 0 } ? [.. genreIds] : null).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Album>> GetArtistAlbumsAsync(string artistId, string provider)
    {
        var response = await RequireWs().MusicArtistsArtistAlbumsAsync(artistId, provider).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Item>> GetArtistTracksAsync(string artistId, string provider)
    {
        var response = await RequireWs().MusicArtistsArtistTracksAsync(artistId, provider).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Artist>> GetSimilarArtistsAsync(string artistId, string provider)
    {
        var response = await RequireWs().MusicArtistsSimilarArtistsAsync(artistId, provider).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Album>> GetAlbumsAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<int>? genreIds = null,
        IReadOnlyList<AlbumType>? albumTypes = null,
        IReadOnlyList<string>? providers = null)
    {
        var response = await RequireWs().MusicAlbumsLibraryItemsAsync(
            favorite: favoriteOnly ? true : null,
            limit: limit,
            offset: offset,
            orderBy: order == OrderBy.Unknown ? null : order.ToString(),
            provider: providers is { Count: > 0 } ? [.. providers] : null,
            genre: genreIds is { Count: > 0 } ? [.. genreIds] : null,
            albumTypes: albumTypes is { Count: > 0 } ? [.. albumTypes] : null).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Item>> GetAlbumTracksAsync(string albumId, string provider)
    {
        var response = await RequireWs().MusicAlbumsAlbumTracksAsync(albumId, provider).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Item>> GetTracksAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<int>? genreIds = null,
        IReadOnlyList<string>? providers = null)
    {
        var response = await RequireWs().MusicTracksLibraryItemsAsync(
            favorite: favoriteOnly ? true : null,
            limit: limit,
            offset: offset,
            orderBy: order == OrderBy.Unknown ? null : order.ToString(),
            provider: providers is { Count: > 0 } ? [.. providers] : null,
            genre: genreIds is { Count: > 0 } ? [.. genreIds] : null).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Playlist>> GetPlaylistsAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<int>? genreIds = null,
        IReadOnlyList<string>? providers = null)
    {
        var response = await RequireWs().MusicPlaylistsLibraryItemsAsync(
            favorite: favoriteOnly ? true : null,
            limit: limit,
            offset: offset,
            orderBy: order == OrderBy.Unknown ? null : order.ToString(),
            provider: providers is { Count: > 0 } ? [.. providers] : null,
            genre: genreIds is { Count: > 0 } ? [.. genreIds] : null).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Item>> GetPlaylistTracksAsync(string playlistId, string provider)
    {
        var response = await RequireWs().MusicPlaylistsPlaylistTracksAsync(playlistId, provider).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Genre>> GetGenresAsync(MediaType? mediaType = null, CancellationToken cancellationToken = default)
    {
        var cacheKey = mediaType.HasValue ? (int)mediaType.Value : -1;
        var now = DateTimeOffset.UtcNow;
        if (_genresCache.TryGetValue(cacheKey, out var cached) && now < cached.ExpiresUtc)
        {
            return cached.Items;
        }

        var ws = RequireWs();
        try
        {
            var response = await ws.MusicGenresLibraryItemsAsync(
                limit: 500,
                orderBy: "name",
                hideEmpty: true,
                mediaType: mediaType,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            var items = response.Result ?? [];
            _genresCache[cacheKey] = (DateTimeOffset.UtcNow + MetadataCacheTtl, items);
            return items;
        }
        catch (MusicAssistantException ex) when (mediaType is not null)
        {
            _logger.LogDebug(ex, "Genre query with mediaType {MediaType} failed; retrying with minimal arguments.", mediaType);
        }
        catch (MusicAssistantException ex)
        {
            _logger.LogDebug(ex, "Failed to load genres from Music Assistant.");
            return [];
        }

        try
        {
            var fallback = await ws.MusicGenresLibraryItemsAsync(
                limit: 500,
                orderBy: "name",
                cancellationToken: cancellationToken).ConfigureAwait(false);
            var items = fallback.Result ?? [];
            _genresCache[cacheKey] = (DateTimeOffset.UtcNow + MetadataCacheTtl, items);
            return items;
        }
        catch (MusicAssistantException ex)
        {
            _logger.LogDebug(ex, "Fallback genre query failed.");
            return [];
        }
    }

    public async Task<IReadOnlyList<LibrarySource>> GetLibrarySourcesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        lock (_metadataCacheLock)
        {
            if (_librarySourcesCache is { } cached && now < cached.ExpiresUtc)
            {
                return cached.Items;
            }
        }

        var ws = RequireWs();
        try
        {
            var response = await ws.ProvidersAsync(ProviderType.Music, cancellationToken).ConfigureAwait(false);
            var sources = ParseMusicProvidersJsonElement(response.Result);
            lock (_metadataCacheLock)
            {
                _librarySourcesCache = (DateTimeOffset.UtcNow + MetadataCacheTtl, sources);
            }
            return sources;
        }
        catch (MusicAssistantException ex)
        {
            _logger.LogDebug(ex, "Providers query failed; falling back to config/providers.");
        }

        try
        {
            var fallback = await ws.ConfigProvidersAsync(
                ProviderType.Music,
                includeValues: false,
                includeUnavailable: false,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            var configs = fallback.Result;
            if (configs is null || configs.Count == 0)
            {
                return [];
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sources = new List<LibrarySource>(configs.Count);
            foreach (var config in configs)
            {
                if (config.Enabled == false || string.IsNullOrWhiteSpace(config.InstanceId))
                {
                    continue;
                }

                var instanceId = config.InstanceId.Trim();
                if (!seen.Add(instanceId))
                {
                    continue;
                }

                var domain = string.IsNullOrWhiteSpace(config.Domain) ? null : config.Domain.Trim();
                var displayName = FirstNonEmpty(config.Name, config.DefaultName)
                    ?? FormatProviderDomain(domain)
                    ?? instanceId;
                sources.Add(new LibrarySource(instanceId, displayName, domain));
            }

            sources.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName));
            lock (_metadataCacheLock)
            {
                _librarySourcesCache = (DateTimeOffset.UtcNow + MetadataCacheTtl, sources);
            }
            return sources;
        }
        catch (MusicAssistantException ex)
        {
            _logger.LogDebug(ex, "Fallback config/providers query failed.");
            return [];
        }
    }

    internal static IReadOnlyList<LibrarySource> ParseMusicProvidersJsonElement(JsonElement element)
    {
        if (element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return [];
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sources = new List<LibrarySource>();

        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                TryAddMusicProvider(item, seen, sources);
            }
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                TryAddMusicProvider(property.Value, seen, sources);
            }
        }

        sources.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName));
        return sources;
    }

    private static void TryAddMusicProvider(JsonElement item, HashSet<string> seen, List<LibrarySource> sources)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (item.TryGetProperty("available", out var availableProp) && availableProp.ValueKind == JsonValueKind.False)
        {
            return;
        }

        if (item.TryGetProperty("type", out var typeProp) &&
            typeProp.ValueKind == JsonValueKind.String &&
            !string.Equals(typeProp.GetString(), "music", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var instanceId = ReadStringProperty(item, "instance_id");
        if (string.IsNullOrWhiteSpace(instanceId) || !seen.Add(instanceId))
        {
            return;
        }

        var domain = ReadStringProperty(item, "domain");
        var displayName = FirstNonEmpty(
                ReadStringProperty(item, "name"),
                ReadStringProperty(item, "default_name"))
            ?? FormatProviderDomain(domain)
            ?? instanceId;

        sources.Add(new LibrarySource(instanceId, displayName, domain));
    }

    private static string? ReadStringProperty(JsonElement obj, string propertyName)
    {
        if (obj.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String)
        {
            var value = prop.GetString()?.Trim();
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        return null;
    }

    private static string? FirstNonEmpty(params string?[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                return candidate.Trim();
            }
        }

        return null;
    }

    private static string? FormatProviderDomain(string? domain)
    {
        if (string.IsNullOrWhiteSpace(domain))
        {
            return null;
        }

        var parts = domain.Trim().Split('_', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return null;
        }

        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part.Length > 0)
            {
                parts[i] = char.ToUpperInvariant(part[0]) + part[1..];
            }
        }

        return string.Join(' ', parts);
    }

    public async Task<Track?> GetTrackAsync(string itemId, string providerInstanceIdOrDomain)
    {
        try
        {
            var response = await RequireWs().MusicTracksGetAsync(
                itemId,
                providerInstanceIdOrDomain,
                allowUpdateMetadata: true).ConfigureAwait(false);
            return response.Result;
        }
        catch (MusicAssistantException ex)
        {
            _logger.LogDebug(ex, "Could not fetch full track details for {Provider}::{ItemId}.", providerInstanceIdOrDomain, itemId);
            return null;
        }
    }

    public Task<TrackLyricsResult?> GetTrackLyricsAsync(Track track, CancellationToken cancellationToken = default)
        => RunOffUiAsync<TrackLyricsResult?>(async () =>
        {
            ArgumentNullException.ThrowIfNull(track);
            try
            {
                var response = await RequireWs().MetadataGetTrackLyricsAsync(track, cancellationToken: cancellationToken).ConfigureAwait(false);
                return ParseLyricsJsonElement(response.Result);
            }
            catch (MusicAssistantException ex)
            {
                _logger.LogDebug(ex, "Could not fetch lyrics for track {ItemId}.", track.ItemId);
                return null;
            }
        }, cancellationToken);

    internal static TrackLyricsResult? ParseLyricsJsonElement(JsonElement element)
    {
        if (element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        string? plain = null;
        string? lrc = null;

        if (element.ValueKind == JsonValueKind.Array)
        {
            if (element.GetArrayLength() > 0 && element[0].ValueKind == JsonValueKind.String)
            {
                plain = element[0].GetString();
            }

            if (element.GetArrayLength() > 1 && element[1].ValueKind == JsonValueKind.String)
            {
                lrc = element[1].GetString();
            }
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("lyrics", out var plainProp) && plainProp.ValueKind == JsonValueKind.String)
            {
                plain = plainProp.GetString();
            }

            if (element.TryGetProperty("lrc_lyrics", out var lrcProp) && lrcProp.ValueKind == JsonValueKind.String)
            {
                lrc = lrcProp.GetString();
            }
        }
        else if (element.ValueKind == JsonValueKind.String)
        {
            var value = element.GetString();
            if (LrcParser.HasTimestamps(value))
            {
                lrc = value;
            }
            else
            {
                plain = value;
            }
        }

        var result = new TrackLyricsResult(plain, lrc);
        return result.HasAnyLyrics ? result : null;
    }

    public async Task<IReadOnlyList<double>?> GetWaveformAsync(
        string itemId,
        string providerInstanceIdOrDomain,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await RequireWs().AudioAnalysisWaveFormAsync(itemId, providerInstanceIdOrDomain, cancellationToken).ConfigureAwait(false);
            return response.Result;
        }
        catch (MusicAssistantException)
        {
            return null;
        }
    }

    public async Task<bool> PairSendspinPlayerAsync(string pairingToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(pairingToken))
        {
            return false;
        }

        try
        {
            await RequireWs().SendspinPairWebPlayerAsync(pairingToken, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("Paired Sendspin local player with Music Assistant.");
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Automatic Sendspin pairing via Music Assistant failed.");
            return false;
        }
    }

    public async Task ToggleFavoriteAsync(MediaItemBase item)
    {
        var ws = RequireWs();
        if (item.Favorite ?? false)
        {
            await ws.RemoveFavoriteAsync(item).ConfigureAwait(false);
            item.Favorite = false;
        }
        else
        {
            await ws.AddFavoriteAsync(item).ConfigureAwait(false);
            item.Favorite = true;
        }
    }

    public async Task<Playlist?> CreatePlaylistAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var response = await RequireWs().MusicPlaylistsCreatePlaylistAsync(name.Trim(), cancellationToken: cancellationToken).ConfigureAwait(false);
        return response.Result;
    }

    public async Task<Playlist?> UpdatePlaylistAsync(Playlist playlist, string newName, string? description = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(playlist);
        ArgumentException.ThrowIfNullOrWhiteSpace(newName);

        var id = playlist.ItemId;
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new InvalidOperationException("Playlist does not have an item ID.");
        }

        playlist.Name = newName.Trim();
        if (description is not null)
        {
            playlist.Metadata ??= new Metadata();
            playlist.Metadata.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        }

        var response = await RequireWs().MusicPlaylistsUpdateAsync(id, playlist, cancellationToken: cancellationToken).ConfigureAwait(false);
        return response.Result ?? playlist;
    }

    public async Task DeletePlaylistAsync(string itemId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemId);
        await RequireWs().MusicPlaylistsRemoveAsync(itemId, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task AddTracksToPlaylistAsync(string playlistId, IReadOnlyList<string> uris, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playlistId);
        if (uris.Count == 0)
        {
            return;
        }

        await RequireWs().MusicPlaylistsAddPlaylistTracksAsync(playlistId, uris.ToList(), cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task RemoveTracksFromPlaylistAsync(string playlistId, IReadOnlyList<int> positions, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playlistId);
        if (positions.Count == 0)
        {
            return;
        }

        await RequireWs().MusicPlaylistsRemovePlaylistTracksAsync(playlistId, positions.ToList(), cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task MovePlaylistTrackAsync(string playlistId, int fromPosition, int toPosition, string? uri = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playlistId);
        await RequireWs().MusicPlaylistsMovePlaylistTrackAsync(playlistId, fromPosition, toPosition, uri, cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveQueueAsPlaylistAsync(string queueId, string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queueId);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        await RequireWs().PlayerQueuesSaveAsPlaylistAsync(queueId, name.Trim(), cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task AddToLibraryAsync(MediaItemBase item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (string.IsNullOrWhiteSpace(item.Uri))
        {
            throw new InvalidOperationException("Media item does not have a URI to add to the library.");
        }

        var escaped = System.Text.Json.JsonEncodedText.Encode(item.Uri).ToString();
        using var doc = System.Text.Json.JsonDocument.Parse($"\"{escaped}\"");
        await RequireWs().MusicLibraryAddItemAsync(doc.RootElement.Clone(), cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task RemoveFromLibraryAsync(MediaItemBase item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (string.IsNullOrWhiteSpace(item.ItemId))
        {
            throw new InvalidOperationException("Media item does not have an item ID to remove from the library.");
        }

        await RequireWs().MusicLibraryRemoveItemAsync(item.MediaType, item.ItemId, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public void Dispose()
    {
        UnsubscribeEvents();
        _isConnected = false;

        var client = Interlocked.Exchange(ref _client, null);
        if (client is not null)
        {
            try
            {
                client.Dispose();
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Ignored error while disposing Music Assistant client.");
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        UnsubscribeEvents();
        _isConnected = false;

        var client = Interlocked.Exchange(ref _client, null);
        if (client is not null)
        {
            await DisposeClientBestEffortAsync(client, ShutdownDisposeTimeout).ConfigureAwait(false);
        }
    }
}
