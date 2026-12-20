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
        get => _isMuted;
        set => _isMuted = value;
    }

    public float Volume
    {
        get => _volume;
        set => _volume = Math.Clamp(value, 0f, 1f);
    }

    public Task InitializeAsync(SendspinAudioFormat format, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(format);
        ct.ThrowIfCancellationRequested();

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
            _playbackDevice.Start();

            SetState(AudioPlayerState.Stopped);
            _logger.LogInformation(
                "SoundFlow initialized: {SampleRate}Hz, {Channels}ch",
                format.SampleRate,
                format.Channels);
        }
        catch (Exception ex)
        {
            RaiseError("SoundFlow initialization failed", ex, setErrorState: true);
            throw;
        }

        return Task.CompletedTask;
    }

    public void SetSampleSource(IAudioSampleSource source)
    {
        _sampleSource = source ?? throw new ArgumentNullException(nameof(source));

        if (_engine is null || _playbackDevice is null || _sfFormat is null)
        {
            return;
        }

        try
        {
            DetachAndDisposeSoundPlayer();

            _provider = new SoundFlowSampleSourceProvider(
                _sampleSource,
                _sfFormat.Value,
                () => Volatile.Read(ref _volume),
                () => Volatile.Read(ref _isMuted));

            _soundPlayer = new SoundPlayer(_engine, _sfFormat.Value, _provider);
            _playbackDevice.MasterMixer.AddComponent(_soundPlayer);
        }
        catch (Exception ex)
        {
            RaiseError("SoundFlow SetSampleSource failed", ex);
        }
    }

    public void Play()
    {
        if (_format is null)
        {
            return;
        }

        try
        {
            _soundPlayer?.Play();
            SetState(AudioPlayerState.Playing);
        }
        catch (Exception ex)
        {
            RaiseError("SoundFlow Play failed", ex);
        }
    }

    public void Pause()
    {
        try
        {
            _soundPlayer?.Pause();
            SetState(AudioPlayerState.Paused);
        }
        catch (Exception ex)
        {
            RaiseError("SoundFlow Pause failed", ex);
        }
    }

    public void Stop()
    {
        try
        {
            _soundPlayer?.Stop();
            SetState(AudioPlayerState.Stopped);
        }
        catch (Exception ex)
        {
            RaiseError("SoundFlow Stop failed", ex);
        }
    }

    public Task SwitchDeviceAsync(string? deviceId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        if (_engine is null || _playbackDevice is null)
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

            _engine.SwitchDevice(_playbackDevice, target, null);
            _logger.LogInformation("SoundFlow switched playback device to \"{Name}\".", target.Name);
        }
        catch (Exception ex)
        {
            RaiseError($"SoundFlow device switch failed: {deviceId}", ex);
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
            catch
            {
                // Best-effort dispose.
            }

            _soundPlayer = null;
        }

        if (_provider is not null)
        {
            try
            {
                _provider.Dispose();
            }
            catch
            {
                // Best-effort dispose.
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

    public ValueTask DisposeAsync()
    {
        DetachAndDisposeSoundPlayer();

        try
        {
            _playbackDevice?.Dispose();
        }
        catch
        {
            // Best-effort dispose.
        }

        try
        {
            _engine?.Dispose();
        }
        catch
        {
            // Best-effort dispose.
        }

        _playbackDevice = null;
        _engine = null;
        return ValueTask.CompletedTask;
    }
}
