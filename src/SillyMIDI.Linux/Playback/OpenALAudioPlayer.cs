using Microsoft.Extensions.Logging;
using Sendspin.SDK.Audio;
using Sendspin.SDK.Models;
using Silk.NET.OpenAL;
using SillyMIDI.Playback;

namespace SillyMIDI.Linux.Playback;

/// <summary>
/// OpenAL-based audio player for Linux using Silk.NET.
/// Provides real-time audio playback with ~100ms buffer latency for synchronized streaming.
/// </summary>
public sealed class OpenALAudioPlayer : IAudioPlayer, IAudioDeviceEnumerator
{
    private const int BufferCount = 4;
    private const int BufferSizeMs = 25;

    private readonly ILogger<OpenALAudioPlayer>? _logger;
    private readonly Lock _lock = new();

    private AL? _al;
    private ALContext? _alc;
    private nint _device;
    private nint _context;
    private uint _source;
    private uint[] _buffers = [];
    private readonly uint[] _singleBuffer = new uint[1];

    private AudioFormat? _format;
    private IAudioSampleSource? _sampleSource;
    private Thread? _playbackThread;
    private CancellationTokenSource? _playCts;

    private float[] _floatBuffer = [];
    private byte[] _byteBuffer = [];

    private AudioPlayerState _state = AudioPlayerState.Uninitialized;
    private float _volume = 1.0f;
    private bool _isMuted;
    private bool _isDisposed;

    public OpenALAudioPlayer(ILogger<OpenALAudioPlayer>? logger = null)
    {
        _logger = logger;
    }

    public AudioPlayerState State
    {
        get
        {
            lock (_lock)
            {
                return _state;
            }
        }
        private set
        {
            lock (_lock)
            {
                if (_state == value)
                {
                    return;
                }

                _state = value;
            }

            StateChanged?.Invoke(this, value);
        }
    }

    public AudioFormat? OutputFormat => _format;

