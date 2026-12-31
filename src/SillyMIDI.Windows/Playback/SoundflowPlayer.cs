using Microsoft.Extensions.Logging;
using Sendspin.SDK.Audio;
using SoundFlow.Abstracts.Devices;
using SoundFlow.Backends.MiniAudio;
using SoundFlow.Backends.MiniAudio.Devices;
using SoundFlow.Components;
using SoundFlow.Enums;
using SendspinAudioFormat = Sendspin.SDK.Models.AudioFormat;

namespace SillyMIDI.Windows.Playback;

public sealed class SoundflowPlayer : IAudioPlayer
{
    private readonly ILogger<SoundflowPlayer> _logger;
    private readonly Lock _stateLock = new();
    private readonly Lock _lifecycleLock = new();

    private MiniAudioEngine? _engine;
    private AudioPlaybackDevice? _playbackDevice;
    private SoundFlow.Structs.AudioFormat? _sfFormat;
    private SoundFlowSampleSourceProvider? _provider;
    private SoundPlayer? _soundPlayer;
    private SendspinAudioFormat? _format;
    private IAudioSampleSource? _sampleSource;
    private volatile AudioPlayerState _state = AudioPlayerState.Uninitialized;
    private float _volume = 1.0f;
    private bool _isMuted;
    private bool _deviceStarted;
    private int _disposed;

    public SoundflowPlayer(ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(loggerFactory);
        _logger = loggerFactory.CreateLogger<SoundflowPlayer>();
    }

    public event EventHandler<AudioPlayerError>? ErrorOccurred;
    public event EventHandler<AudioPlayerState>? StateChanged;

    public AudioPlayerState State => _state;
    public SendspinAudioFormat? OutputFormat => _format;
    public int OutputLatencyMs { get; private set; } = 50;

    public bool IsMuted
    {
        get => Volatile.Read(ref _isMuted);
        set => Volatile.Write(ref _isMuted, value);
    }

    public float Volume
    {
        get => Volatile.Read(ref _volume);
        set => Volatile.Write(ref _volume, Math.Clamp(value, 0f, 1f));
    }

    public Task InitializeAsync(SendspinAudioFormat format, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        ArgumentNullException.ThrowIfNull(format);
        ct.ThrowIfCancellationRequested();

        Exception? initError = null;
        lock (_lifecycleLock)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return Task.CompletedTask;
            }

