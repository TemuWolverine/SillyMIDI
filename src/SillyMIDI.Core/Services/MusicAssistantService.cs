using System.Text.Json;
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

public sealed class MusicAssistantService : IMusicAssistantService, IDisposable
{
    private readonly ILogger<MusicAssistantService> _logger;
    private MusicAssistantClient? _client;
    private IDisposable? _eventSubscription;
    private string? _currentServerUrl;
    private string? _currentUserName;
    private bool _isConnected;

    public MusicAssistantService(ILogger<MusicAssistantService>? logger = null)
    {
        _logger = logger ?? NullLogger<MusicAssistantService>.Instance;
    }

    public bool IsConnected => _isConnected && _client is not null;
    public string? CurrentServerUrl => _currentServerUrl;
    public string? CurrentUserName => _currentUserName;

    public event Action<Player>? PlayerUpdated;
    public event Action<string>? PlayerRemoved;
    public event Action<PlayerQueue>? QueueUpdated;
    public event Action<string>? QueueItemsUpdated;
    public event Action<QueueTimeUpdatedEvent>? QueueTimeUpdated;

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
            var normalized = ImageUrlHelper.NormalizeHost(serverUrl);
            if (string.IsNullOrWhiteSpace(normalized))
            {
                return new AuthResult(false, ErrorMessage: "Please enter a Music Assistant server address (e.g. 10.0.1.20:8095).");
            }

            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                return new AuthResult(false, ErrorMessage: "Please enter both username and password.");
            }

            await DisconnectCoreAsync().ConfigureAwait(false);

            try
            {
                var client = new MusicAssistantClient(normalized);
                var authResult = await client.WithRpc().LoginRestAsync(username.Trim(), password, cancellationToken: cancellationToken).ConfigureAwait(false);
                if (authResult is null || !authResult.Success || string.IsNullOrWhiteSpace(authResult.Token))
                {
                    _logger.LogWarning("REST login rejected for server {ServerUrl}.", normalized);
                    return new AuthResult(false, ErrorMessage: "Invalid username or password.");
                }

                var token = authResult.Token;
                _ = client.WithWs();
                _ = client.WithRpc();
                client.SetToken(token);

                var connected = await client.WithWs().ConnectAsync(cancellationToken).ConfigureAwait(false);
                if (!connected)
                {
                    _logger.LogWarning("WebSocket connection failed after login to {ServerUrl}.", normalized);
                    return new AuthResult(false, ErrorMessage: "Signed in, but could not establish WebSocket connection.");
                }

                _client = client;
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
        }, cancellationToken);
    }

    public Task<AuthResult> ConnectWithTokenAsync(
        string serverUrl,
        string token,
        CancellationToken cancellationToken = default)
    {
        return RunOffUiAsync(async () =>
        {
            var normalized = ImageUrlHelper.NormalizeHost(serverUrl);
            if (string.IsNullOrWhiteSpace(normalized) || string.IsNullOrWhiteSpace(token))
            {
                return new AuthResult(false, ErrorMessage: "Missing saved server address or token.");
            }

            await DisconnectCoreAsync().ConfigureAwait(false);

            try
            {
                var client = new MusicAssistantClient(normalized);
                _ = client.WithWs();
                _ = client.WithRpc();
                client.SetToken(token);

                var connected = await client.WithWs().ConnectAsync(cancellationToken).ConfigureAwait(false);
                if (!connected)
                {
                    _logger.LogWarning("Token reconnect WebSocket failed for {ServerUrl}.", normalized);
                    await client.WithWs().DisconnectAsync().ConfigureAwait(false);
                    return new AuthResult(false, ErrorMessage: "Saved token is invalid or server is unreachable.");
                }

                var me = await client.WithWs().AuthMeAsync(cancellationToken).ConfigureAwait(false);
                if (me?.Result is null)
                {
                    _logger.LogWarning("Saved session expired for {ServerUrl}.", normalized);
                    await client.WithWs().DisconnectAsync().ConfigureAwait(false);
                    return new AuthResult(false, ErrorMessage: "Saved session expired. Please sign in again.");
                }

                _client = client;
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
        }, cancellationToken);
    }

    public Task DisconnectAsync() => RunOffUiAsync(DisconnectCoreAsync);

    private async Task DisconnectCoreAsync()
    {
        _isConnected = false;
        _eventSubscription?.Dispose();
        _eventSubscription = null;

        var client = _client;
        _client = null;
        _currentUserName = null;

        if (client is not null)
        {
            try
            {
                await client.WithWs().DisconnectAsync().ConfigureAwait(false);
                _logger.LogInformation("Disconnected from Music Assistant.");
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Ignored error while disconnecting Music Assistant client.");
                // Best-effort teardown.
            }
        }
    }

    private void SubscribeEvents(MusicAssistantClient client)
    {
        _eventSubscription?.Dispose();
        _eventSubscription = client.WithWs().Events.Subscribe(ev =>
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

                case PlayerEventResponse playerEvent when playerEvent.Data is not null:
                    DispatchToUi(() => PlayerUpdated?.Invoke(playerEvent.Data));
                    break;

                case PlayerQueueEventResponse queueEvent when queueEvent.Data is not null:
                    DispatchToUi(() => QueueUpdated?.Invoke(queueEvent.Data));
                    if (queueEvent.EventName == EventType.QueueItemsUpdated)
                    {
                        var queueId = queueEvent.Data.QueueId ?? queueEvent.ObjectId;
                        if (!string.IsNullOrEmpty(queueId))
                        {
                            DispatchToUi(() => QueueItemsUpdated?.Invoke(queueId));
                        }
                    }
                    break;

                case PlayerQueueTimeUpdatedEventResponse timeEvent when !string.IsNullOrEmpty(timeEvent.ObjectId):
                    DispatchToUi(() => QueueTimeUpdated?.Invoke(new QueueTimeUpdatedEvent(timeEvent.ObjectId, timeEvent.Data)));
                    break;
            }
        });
    }

    private static void DispatchToUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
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

    public Task<IReadOnlyList<Player>> GetPlayersAsync()
        => RunOffUiAsync<IReadOnlyList<Player>>(async () =>
        {
            var response = await RequireWs().PlayersAllAsync(returnUnavailable: false, returnDisabled: false).ConfigureAwait(false);
            return response.Result ?? [];
        });

    public Task<PlayerQueue?> GetActiveQueueAsync(string playerId)
        => RunOffUiAsync<PlayerQueue?>(async () =>
        {
            var response = await RequireWs().PlayerQueuesGetActiveQueueAsync(playerId).ConfigureAwait(false);
            return response.Result;
        });

    public Task<IReadOnlyList<QueuedItem>> GetQueueItemsAsync(string queueId, int limit = 200, int offset = 0)
        => RunOffUiAsync<IReadOnlyList<QueuedItem>>(async () =>
        {
            var response = await RequireWs().PlayerQueuesItemsAsync(queueId, limit: limit, offset: offset).ConfigureAwait(false);
            return response.Result ?? [];
        });

    public Task PlayQueueItemAsync(string queueId, string indexOrItemId)
        => RunOffUiAsync(() => RequireWs().PlayerQueuesPlayIndexAsync(queueId, indexOrItemId));

    public Task PlayMediaAsync(string queueId, MediaItemBase item, PlayMode mode = PlayMode.Play, bool radioMode = false)
        => RunOffUiAsync(async () =>
        {
            await RequireWs().PlayAsync(queueId, item, mode, radioMode).ConfigureAwait(false);
        });

    public Task PlayPauseAsync(string playerId)
        => RunOffUiAsync(async () =>
        {
            await RequireWs().PlayersCmdPlayPauseAsync(playerId).ConfigureAwait(false);
        });

    public Task NextAsync(string playerId)
        => RunOffUiAsync(async () =>
        {
            await RequireWs().PlayersCmdNextAsync(playerId).ConfigureAwait(false);
        });

    public Task PreviousAsync(string playerId)
        => RunOffUiAsync(async () =>
        {
            await RequireWs().PlayersCmdPreviousAsync(playerId).ConfigureAwait(false);
        });

    public Task SeekAsync(string queueId, int positionSeconds)
        => RunOffUiAsync(async () =>
        {
            await RequireWs().PlayerQueuesSeekAsync(queueId, Math.Max(0, positionSeconds)).ConfigureAwait(false);
        });

    public Task SetVolumeAsync(string playerId, int volumeLevel)
        => RunOffUiAsync(async () =>
        {
            await RequireWs().PlayersCmdVolumeSetAsync(playerId, Math.Clamp(volumeLevel, 0, 100)).ConfigureAwait(false);
        });

    public Task SetMuteAsync(string playerId, bool muted)
        => RunOffUiAsync(async () =>
        {
            await RequireWs().PlayersCmdVolumeMuteAsync(playerId, muted).ConfigureAwait(false);
        });

    public Task SetGroupVolumeAsync(string playerId, int volumeLevel)
        => RunOffUiAsync(async () =>
        {
            await RequireWs().PlayersCmdGroupVolumeAsync(playerId, Math.Clamp(volumeLevel, 0, 100)).ConfigureAwait(false);
        });

    public Task SetGroupMuteAsync(string playerId, bool muted)
        => RunOffUiAsync(async () =>
        {
            await RequireWs().PlayersCmdGroupVolumeMuteAsync(playerId, muted).ConfigureAwait(false);
        });

    public Task AddPlayerToGroupAsync(string targetPlayerId, string memberPlayerId)
        => RunOffUiAsync(async () =>
        {
            // PlayersCmdGroupAsync takes (playerId: joining member, targetPlayer: leader/group).
            await RequireWs().PlayersCmdGroupAsync(memberPlayerId, targetPlayerId).ConfigureAwait(false);
            _logger.LogInformation("Added player {MemberPlayerId} to group {TargetPlayerId}.", memberPlayerId, targetPlayerId);
        });

    public Task RemovePlayerFromGroupAsync(string targetPlayerId, string memberPlayerId)
        => RunOffUiAsync(async () =>
        {
            await RequireWs().PlayersCmdSetMembersAsync(targetPlayerId, playerIdsToRemove: [memberPlayerId]).ConfigureAwait(false);
            _logger.LogInformation("Removed player {MemberPlayerId} from group {TargetPlayerId}.", memberPlayerId, targetPlayerId);
        });

    public Task SetShuffleAsync(string queueId, bool shuffleEnabled)
        => RunOffUiAsync(async () =>
        {
            await RequireWs().PlayerQueuesShuffleAsync(queueId, shuffleEnabled).ConfigureAwait(false);
        });

    public Task SetRepeatAsync(string queueId, RepeatMode repeatMode)
        => RunOffUiAsync(async () =>
        {
            await RequireWs().PlayerQueuesRepeatAsync(queueId, repeatMode).ConfigureAwait(false);
        });

    public Task SetPowerAsync(string playerId, bool powered)
        => RunOffUiAsync(async () =>
        {
            await RequireWs().PlayersCmdPowerAsync(playerId, powered).ConfigureAwait(false);
        });

    public Task<IReadOnlyList<Recommendation>> GetRecommendationsAsync()
        => RunOffUiAsync<IReadOnlyList<Recommendation>>(async () =>
        {
            var response = await RequireWs().MusicRecommendationsAsync().ConfigureAwait(false);
            return response.Result ?? [];
        });

    public Task<IReadOnlyList<Item>> GetRecentlyPlayedAsync(int limit = 20)
        => RunOffUiAsync<IReadOnlyList<Item>>(async () =>
        {
            var response = await RequireWs().MusicRecentlyPlayedItemsAsync(limit: limit).ConfigureAwait(false);
            return response.Result ?? [];
        });

    public Task<Search> SearchAsync(string query, int limit = 25, bool libraryOnly = false)
        => RunOffUiAsync(async () =>
        {
            var response = await RequireWs().MusicSearchAsync(query, limit: limit, libraryOnly: libraryOnly).ConfigureAwait(false);
            return response.Result ?? new Search();
        });

    public Task<IReadOnlyList<Artist>> GetArtistsAsync(int limit = 50, int offset = 0, bool favoriteOnly = false)
        => RunOffUiAsync<IReadOnlyList<Artist>>(async () =>
        {
            var response = await RequireWs().MusicArtistsLibraryItemsAsync(
                favorite: favoriteOnly ? true : null,
                limit: limit,
                offset: offset,
                orderBy: "sort_name").ConfigureAwait(false);
            return response.Result ?? [];
        });

    public Task<IReadOnlyList<Album>> GetArtistAlbumsAsync(string artistId, string provider)
        => RunOffUiAsync<IReadOnlyList<Album>>(async () =>
        {
            var response = await RequireWs().MusicArtistsArtistAlbumsAsync(artistId, provider).ConfigureAwait(false);
            return response.Result ?? [];
        });

    public Task<IReadOnlyList<Item>> GetArtistTracksAsync(string artistId, string provider)
        => RunOffUiAsync<IReadOnlyList<Item>>(async () =>
        {
            var response = await RequireWs().MusicArtistsArtistTracksAsync(artistId, provider).ConfigureAwait(false);
            return response.Result ?? [];
        });

    public Task<IReadOnlyList<Album>> GetAlbumsAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name)
        => RunOffUiAsync<IReadOnlyList<Album>>(async () =>
        {
            var response = await RequireWs().MusicAlbumsLibraryItemsAsync(
                favorite: favoriteOnly ? true : null,
                limit: limit,
                offset: offset,
                orderBy: order == OrderBy.Unknown ? null : order.ToString()).ConfigureAwait(false);
            return response.Result ?? [];
        });

    public Task<IReadOnlyList<Item>> GetAlbumTracksAsync(string albumId, string provider)
        => RunOffUiAsync<IReadOnlyList<Item>>(async () =>
        {
            var response = await RequireWs().MusicAlbumsAlbumTracksAsync(albumId, provider).ConfigureAwait(false);
            return response.Result ?? [];
        });

    public Task<IReadOnlyList<Item>> GetTracksAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name)
        => RunOffUiAsync<IReadOnlyList<Item>>(async () =>
        {
            var response = await RequireWs().MusicTracksLibraryItemsAsync(
                favorite: favoriteOnly ? true : null,
                limit: limit,
                offset: offset,
                orderBy: order == OrderBy.Unknown ? null : order.ToString()).ConfigureAwait(false);
            return response.Result ?? [];
        });

    public Task<IReadOnlyList<Playlist>> GetPlaylistsAsync(int limit = 50, int offset = 0, bool favoriteOnly = false)
        => RunOffUiAsync<IReadOnlyList<Playlist>>(async () =>
        {
            var response = await RequireWs().MusicPlaylistsLibraryItemsAsync(
                favorite: favoriteOnly ? true : null,
                limit: limit,
                offset: offset,
                orderBy: "name").ConfigureAwait(false);
            return response.Result ?? [];
        });

    public Task<IReadOnlyList<Item>> GetPlaylistTracksAsync(string playlistId, string provider)
        => RunOffUiAsync<IReadOnlyList<Item>>(async () =>
        {
            var response = await RequireWs().MusicPlaylistsPlaylistTracksAsync(playlistId, provider).ConfigureAwait(false);
            return response.Result ?? [];
        });

    public Task<Track?> GetTrackAsync(string itemId, string providerInstanceIdOrDomain)
        => RunOffUiAsync<Track?>(async () =>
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
        });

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

    public Task<IReadOnlyList<double>?> GetWaveformAsync(
        string itemId,
        string providerInstanceIdOrDomain,
        CancellationToken cancellationToken = default)
        => RunOffUiAsync<IReadOnlyList<double>?>(async () =>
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
        }, cancellationToken);

    public Task ToggleFavoriteAsync(MediaItemBase item)
        => RunOffUiAsync(async () =>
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
        });

    public void Dispose()
    {
        _eventSubscription?.Dispose();
        _eventSubscription = null;
        _isConnected = false;
    }
}