    public float Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0f, 1f);
            ApplyVolume();
        }
    }

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            _isMuted = value;
            ApplyVolume();
        }
    }

    public int OutputLatencyMs => BufferCount * BufferSizeMs;

    public event EventHandler<AudioPlayerState>? StateChanged;
    public event EventHandler<AudioPlayerError>? ErrorOccurred;

    public unsafe Task InitializeAsync(AudioFormat format, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ArgumentNullException.ThrowIfNull(format);
        ct.ThrowIfCancellationRequested();

        try
        {
            lock (_lock)
            {
                CleanupOpenAL();
                _format = format;
                _al = AL.GetApi();
                _alc = ALContext.GetApi();

                _device = (nint)_alc.OpenDevice((string?)null);
                if (_device == 0)
                {
                    throw new InvalidOperationException("Failed to open default audio device.");
                }

                _context = (nint)_alc.CreateContext((Device*)_device, null);
                if (_context == 0)
                {
                    _alc.CloseDevice((Device*)_device);
                    _device = 0;
                    throw new InvalidOperationException("Failed to create OpenAL context.");
                }

                _alc.MakeContextCurrent((Context*)_context);

                _source = _al.GenSource();
                _buffers = new uint[BufferCount];
                for (var i = 0; i < BufferCount; i++)
                {
                    _buffers[i] = _al.GenBuffer();
                }

                ApplyVolumeLocked();
            }

            State = AudioPlayerState.Stopped;
            _logger?.LogInformation("OpenAL initialized: {Rate}Hz, {Channels}ch", format.SampleRate, format.Channels);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "OpenAL initialization failed.");
            RaiseError(AudioPlayerErrorCode.DeviceInitializationFailed, "Init failed", ex);
            throw;
        }

        return Task.CompletedTask;
    }

    public void SetSampleSource(IAudioSampleSource source)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ArgumentNullException.ThrowIfNull(source);
        lock (_lock)
        {
            _sampleSource = source;
        }
    }

    public void Play()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        lock (_lock)
        {
            if (_format is null || _al is null || _state == AudioPlayerState.Playing)
            {
                return;
            }

            var al = _al;
            var format = _format;
            var source = _source;
            var buffers = _buffers;

            _playCts?.Cancel();
            _playCts?.Dispose();
            _playCts = new CancellationTokenSource();
            var token = _playCts.Token;
            _playbackThread = new Thread(() => PlaybackLoop(al, format, source, buffers, token))
            {
                Name = "OpenAL-Playback",
                IsBackground = true,
                Priority = ThreadPriority.AboveNormal
            };
            _playbackThread.Start();
            _state = AudioPlayerState.Playing;
        }

        StateChanged?.Invoke(this, AudioPlayerState.Playing);
    }

    public void Pause()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        Thread? thread;
        CancellationTokenSource? cts;
        lock (_lock)
        {
            if (_al is null || _state != AudioPlayerState.Playing)
            {
                return;
            }

            cts = _playCts;
            thread = _playbackThread;
            _playCts = null;
            _playbackThread = null;
        }

        cts?.Cancel();
        var joined = thread is null || thread.Join(1000);
        if (!joined)
        {
            _logger?.LogWarning("OpenAL playback thread did not exit within 1000ms during Pause.");
        }
        cts?.Dispose();

        lock (_lock)
        {
            if (joined && _al is not null)
            {
                // Stop and unqueue so resuming via Play() cleanly refills fresh synced audio
                // instead of re-queuing still-queued OpenAL buffers (AL_INVALID_OPERATION).
                _al.SourceStop(_source);
                UnqueueAllBuffers();
            }
            _state = AudioPlayerState.Paused;
        }

        StateChanged?.Invoke(this, AudioPlayerState.Paused);
    }

    public void Stop()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        Thread? thread;
        CancellationTokenSource? cts;
        lock (_lock)
        {
            if (_al is null)
            {
                return;
            }

            cts = _playCts;
            thread = _playbackThread;
            _playCts = null;
            _playbackThread = null;
        }

        cts?.Cancel();
        var joined = thread is null || thread.Join(1000);
        if (!joined)
        {
            _logger?.LogWarning("OpenAL playback thread did not exit within 1000ms during Stop.");
        }
        cts?.Dispose();

        lock (_lock)
        {
            if (joined && _al is not null)
            {
                _al.SourceStop(_source);
                UnqueueAllBuffers();
            }

            _state = AudioPlayerState.Stopped;
        }

        StateChanged?.Invoke(this, AudioPlayerState.Stopped);
    }

    public unsafe Task SwitchDeviceAsync(string? deviceId, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ct.ThrowIfCancellationRequested();

        if (_format is null)
        {
            return Task.CompletedTask;
        }

        var wasPlaying = State == AudioPlayerState.Playing;
        Stop();

        try
        {
            lock (_lock)
            {
                var alc = _alc ?? ALContext.GetApi();
                var al = _al ?? AL.GetApi();

                // Open the new device and context before destroying the current one so failures stay recoverable.
                var newDevice = (nint)alc.OpenDevice(deviceId);
                if (newDevice == 0)
                {
                    throw new InvalidOperationException($"Failed to open device: {deviceId ?? "default"}");
                }

                var newContext = (nint)alc.CreateContext((Device*)newDevice, null);
                if (newContext == 0)
                {
                    alc.CloseDevice((Device*)newDevice);
                    throw new InvalidOperationException($"Failed to create OpenAL context for device: {deviceId ?? "default"}");
                }

                CleanupOpenAL();

                _al = al;
                _alc = alc;
                _device = newDevice;
                _context = newContext;
                _alc.MakeContextCurrent((Context*)_context);

                _source = _al.GenSource();
                _buffers = new uint[BufferCount];
                for (var i = 0; i < BufferCount; i++)
                {
                    _buffers[i] = _al.GenBuffer();
                }

                ApplyVolumeLocked();
            }

            _logger?.LogInformation("OpenAL switched to device: {Device}", deviceId ?? "default");
        }
        catch (Exception ex)
        {
            RaiseError(AudioPlayerErrorCode.DeviceNotFound, $"Switch failed: {deviceId}", ex);
            throw;
        }

        if (wasPlaying)
        {
            Play();
        }

        return Task.CompletedTask;
    }

    public static IReadOnlyList<AudioDeviceInfo> EnumerateOutputDevices(ILogger? logger = null)
    {
        try
        {
            using var alc = ALContext.GetApi();
            return EnumerateWithContext(alc, activeDevice: 0, logger);
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "Failed to initialize OpenAL context for device enumeration.");
            return [];
        }
    }

    public IReadOnlyList<AudioDeviceInfo> GetDevices() =>
        _alc is null ? [] : EnumerateWithContext(_alc, _device, _logger);

    private static unsafe IReadOnlyList<AudioDeviceInfo> EnumerateWithContext(ALContext alc, nint activeDevice, ILogger? logger)
    {
        var devices = new List<AudioDeviceInfo>();
        try
        {
            var defaultName = activeDevice != 0
                ? alc.GetContextProperty((Device*)activeDevice, GetContextString.DeviceSpecifier)
                : null;

            // Query raw alcGetString via delegate pointer so Silk.NET doesn't truncate at the first null byte.
            const int DefaultAllDevicesSpecifier = 0x1012;
            const int AllDevicesSpecifier = 0x1013;
            var procAddr = alc.GetProcAddress((Device*)null, "alcGetString");
            if (procAddr is not null)
            {
                var alcGetString = (delegate* unmanaged[Cdecl]<Device*, int, byte*>)procAddr;

                if (string.IsNullOrEmpty(defaultName))
                {
                    var defPtr = alcGetString((Device*)null, DefaultAllDevicesSpecifier);
                    if (defPtr is not null && *defPtr != 0)
                    {
                        var defLen = 0;
                        while (defPtr[defLen] != 0)
                        {
                            defLen++;
                        }
                        defaultName = System.Text.Encoding.UTF8.GetString(defPtr, defLen);
                    }
                }

                var p = alcGetString((Device*)null, AllDevicesSpecifier);
                if (p is not null)
                {
                    while (*p != 0)
                    {
                        var len = 0;
                        while (p[len] != 0)
                        {
                            len++;
                        }

                        var name = System.Text.Encoding.UTF8.GetString(p, len);
                        devices.Add(new AudioDeviceInfo
                        {
                            Id = name,
                            Name = name,
                            IsDefault = string.Equals(name, defaultName, StringComparison.Ordinal)
                        });
                        p += len + 1;
                    }
                }
            }

            if (devices.Count == 0 && !string.IsNullOrEmpty(defaultName))
            {
                devices.Add(new AudioDeviceInfo { Id = defaultName, Name = defaultName, IsDefault = true });
            }
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "Failed to enumerate OpenAL devices.");
        }

        return devices;
    }

    public AudioDeviceInfo? GetDefaultDevice()
    {
        var devices = GetDevices();
        return devices.FirstOrDefault(d => d.IsDefault) ?? devices.FirstOrDefault();
    }

    private void PlaybackLoop(AL al, AudioFormat format, uint source, uint[] buffers, CancellationToken ct)
    {
        var samplesPerBuffer = format.SampleRate * BufferSizeMs / 1000 * format.Channels;
        var bytesPerBuffer = samplesPerBuffer * 2;

        if (_floatBuffer.Length != samplesPerBuffer)
        {
            _floatBuffer = new float[samplesPerBuffer];
        }

        if (_byteBuffer.Length != bytesPerBuffer)
        {
            _byteBuffer = new byte[bytesPerBuffer];
        }

        try
        {
            foreach (var buf in buffers)
            {
                if (ct.IsCancellationRequested)
                {
                    return;
                }

                FillAndQueueBuffer(buf, _floatBuffer, _byteBuffer);
            }

            al.SourcePlay(source);

            while (!ct.IsCancellationRequested)
            {
                al.GetSourceProperty(source, GetSourceInteger.BuffersProcessed, out var processed);
                var hadProcessed = processed > 0;

                while (processed-- > 0 && !ct.IsCancellationRequested)
                {
                    al.SourceUnqueueBuffers(source, _singleBuffer);
                    FillAndQueueBuffer(_singleBuffer[0], _floatBuffer, _byteBuffer);
                }

                al.GetSourceProperty(source, GetSourceInteger.SourceState, out var state);
                if ((SourceState)state == SourceState.Stopped && !ct.IsCancellationRequested)
                {
                    al.GetSourceProperty(source, GetSourceInteger.BuffersQueued, out var queued);
                    if (queued > 0)
                    {
                        al.SourcePlay(source);
                    }
                }

                if (!hadProcessed)
                {
                    Thread.Sleep(10);
                }
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger?.LogError(ex, "OpenAL playback error.");
            RaiseError(AudioPlayerErrorCode.Unknown, "Playback error", ex);
        }
    }

    private void FillAndQueueBuffer(uint buffer, float[] floatData, byte[] byteData)
    {
        if (_al is null || _format is null)
        {
            return;
        }

        var source = Volatile.Read(ref _sampleSource);

        var samplesRead = source?.Read(floatData, 0, floatData.Length) ?? 0;
        if (samplesRead == 0)
        {
            Array.Clear(byteData);
        }
        else
        {
            ConvertFloatToInt16(floatData, byteData, Math.Min(samplesRead, byteData.Length / 2));
        }

        var alFormat = _format.Channels == 2 ? BufferFormat.Stereo16 : BufferFormat.Mono16;
        _al.BufferData(buffer, alFormat, byteData, _format.SampleRate);
        _singleBuffer[0] = buffer;
        _al.SourceQueueBuffers(_source, _singleBuffer);
    }

    private static void ConvertFloatToInt16(float[] source, byte[] dest, int sampleCount)
    {
        for (var i = 0; i < sampleCount; i++)
        {
            var clamped = Math.Clamp(source[i], -1.0f, 1.0f);
            var sample = (short)(clamped * 32767.0f);
            dest[i * 2] = (byte)(sample & 0xFF);
            dest[i * 2 + 1] = (byte)((sample >> 8) & 0xFF);
        }

        if (sampleCount * 2 < dest.Length)
        {
            Array.Clear(dest, sampleCount * 2, dest.Length - sampleCount * 2);
        }
    }

    private void UnqueueAllBuffers()
    {
        if (_al is null)
        {
            return;
        }

        _al.GetSourceProperty(_source, GetSourceInteger.BuffersQueued, out var queued);
        while (queued-- > 0)
        {
            try
            {
                _al.SourceUnqueueBuffers(_source, _singleBuffer);
            }
            catch
            {
                break;
            }
        }
    }

    private void ApplyVolume()
    {
        lock (_lock)
        {
            ApplyVolumeLocked();
        }
    }

    private void ApplyVolumeLocked()
    {
        if (_al is null || _source == 0)
        {
            return;
        }

        // Sendspin.SDK AudioPipeline.SetVolume already applies PerceivedVolumeToAmplitude (^1.5).
        _al.SetSourceProperty(_source, SourceFloat.Gain, _isMuted ? 0f : _volume);
    }

    private unsafe void CleanupOpenAL()
    {
        if (_al is not null)
        {
            foreach (var buf in _buffers)
            {
                try
                {
                    _al.DeleteBuffer(buf);
                }
                catch
                {
                    // Best-effort cleanup.
                }
            }

            _buffers = [];
            if (_source != 0)
            {
                try
                {
                    _al.DeleteSource(_source);
                }
                catch
                {
                    // Best-effort cleanup.
                }

                _source = 0;
            }
        }

        if (_alc is not null)
        {
            if (_context != 0)
            {
                try
                {
                    _alc.MakeContextCurrent(null);
                    _alc.DestroyContext((Context*)_context);
                }
                catch
                {
                    // Best-effort cleanup.
                }

                _context = 0;
            }

            if (_device != 0)
            {
                try
                {
                    _alc.CloseDevice((Device*)_device);
                }
                catch
                {
                    // Best-effort cleanup.
                }

                _device = 0;
            }
        }

        _al?.Dispose();
        _alc?.Dispose();
        _al = null;
        _alc = null;
    }

    private void RaiseError(AudioPlayerErrorCode code, string msg, Exception? ex)
    {
        if (code is AudioPlayerErrorCode.DeviceInitializationFailed or AudioPlayerErrorCode.DeviceLost or AudioPlayerErrorCode.DeviceNotFound)
        {
            State = AudioPlayerState.Error;
        }

        ErrorOccurred?.Invoke(this, new AudioPlayerError($"[{code}] {msg}", ex));
    }

    public ValueTask DisposeAsync()
    {
        Thread? thread;
        CancellationTokenSource? cts;
        lock (_lock)
        {
            if (_isDisposed)
            {
                return ValueTask.CompletedTask;
            }

            _isDisposed = true;
            cts = _playCts;
            thread = _playbackThread;
            _playCts = null;
            _playbackThread = null;
        }

        cts?.Cancel();
        var joined = true;
        try
        {
            if (thread is not null && !thread.Join(1000))
            {
                joined = false;
                _logger?.LogWarning("OpenAL playback thread did not exit within 1000ms.");
            }
        }
        catch
        {
            // Best-effort join.
        }

        cts?.Dispose();

        if (!joined)
        {
            _logger?.LogWarning("Skipping OpenAL cleanup because playback thread is still running.");
            return ValueTask.CompletedTask;
        }

        lock (_lock)
        {
            CleanupOpenAL();
        }

        return ValueTask.CompletedTask;
    }
}
