using Sendspin.SDK.Audio;
using SoundFlow.Enums;
using SoundFlow.Interfaces;
using SoundFlow.Metadata.Models;
using SoundFlow.Structs;

namespace SillyMIDI.Windows.Playback;

public sealed class SoundFlowSampleSourceProvider : ISoundDataProvider, IDisposable
{
    private readonly IAudioSampleSource _source;
    private readonly SoundFlow.Structs.AudioFormat _sfFormat;
    private readonly Func<float> _getVolume;
    private readonly Func<bool> _getMuted;
    private float[] _scratchBuffer = [];
    private int _position;
    private bool _disposed;

    public SoundFlowSampleSourceProvider(
        IAudioSampleSource source,
        SoundFlow.Structs.AudioFormat sfFormat,
        Func<float> getVolume,
        Func<bool> getMuted)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _sfFormat = sfFormat;
        _getVolume = getVolume ?? (() => 1.0f);
        _getMuted = getMuted ?? (() => false);
    }

    public event EventHandler<EventArgs>? EndOfStreamReached;
    public event EventHandler<PositionChangedEventArgs>? PositionChanged;

    public bool CanSeek => false;
    public SoundFormatInfo? FormatInfo => null;
    public bool IsDisposed => _disposed;
    public int Length => -1;
    public int Position => _position;
    public SampleFormat SampleFormat => _sfFormat.Format;

    public int SampleRate
    {
        get => _sfFormat.SampleRate;
        set { /* fixed by stream format */ }
    }

    public int ReadBytes(Span<float> buffer)
    {
        if (_disposed)
        {
            return 0;
        }

        if (buffer.IsEmpty)
        {
            return 0;
        }

        if (_scratchBuffer.Length < buffer.Length)
        {
            _scratchBuffer = new float[buffer.Length];
        }

        var read = _source.Read(_scratchBuffer, 0, buffer.Length);
        if (read > 0)
        {
            // Sendspin.SDK AudioPipeline.SetVolume already applies PerceivedVolumeToAmplitude (^1.5).
            var gain = _getMuted() ? 0f : _getVolume();
            if (gain <= 0f)
            {
                buffer[..read].Clear();
            }
            else if (Math.Abs(gain - 1f) > 0.0001f)
            {
                for (var i = 0; i < read; i++)
                {
                    buffer[i] = _scratchBuffer[i] * gain;
                }
            }
            else
            {
                _scratchBuffer.AsSpan(0, read).CopyTo(buffer);
            }

            _position += read;
            PositionChanged?.Invoke(this, new PositionChangedEventArgs(_position));
        }
        else
        {
            EndOfStreamReached?.Invoke(this, EventArgs.Empty);
        }

        return read;
    }

    public void Seek(int offset) => throw new NotSupportedException();

    public void Dispose()
    {
        _disposed = true;
    }
}
