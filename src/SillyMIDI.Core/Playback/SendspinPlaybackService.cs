using Microsoft.Extensions.Logging;
using Sendspin.SDK.Audio;
using Sendspin.SDK.Client;
using Sendspin.SDK.Connection;
using Sendspin.SDK.Connection.Noise;
using Sendspin.SDK.Models;
using Sendspin.SDK.Synchronization;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.Platform;

namespace SillyMIDI.Playback;

public sealed class SendspinPlaybackService : ISendspinPlaybackService
{
    private const int SendspinPort = 8927;
    private const int AudioBufferCapacityMs = PlayerBufferCapacity.DefaultDecodedBufferMilliseconds;
    private static readonly TimeSpan DisposeTimeout = TimeSpan.FromSeconds(2);

    private readonly IAudioPlaybackService _audioPlayback;
    private readonly IPlatformPaths _platformPaths;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<SendspinPlaybackService> _logger;
    private readonly Lock _initLock = new();
    private readonly SemaphoreSlim _initGate = new(1, 1);
    private readonly SemaphoreSlim _connectionGate = new(1, 1);

    private SendspinClientService? _sendspinClient;
    private AudioPipeline? _audioPipeline;
    private IAudioPlayer? _activePlayer;
    private SendspinIdentity? _identity;
    private Uri? _connectedEndpoint;
    private volatile string? _selectedOutputDeviceId;
    private volatile AudioPlayerState _playerState = AudioPlayerState.Uninitialized;
    private volatile string? _lastError;
    private volatile bool _initialized;
    private int _disposed;

    public SendspinPlaybackService(
        IAudioPlaybackService audioPlayback,
        IPlatformPaths platformPaths,
        ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(audioPlayback);
        ArgumentNullException.ThrowIfNull(platformPaths);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        _audioPlayback = audioPlayback;
        _platformPaths = platformPaths;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<SendspinPlaybackService>();
        ClientName = BuildClientName(_audioPlayback.DeviceName);
    }

    public bool IsSupported => _audioPlayback.IsSupported;
    public string BackendName => _audioPlayback.BackendName;
    public string ClientName { get; }
    public string? ClientId => _identity?.PeerId;
    public bool IsConnected => _sendspinClient?.ConnectionState == ConnectionState.Connected;
    public ConnectionState ConnectionState => _sendspinClient?.ConnectionState ?? ConnectionState.Disconnected;
    public SendspinTrustLevel TrustLevel => _sendspinClient?.TrustLevel ?? SendspinTrustLevel.None;
    public AudioPlayerState PlayerState => _playerState;
    public string? LastError => _lastError;
    public bool SupportsOutputDeviceSelection => _audioPlayback.SupportsOutputDeviceSelection;
    public string? SelectedOutputDeviceId => _selectedOutputDeviceId;

    public IReadOnlyList<AudioDeviceInfo> GetOutputDevices()
        => _audioPlayback.SupportsOutputDeviceSelection ? _audioPlayback.GetOutputDevices() : [];

    public async Task SetOutputDeviceAsync(string? deviceId, CancellationToken cancellationToken = default)
    {
        var normalized = string.IsNullOrWhiteSpace(deviceId) ? null : deviceId;
        _selectedOutputDeviceId = normalized;

        IAudioPlayer? player;
        lock (_initLock)
        {
            player = _activePlayer;
        }

        if (player is not null)
        {
            await player.SwitchDeviceAsync(normalized, cancellationToken).ConfigureAwait(false);
        }

        RaiseStateChanged();
    }

    public event Action? StateChanged;
    public event Action<string>? PairingCompleted;

    private static string BuildClientName(string? platformDeviceName)
    {
        if (!string.IsNullOrWhiteSpace(platformDeviceName))
        {
            return $"{platformDeviceName.Trim()} (SillyMIDI)";
        }

        string? machineName = null;
        try
        {
            machineName = Environment.MachineName;
        }
        catch
        {
            // Some sandboxed/mobile runtimes may not expose MachineName.
        }

        if (string.IsNullOrWhiteSpace(machineName) ||
            string.Equals(machineName.Trim(), "localhost", StringComparison.OrdinalIgnoreCase))
        {
            return "SillyMIDI";
        }

        return $"{machineName.Trim()} (SillyMIDI)";
    }

