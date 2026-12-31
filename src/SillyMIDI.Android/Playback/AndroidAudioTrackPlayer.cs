using global::Android.Media;
using Microsoft.Extensions.Logging;
using Sendspin.SDK.Audio;
using SendspinAudioFormat = Sendspin.SDK.Models.AudioFormat;

namespace SillyMIDI.Android.Playback;

/// <summary>
/// Native Android <see cref="AudioTrack"/> implementation of <see cref="IAudioPlayer"/> (API 24+).
/// </summary>
public sealed class AndroidAudioTrackPlayer : IAudioPlayer
{
    private const int ChunkMs = 25;
    private const int TargetBufferMs = 100;

    private readonly ILogger<AndroidAudioTrackPlayer>? _logger;
    private readonly Lock _lock = new();

    private AudioTrack? _audioTrack;
    private SendspinAudioFormat? _format;
    private IAudioSampleSource? _sampleSource;
    private Thread? _playbackThread;
    private CancellationTokenSource? _playCts;
    private AudioPlayerState _state = AudioPlayerState.Uninitialized;
    private float _volume = 1.0f;
    private bool _isMuted;
    private bool _isDisposed;

    public AndroidAudioTrackPlayer(ILogger<AndroidAudioTrackPlayer>? logger = null)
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
            bool changed;
            lock (_lock)
            {
                changed = _state != value;
                _state = value;
            }