            CleanupResources();
            _format = format;
            try
            {
                _engine = new MiniAudioEngine();
                _engine.UpdateAudioDevicesInfo();

                foreach (var device in _engine.PlaybackDevices)
                {
                    _logger.LogDebug(
                        "SoundFlow playback device: Name=\"{Name}\" IsDefault={IsDefault}",
                        device.Name,
                        device.IsDefault);
                }

                var sfFormat = new SoundFlow.Structs.AudioFormat
                {
                    Format = SampleFormat.F32,
                    Channels = format.Channels,
                    SampleRate = format.SampleRate,
                    Layout = SoundFlow.Structs.AudioFormat.GetLayoutFromChannels(format.Channels)
                };

                var deviceConfig = new MiniAudioDeviceConfig { NoFixedSizedCallback = true };
                _playbackDevice = _engine.InitializePlaybackDevice(null, sfFormat, deviceConfig);
                _sfFormat = sfFormat;
                _deviceStarted = false;

                if (_sampleSource is not null)
                {
                    AttachSampleSource(_sampleSource);
                }

                _logger.LogInformation(
                    "SoundFlow initialized: {SampleRate}Hz, {Channels}ch",
                    format.SampleRate,
                    format.Channels);
            }
            catch (Exception ex)
            {
                initError = ex;
            }
        }

        if (initError is not null)
        {
            RaiseError("SoundFlow initialization failed", initError, setErrorState: true);
            throw initError;
        }

        SetState(AudioPlayerState.Stopped);
        return Task.CompletedTask;
    }

    public void SetSampleSource(IAudioSampleSource source)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        ArgumentNullException.ThrowIfNull(source);

        Exception? error = null;
        lock (_lifecycleLock)
        {
            _sampleSource = source;
            if (Volatile.Read(ref _disposed) != 0 || _engine is null || _playbackDevice is null || _sfFormat is null)
            {
                return;
            }

            try
            {
                AttachSampleSource(_sampleSource);
            }
            catch (Exception ex)
            {
                error = ex;
            }
        }

        if (error is not null)
        {
            RaiseError("SoundFlow SetSampleSource failed", error);
        }
    }

    private void AttachSampleSource(IAudioSampleSource source)
    {
        DetachAndDisposeSoundPlayer();

        _provider = new SoundFlowSampleSourceProvider(
            source,
            _sfFormat!.Value,
            () => Volatile.Read(ref _volume),
            () => Volatile.Read(ref _isMuted));

        _soundPlayer = new SoundPlayer(_engine!, _sfFormat.Value, _provider);
        _playbackDevice!.MasterMixer.AddComponent(_soundPlayer);
    }

    public void Play()
    {
        Exception? error = null;
        var started = false;
        lock (_lifecycleLock)
        {
            if (Volatile.Read(ref _disposed) != 0 || _format is null || _soundPlayer is null || _playbackDevice is null)
            {
                return;
            }

            try
            {
                if (!_deviceStarted)
                {
                    _playbackDevice.Start();
                    _deviceStarted = true;
                }
                _soundPlayer.Play();
                started = true;
            }
            catch (Exception ex)
            {
                error = ex;
            }
        }

        if (error is not null)
        {
            RaiseError("SoundFlow Play failed", error);
        }
        else if (started)
        {
            SetState(AudioPlayerState.Playing);
        }
    }

    public void Pause()
    {
        Exception? error = null;
        lock (_lifecycleLock)
        {
            try
            {
                _soundPlayer?.Pause();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        }

        if (error is not null)
        {
            RaiseError("SoundFlow Pause failed", error);
        }
        else
        {
            SetState(AudioPlayerState.Paused);
        }
    }

    public void Stop()
    {
        Exception? error = null;
        lock (_lifecycleLock)
        {
            try
            {
                _soundPlayer?.Stop();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        }

        if (error is not null)
        {
            RaiseError("SoundFlow Stop failed", error);
        }
        else
        {
            SetState(AudioPlayerState.Stopped);
        }
    }

    public Task SwitchDeviceAsync(string? deviceId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        Exception? error = null;
        lock (_lifecycleLock)
        {
            if (Volatile.Read(ref _disposed) != 0 || _engine is null || _playbackDevice is null)
            {
                return Task.CompletedTask;
            }

            try
            {
                _engine.UpdateAudioDevicesInfo();
                var devices = _engine.PlaybackDevices;
                if (devices.Length == 0)
                {
                    return Task.CompletedTask;
                }

                SoundFlow.Structs.DeviceInfo target = default;
                var found = false;

                if (!string.IsNullOrWhiteSpace(deviceId))
                {
                    foreach (var device in devices)
                    {
                        if (string.Equals(device.Name, deviceId, StringComparison.OrdinalIgnoreCase))
                        {
                            target = device;
                            found = true;
                            break;
                        }
                    }
                }
                else
                {
                    foreach (var device in devices)
                    {
                        if (device.IsDefault)
                        {
                            target = device;
                            found = true;
                            break;
                        }
                    }
                }

                if (!found)
                {
                    _logger.LogWarning("SoundFlow playback device \"{DeviceId}\" not found.", deviceId);
                    return Task.CompletedTask;
                }

                var deviceConfig = new MiniAudioDeviceConfig { NoFixedSizedCallback = true };
                _engine.SwitchDevice(_playbackDevice, target, deviceConfig);
                _logger.LogInformation("SoundFlow switched playback device to \"{Name}\".", target.Name);
            }
            catch (Exception ex)
            {
                error = ex;
            }
        }

        if (error is not null)
        {
            RaiseError($"SoundFlow device switch failed: {deviceId}", error);
        }

        return Task.CompletedTask;
    }

    private void DetachAndDisposeSoundPlayer()
    {
        if (_soundPlayer is not null)
        {
            try
            {
                _playbackDevice?.MasterMixer.RemoveComponent(_soundPlayer);
            }
            catch
            {
                // Best-effort detach.
            }

            try
            {
                _soundPlayer.Dispose();
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Ignored error disposing SoundFlow sample provider.");
            }

            _soundPlayer = null;
        }

        if (_provider is not null)
        {
            try
            {
                _provider.Dispose();
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Ignored error disposing SoundFlow sample provider.");
            }

            _provider = null;
        }
    }

    private void RaiseError(string message, Exception? ex, bool setErrorState = false)
    {
        _logger.LogWarning(ex, "{Message}", message);
        if (setErrorState)
        {
            SetState(AudioPlayerState.Error);
        }

        ErrorOccurred?.Invoke(this, new AudioPlayerError(message, ex));
    }

    private void SetState(AudioPlayerState state)
    {
        bool changed;
        lock (_stateLock)
        {
            changed = _state != state;
            _state = state;
        }

        if (changed)
        {
            StateChanged?.Invoke(this, state);
        }
    }

    private void CleanupResources()
    {
        DetachAndDisposeSoundPlayer();

        try
        {
            _playbackDevice?.Dispose();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Ignored error disposing SoundFlow playback device.");
        }

        try
        {
            _engine?.Dispose();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Ignored error disposing SoundFlow engine.");
        }

        _playbackDevice = null;
        _engine = null;
        _deviceStarted = false;
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return ValueTask.CompletedTask;
        }

        lock (_lifecycleLock)
        {
            CleanupResources();
        }
        return ValueTask.CompletedTask;
    }
}
