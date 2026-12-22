using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SillyMIDI.Extensions;
using SillyMIDI.MusicAssistant;
using SillyMIDI.MusicAssistant.Events;
using SillyMIDI.MusicAssistant.Helpers;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.MusicAssistant.WsExtensions;

namespace SillyMIDI.Services;

public sealed partial class MusicAssistantService : IMusicAssistantService, IDisposable, IAsyncDisposable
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

    private static void DispatchToUi(Action action) => UiThread.PostOrInvoke(action);

    private MusicAssistantClientWs RequireWs()
    {
        if (_client is null || !_isConnected)
        {
            throw new InvalidOperationException("Not connected to Music Assistant.");
        }

        return _client.WithWs();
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