            if (changed)
            {
                StateChanged?.Invoke(this, value);
            }
        }
    }

    public SendspinAudioFormat? OutputFormat => _format;
    public int OutputLatencyMs { get; private set; } = TargetBufferMs;

    public float Volume
    {
        get
        {
            lock (_lock)
            {
                return _volume;
            }
        }
        set
        {
            lock (_lock)
            {
                _volume = Math.Clamp(value, 0f, 1f);
                ApplyVolumeLocked();
            }
        }
    }

    public bool IsMuted
    {
        get
        {
            lock (_lock)
            {
                return _isMuted;
            }
        }
        set
        {
            lock (_lock)
            {
                _isMuted = value;
                ApplyVolumeLocked();
            }
        }
    }

    public event EventHandler<AudioPlayerState>? StateChanged;
    public event EventHandler<AudioPlayerError>? ErrorOccurred;

    public Task InitializeAsync(SendspinAudioFormat format, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ArgumentNullException.ThrowIfNull(format);
        ct.ThrowIfCancellationRequested();

        try
        {
            StopPlaybackThread();
            lock (_lock)
            {
                ReleaseAudioTrack();
            }

            if (format.Channels is not (1 or 2))
            {
                throw new NotSupportedException($"Android AudioTrack player only supports mono or stereo audio, got {format.Channels} channels.");
            }

            _format = format;
            var channelMask = format.Channels == 1 ? ChannelOut.Mono : ChannelOut.Stereo;
            var frameBytes = format.Channels * sizeof(float);
            var minBufferBytes = AudioTrack.GetMinBufferSize(format.SampleRate, channelMask, Encoding.PcmFloat);
            if (minBufferBytes <= 0)
            {
                throw new InvalidOperationException(
                    $"AudioTrack.GetMinBufferSize failed for {format.SampleRate}Hz/{format.Channels}ch (result={minBufferBytes}).");
            }

            var targetBytes = format.SampleRate * TargetBufferMs / 1000 * frameBytes;
            var bufferBytes = Math.Max(minBufferBytes, targetBytes);
            bufferBytes -= bufferBytes % frameBytes;
            if (bufferBytes <= 0)
            {
                bufferBytes = minBufferBytes;
            }

            using var attributesBuilder = new AudioAttributes.Builder()!;
            attributesBuilder
                .SetUsage(AudioUsageKind.Media)!
                .SetContentType(AudioContentType.Music);
            using var attributes = attributesBuilder.Build()!;

            using var formatBuilder = new global::Android.Media.AudioFormat.Builder()!;
            formatBuilder
                .SetEncoding(Encoding.PcmFloat)!
                .SetSampleRate(format.SampleRate)!
                .SetChannelMask(channelMask);
            using var androidFormat = formatBuilder.Build()!;

            using var builder = new AudioTrack.Builder()!;
            builder
                .SetAudioAttributes(attributes)!
                .SetAudioFormat(androidFormat)!
                .SetTransferMode(AudioTrackMode.Stream)!
                .SetBufferSizeInBytes(bufferBytes);

            if (OperatingSystem.IsAndroidVersionAtLeast(26))
            {
                builder.SetPerformanceMode(AudioTrackPerformanceMode.LowLatency);
            }

            _audioTrack = builder.Build();
            OutputLatencyMs = Math.Max(20, (int)Math.Round(bufferBytes / (double)(format.SampleRate * frameBytes) * 1000.0));
            ApplyVolumeLocked();

            State = AudioPlayerState.Stopped;
            _logger?.LogInformation(
                "Android AudioTrack initialized: {SampleRate}Hz, {Channels}ch, buffer={BufferBytes}B (~{LatencyMs}ms).",
                format.SampleRate,
                format.Channels,
                bufferBytes,
                OutputLatencyMs);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Android AudioTrack initialization failed.");
            State = AudioPlayerState.Error;
            ErrorOccurred?.Invoke(this, new AudioPlayerError($"AudioTrack init failed: {ex.Message}", ex));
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
        if (_format is null || _audioTrack is null)
        {
            return;
        }

        lock (_lock)
        {
            if (_state == AudioPlayerState.Playing)
            {
                return;
            }

            _audioTrack.Play();
            _playCts?.Cancel();
            _playCts?.Dispose();
            _playCts = new CancellationTokenSource();
            var token = _playCts.Token;
            _playbackThread = new Thread(() => PlaybackLoop(token))
            {
                Name = "AndroidAudioTrack-Playback",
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

        lock (_lock)
        {
            if (_audioTrack is null || _state != AudioPlayerState.Playing)
            {
                return;
            }

            // Pause native AudioTrack first so any blocking Write() unblocks immediately.
            try
            {
                _audioTrack.Pause();
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Ignored error pausing Android AudioTrack.");
            }
        }

        StopPlaybackThread();

        lock (_lock)
        {
            _state = AudioPlayerState.Paused;
        }

        StateChanged?.Invoke(this, AudioPlayerState.Paused);
    }

    public void Stop()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        lock (_lock)
        {
            if (_audioTrack is not null)
            {
                // Stop native AudioTrack first so any blocking Write() unblocks immediately.
                try
                {
                    _audioTrack.Stop();
                    _audioTrack.Flush();
                }
                catch (Exception ex)
                {
                    _logger?.LogDebug(ex, "Ignored error stopping Android AudioTrack.");
                }
            }
        }

        StopPlaybackThread();

        lock (_lock)
        {
            _state = AudioPlayerState.Stopped;
        }

        StateChanged?.Invoke(this, AudioPlayerState.Stopped);
    }

    public Task SwitchDeviceAsync(string? deviceId, CancellationToken ct = default)
    {
        // Android routes audio through the system AudioManager.
        return Task.CompletedTask;
    }

    private void PlaybackLoop(CancellationToken ct)
    {
        var format = _format;
        var track = _audioTrack;
        if (format is null || track is null)
        {
            return;
        }

        var samplesPerChunk = Math.Max(1, format.SampleRate * ChunkMs / 1000 * format.Channels);
        var floatBuffer = new float[samplesPerChunk];

        try
        {
            global::Android.OS.Process.SetThreadPriority(global::Android.OS.ThreadPriority.UrgentAudio);

            while (!ct.IsCancellationRequested)
            {
                var source = Volatile.Read(ref _sampleSource);

                var read = source?.Read(floatBuffer, 0, floatBuffer.Length) ?? 0;
                if (read < floatBuffer.Length)
                {
                    Array.Clear(floatBuffer, read, floatBuffer.Length - read);
                }

                var offset = 0;
                while (offset < floatBuffer.Length && !ct.IsCancellationRequested)
                {
                    var written = track.Write(floatBuffer, offset, floatBuffer.Length - offset, WriteMode.Blocking);
                    if (written < 0)
                    {
                        _logger?.LogWarning("Android AudioTrack.Write returned error code {Code}.", written);
                        if (!ct.IsCancellationRequested)
                        {
                            State = AudioPlayerState.Error;
                            ErrorOccurred?.Invoke(this, new AudioPlayerError($"AudioTrack write failed with code {written}."));
                        }
                        return;
                    }

                    if (written == 0)
                    {
                        break;
                    }

                    offset += written;
                }
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger?.LogError(ex, "Android AudioTrack playback error.");
            State = AudioPlayerState.Error;
            ErrorOccurred?.Invoke(this, new AudioPlayerError($"AudioTrack playback error: {ex.Message}", ex));
        }
    }

    private bool StopPlaybackThread()
    {
        Thread? thread;
        CancellationTokenSource? cts;
        lock (_lock)
        {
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
                _logger?.LogWarning("Android AudioTrack playback thread did not exit within 1000ms.");
            }
        }
        catch
        {
            // Best-effort join.
        }

        cts?.Dispose();
        return joined;
    }

    private void ApplyVolumeLocked()
    {
        var track = _audioTrack;
        if (track is null)
        {
            return;
        }

        // Sendspin.SDK AudioPipeline.SetVolume already applies PerceivedVolumeToAmplitude (^1.5).
        track.SetVolume(_isMuted ? 0f : _volume);
    }

    private void ReleaseAudioTrack()
    {
        if (_audioTrack is null)
        {
            return;
        }

        try
        {
            _audioTrack.Stop();
            _audioTrack.Flush();
        }
        catch
        {
            // Best-effort stop.
        }

        try
        {
            _audioTrack.Release();
            _audioTrack.Dispose();
        }
        catch
        {
            // Best-effort dispose.
        }

        _audioTrack = null;
    }

    public ValueTask DisposeAsync()
    {
        lock (_lock)
        {
            if (_isDisposed)
            {
                return ValueTask.CompletedTask;
            }

            _isDisposed = true;

            // Stop native AudioTrack first so any blocking Write() unblocks immediately.
            if (_audioTrack is not null)
            {
                try
                {
                    _audioTrack.Stop();
                    _audioTrack.Flush();
                }
                catch (Exception ex)
                {
                    _logger?.LogDebug(ex, "Ignored error stopping Android AudioTrack during dispose.");
                }
            }
        }

        var joined = StopPlaybackThread();
        if (!joined)
        {
            _logger?.LogWarning("Skipping AudioTrack release because playback thread is still running.");
            return ValueTask.CompletedTask;
        }

        lock (_lock)
        {
            ReleaseAudioTrack();
        }

        return ValueTask.CompletedTask;
    }
}