    internal static Uri? BuildSendspinEndpointUri(string? serverUrl)
    {
        if (string.IsNullOrWhiteSpace(serverUrl))
        {
            return null;
        }

        var trimmed = serverUrl.Trim();
        string? host = null;

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var absolute) && !string.IsNullOrWhiteSpace(absolute.Host))
        {
            host = absolute.Host;
        }
        else if (Uri.TryCreate($"ws://{trimmed}", UriKind.Absolute, out var relative) && !string.IsNullOrWhiteSpace(relative.Host))
        {
            host = relative.Host;
        }

        if (string.IsNullOrWhiteSpace(host))
        {
            return null;
        }

        var builder = new UriBuilder("ws", host, SendspinPort, "/sendspin");
        return builder.Uri;
    }

    private async Task EnsureInitializedAsync(CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref _disposed) != 0 || !IsSupported || _initialized)
        {
            return;
        }

        await _initGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _disposed) != 0 || !IsSupported || _initialized)
            {
                return;
            }

            await Task.Run(InitializeCore, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _initGate.Release();
        }
    }

    private void EnsureInitialized()
    {
        if (Volatile.Read(ref _disposed) != 0 || !IsSupported || _initialized)
        {
            return;
        }

        _initGate.Wait();
        try
        {
            if (Volatile.Read(ref _disposed) != 0 || !IsSupported || _initialized)
            {
                return;
            }

            InitializeCore();
        }
        finally
        {
            _initGate.Release();
        }
    }

    private void InitializeCore()
    {
        AudioPipeline? createdPipeline = null;
        try
        {
            var sendspinDir = Path.Combine(_platformPaths.GetConfigDirectory(), "sendspin");
            Directory.CreateDirectory(sendspinDir);

            var identityStore = new FileSendspinIdentityStore(
                Path.Combine(sendspinDir, "identity.key"),
                _loggerFactory.CreateLogger<FileSendspinIdentityStore>());
            _identity = SendspinIdentity.FromStore(identityStore);

            var pairingStore = new FilePairingRecordStore(
                Path.Combine(sendspinDir, "pairings.json"),
                _loggerFactory.CreateLogger<FilePairingRecordStore>());

            var outputDelayStore = new FileOutputDelayStore(
                Path.Combine(sendspinDir, "output_delay.txt"));

            var clockSync = new KalmanClockSynchronizer(
                _loggerFactory.CreateLogger<KalmanClockSynchronizer>());

            var decoderFactory = new AudioDecoderFactory(_loggerFactory);

            createdPipeline = new AudioPipeline(
                _loggerFactory.CreateLogger<AudioPipeline>(),
                decoderFactory,
                clockSync,
                bufferFactory: (format, sync) => new TimedAudioBuffer(
                    format,
                    sync,
                    AudioBufferCapacityMs,
                    syncOptions: null,
                    _loggerFactory.CreateLogger<TimedAudioBuffer>())
                {
                    TargetBufferMilliseconds = 250
                },
                playerFactory: () =>
                {
                    var player = _audioPlayback.CreatePlayer();
                    lock (_initLock)
                    {
                        _activePlayer = player;
                    }

                    var preferredDevice = _selectedOutputDeviceId;
                    if (!string.IsNullOrWhiteSpace(preferredDevice))
                    {
                        _ = ApplyPreferredDeviceAsync(player, preferredDevice);
                    }

                    return player;
                },
                sourceFactory: (buffer, timeFunc) => new SyncCorrectedSampleSource(
                    buffer,
                    timeFunc,
                    logger: _loggerFactory.CreateLogger<SyncCorrectedSampleSource>()),
                precisionTimer: null,
                waitForConvergence: true,
                convergenceTimeoutMs: 5000);
            _audioPipeline = createdPipeline;

            var capabilities = new ClientCapabilities
            {
                Roles = ["player@v1"],
                ClientName = ClientName,
                ProductName = "SillyMIDI",
                Manufacturer = "TemuWolverine",
                SoftwareVersion = typeof(SendspinPlaybackService).Assembly.GetName().Version?.ToString() ?? "1.0.0",
                InitialVolume = 100,
                InitialMuted = false,
                AudioBufferCapacityMs = AudioBufferCapacityMs,
                SupportsSetOutputDelay = true,
                UnpairedAccessEnabled = false,
                AudioFormats = AudioFormatBuilder.BuildFormats(_audioPlayback.Capabilities, preferredCodec: "flac")
            };

            _sendspinClient = SendspinClientService.CreateForDial(
                _loggerFactory,
                new SendspinClientOptions
                {
                    Identity = _identity,
                    PairingRecordStore = pairingStore,
                    OutputDelayStore = outputDelayStore,
                    ClockSynchronizer = clockSync,
                    AudioPipeline = _audioPipeline,
                    Capabilities = capabilities
                });

            _sendspinClient.ConnectionStateChanged += HandleConnectionStateChanged;
            _sendspinClient.PairingCompleted += HandlePairingCompleted;
            _sendspinClient.PlayerStateChanged += HandlePlayerStateChanged;
            _audioPipeline.StateChanged += HandlePipelineStateChanged;
            _audioPipeline.ErrorOccurred += HandlePipelineError;

            _playerState = AudioPlayerState.Stopped;
            _lastError = null;
            _initialized = true;
            _logger.LogInformation(
                "Sendspin playback initialized ({Backend}, ClientId={ClientId}, Name={ClientName}).",
                BackendName,
                _identity.PeerId,
                ClientName);
        }
        catch (Exception ex)
        {
            if (createdPipeline is not null && _sendspinClient is null)
            {
                _audioPipeline = null;
                try
                {
                    _ = Task.Run(async () => await createdPipeline.DisposeAsync().ConfigureAwait(false));
                }
                catch
                {
                    // Best-effort cleanup of partially initialized pipeline.
                }
            }

            _playerState = AudioPlayerState.Error;
            _lastError = $"Sendspin initialization failed: {ex.Message}";
            _logger.LogError(ex, "Failed to initialize Sendspin playback service.");
        }
    }

    private async Task ApplyPreferredDeviceAsync(IAudioPlayer player, string deviceId)
    {
        try
        {
            if (Volatile.Read(ref _disposed) != 0 ||
                !string.Equals(_selectedOutputDeviceId, deviceId, StringComparison.Ordinal))
            {
                return;
            }

            await player.SwitchDeviceAsync(deviceId).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to apply preferred audio output device {DeviceId}.", deviceId);
        }
    }

    public async Task<string?> GetPairingTokenAsync(CancellationToken cancellationToken = default)
    {
        if (!IsSupported || Volatile.Read(ref _disposed) != 0)
        {
            return null;
        }

        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        return ReadPairingTokenCore();
    }

    public string? GetPairingToken()
    {
        if (!IsSupported || Volatile.Read(ref _disposed) != 0)
        {
            return null;
        }

        EnsureInitialized();
        return ReadPairingTokenCore();
    }

    private string? ReadPairingTokenCore()
    {
        try
        {
            return _sendspinClient?.EnsurePairingPsk();
        }
        catch (Exception ex)
        {
            _lastError = $"Unable to read pairing token: {ex.Message}";
            _logger.LogWarning(ex, "Unable to read Sendspin pairing token.");
            RaiseStateChanged();
            return null;
        }
    }

    public async Task<string?> RotatePairingTokenAsync(CancellationToken cancellationToken = default)
    {
        if (!IsSupported || Volatile.Read(ref _disposed) != 0)
        {
            return null;
        }

        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        return RotatePairingTokenCore();
    }

    public string? RotatePairingToken()
    {
        if (!IsSupported || Volatile.Read(ref _disposed) != 0)
        {
            return null;
        }

        EnsureInitialized();
        return RotatePairingTokenCore();
    }

    private string? RotatePairingTokenCore()
    {
        try
        {
            var token = _sendspinClient?.RotatePairingPsk();
            RaiseStateChanged();
            return token;
        }
        catch (Exception ex)
        {
            _lastError = $"Unable to rotate pairing token: {ex.Message}";
            _logger.LogWarning(ex, "Unable to rotate Sendspin pairing token.");
            RaiseStateChanged();
            return null;
        }
    }

    public bool IsThisDevice(Player? player)
    {
        if (player is null)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(ClientId) &&
            string.Equals(player.PlayerId, ClientId, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.Equals(player.DisplayName, ClientName, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(player.Name, ClientName, StringComparison.OrdinalIgnoreCase);
    }

    public Task ConnectAsync(
        string serverUrl,
        Func<string, CancellationToken, Task<bool>>? pairWithServerAsync = null,
        CancellationToken cancellationToken = default)
    {
        if (!IsSupported || Volatile.Read(ref _disposed) != 0)
        {
            return Task.CompletedTask;
        }

        return Task.Run(async () =>
        {
            await _connectionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (Volatile.Read(ref _disposed) != 0)
                {
                    return;
                }

                var endpointUri = BuildSendspinEndpointUri(serverUrl);
                if (endpointUri is null)
                {
                    SetError("Invalid Music Assistant server address for Sendspin connection.");
                    return;
                }

                await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
                if (_sendspinClient is null)
                {
                    RaiseStateChanged();
                    return;
                }

                var currentState = _sendspinClient.ConnectionState;
                if (_connectedEndpoint == endpointUri &&
                    currentState is ConnectionState.Connected or ConnectionState.Connecting or ConnectionState.Handshaking or ConnectionState.Reconnecting)
                {
                    return;
                }

                if (IsConnected)
                {
                    await DisconnectCoreAsync().ConfigureAwait(false);
                }

                _lastError = null;
                RaiseStateChanged();

                try
                {
                    await _sendspinClient.ConnectAsync(endpointUri, cancellationToken).ConfigureAwait(false);
                    CompleteConnection(endpointUri);
                }
                catch (SendspinHandshakeException ex) when (ex.Kind is HandshakeFailureKind.PairingRequired or HandshakeFailureKind.PairingStateDiverged)
                {
                    _logger.LogWarning(ex, "Sendspin handshake requires pairing ({Kind}).", ex.Kind);

                    if (pairWithServerAsync is not null)
                    {
                        try
                        {
                            var token = _sendspinClient.EnsurePairingPsk();
                            var paired = await pairWithServerAsync(token, cancellationToken).ConfigureAwait(false);
                            if (paired)
                            {
                                await _sendspinClient.ConnectAsync(endpointUri, cancellationToken).ConfigureAwait(false);
                                CompleteConnection(endpointUri);
                                return;
                            }
                        }
                        catch (SendspinHandshakeException retryEx)
                        {
                            _logger.LogError(retryEx, "Sendspin handshake failed after pairing ({Kind}).", retryEx.Kind);
                            SetError($"Sendspin handshake failed ({retryEx.Kind}): {retryEx.Message}");
                            return;
                        }
                        catch (TimeoutException retryTimeoutEx)
                        {
                            _logger.LogWarning(retryTimeoutEx, "Timed out waiting for Sendspin handshake after pairing.");
                            SetError("Timed out waiting for Sendspin server handshake.");
                            return;
                        }
                        catch (Exception retryEx)
                        {
                            _logger.LogError(retryEx, "Error retrying Sendspin connection after pairing.");
                            SetError($"Sendspin connection failed: {retryEx.Message}");
                            return;
                        }
                    }

                    SetError("Sendspin pairing required. Open Settings to pair or copy the pairing token into Music Assistant.");
                }
                catch (SendspinHandshakeException ex) when (ex.Kind == HandshakeFailureKind.LegacyServer)
                {
                    _logger.LogError(ex, "Sendspin server does not support encrypted protocol.");
                    SetError("Sendspin server does not support encrypted protocol (requires aiosendspin 10.0.0+).");
                }
                catch (SendspinHandshakeException ex)
                {
                    _logger.LogError(ex, "Sendspin handshake failed ({Kind}).", ex.Kind);
                    SetError($"Sendspin handshake failed ({ex.Kind}): {ex.Message}");
                }
                catch (TimeoutException ex)
                {
                    _logger.LogWarning(ex, "Timed out waiting for Sendspin server handshake.");
                    SetError("Timed out waiting for Sendspin server handshake.");
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    _logger.LogDebug("Sendspin connection canceled.");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error connecting to Sendspin server {Endpoint}.", endpointUri);
                    SetError($"Sendspin connection failed: {ex.Message}");
                }
            }
            finally
            {
                try
                {
                    _connectionGate.Release();
                }
                catch (ObjectDisposedException)
                {
                    // Ignore release races during disposal.
                }
            }
        }, cancellationToken);
    }

    public Task DisconnectAsync()
    {
        if (!IsSupported || Volatile.Read(ref _disposed) != 0 || _sendspinClient is null)
        {
            return Task.CompletedTask;
        }

        return Task.Run(async () =>
        {
            try
            {
                await _connectionGate.WaitAsync().ConfigureAwait(false);
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            try
            {
                if (Volatile.Read(ref _disposed) == 0)
                {
                    await DisconnectCoreAsync().ConfigureAwait(false);
                }
            }
            finally
            {
                try
                {
                    _connectionGate.Release();
                }
                catch (ObjectDisposedException)
                {
                    // Ignore release races during disposal.
                }
            }
        });
    }

    private async Task DisconnectCoreAsync()
    {
        if (_sendspinClient is null)
        {
            return;
        }

        try
        {
            await _sendspinClient.DisconnectAsync().ConfigureAwait(false);
            _connectedEndpoint = null;
            _playerState = AudioPlayerState.Stopped;
            _logger.LogInformation("Disconnected from Sendspin server.");
            RaiseStateChanged();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error disconnecting from Sendspin server.");
            SetError($"Disconnection failed: {ex.Message}");
        }
    }

    private void CompleteConnection(Uri endpointUri)
    {
        _connectedEndpoint = endpointUri;
        _lastError = null;
        if (_playerState == AudioPlayerState.Error)
        {
            _playerState = AudioPlayerState.Stopped;
        }

        _logger.LogInformation(
            "Connected to Sendspin server {Endpoint} (Trust={TrustLevel}).",
            endpointUri,
            TrustLevel);
        RaiseStateChanged();
    }

    private void SetError(string message)
    {
        _lastError = message;
        _playerState = AudioPlayerState.Error;
        RaiseStateChanged();
    }

    private void HandleConnectionStateChanged(object? sender, ConnectionStateChangedEventArgs e)
    {
        if (e.NewState == ConnectionState.Disconnected)
        {
            _connectedEndpoint = null;
        }

        RaiseStateChanged();
    }

    private void HandlePairingCompleted(object? sender, string serverId)
    {
        _logger.LogInformation("Sendspin pairing completed with server {ServerId}.", serverId);
        _lastError = null;
        PairingCompleted?.Invoke(serverId);
        RaiseStateChanged();
    }

    private void HandlePlayerStateChanged(object? sender, PlayerState playerState)
    {
        _logger.LogDebug(
            "Sendspin player state updated: Volume={Volume}%, Muted={Muted}.",
            playerState?.Volume ?? 0,
            playerState?.Muted ?? false);
    }

    private void HandlePipelineStateChanged(object? sender, AudioPipelineState state)
    {
        var mapped = state switch
        {
            AudioPipelineState.Playing => AudioPlayerState.Playing,
            AudioPipelineState.Error => AudioPlayerState.Error,
            _ => AudioPlayerState.Stopped
        };

        if (_playerState != mapped)
        {
            _playerState = mapped;
            RaiseStateChanged();
        }
    }

    private void HandlePipelineError(object? sender, AudioPipelineError error)
    {
        _lastError = error.Message;
        _logger.LogWarning(error.Exception, "Sendspin audio pipeline error: {Message}", error.Message);
        RaiseStateChanged();
    }

    private void RaiseStateChanged() => StateChanged?.Invoke();

    public void Dispose()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        try
        {
            Task.Run(() => DisposeAsync().AsTask()).Wait(DisposeTimeout);
        }
        catch
        {
            // Best-effort cleanup on shutdown.
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        SendspinClientService? sendspinClient;
        AudioPipeline? audioPipeline;
        lock (_initLock)
        {
            sendspinClient = _sendspinClient;
            audioPipeline = _audioPipeline;
            _sendspinClient = null;
            _audioPipeline = null;
            _activePlayer = null;
            _initialized = false;
        }

        if (sendspinClient is not null)
        {
            sendspinClient.ConnectionStateChanged -= HandleConnectionStateChanged;
            sendspinClient.PairingCompleted -= HandlePairingCompleted;
            sendspinClient.PlayerStateChanged -= HandlePlayerStateChanged;
        }

        if (audioPipeline is not null)
        {
            audioPipeline.StateChanged -= HandlePipelineStateChanged;
            audioPipeline.ErrorOccurred -= HandlePipelineError;
        }

        try
        {
            if (sendspinClient is not null)
            {
                await sendspinClient.DisposeAsync().AsTask().WaitAsync(DisposeTimeout).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Ignored error while disposing SendspinClientService.");
        }

        try
        {
            if (audioPipeline is not null)
            {
                await audioPipeline.DisposeAsync().AsTask().WaitAsync(DisposeTimeout).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Ignored error while disposing AudioPipeline.");
        }
    }
}
