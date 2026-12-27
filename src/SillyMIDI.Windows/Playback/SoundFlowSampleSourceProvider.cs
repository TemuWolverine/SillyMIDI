using System.Numerics;
using Sendspin.SDK.Audio;
using SoundFlow.Enums;
using SoundFlow.Interfaces;
using SoundFlow.Metadata.Models;
using SoundFlow.Structs;

namespace SillyMIDI.Windows.Playback;

public sealed class SoundFlowSampleSourceProvider : ISoundDataProvider, IDisposable
{
    private const int InitialScratchBufferSize = 8192;

    private readonly IAudioSampleSource _source;
    private readonly SoundFlow.Structs.AudioFormat _sfFormat;
    private readonly Func<float> _getVolume;
    private readonly Func<bool> _getMuted;
    private float[] _scratchBuffer = new float[InitialScratchBufferSize];
    private long _totalSamples;
    private volatile bool _disposed;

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

    // Live streaming source never ends; satisfy ISoundDataProvider without raising CS0067.
    public event EventHandler<EventArgs>? EndOfStreamReached { add { } remove { } }
    public event EventHandler<PositionChangedEventArgs>? PositionChanged;

    public bool CanSeek => false;
    public SoundFormatInfo? FormatInfo => null;
    public bool IsDisposed => _disposed;
    public int Length => -1;
    public int Position => (int)(Volatile.Read(ref _totalSamples) & int.MaxValue);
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
                var i = 0;
                if (Vector.IsHardwareAccelerated && read >= Vector<float>.Count)
                {
                    var gainVec = new Vector<float>(gain);
                    var simdEnd = read - (read % Vector<float>.Count);
                    for (; i < simdEnd; i += Vector<float>.Count)
                    {
                        (new Vector<float>(_scratchBuffer, i) * gainVec).CopyTo(buffer.Slice(i, Vector<float>.Count));
                    }
                }

                for (; i < read; i++)
                {
                    buffer[i] = _scratchBuffer[i] * gain;
                }
            }
            else
            {
                _scratchBuffer.AsSpan(0, read).CopyTo(buffer);
            }

            Interlocked.Add(ref _totalSamples, read);
            if (PositionChanged is { } handler)
            {
                handler(this, new PositionChangedEventArgs(Position));
            }
            return read;
        }

        // Live streaming source: output silence on transient underrun rather than ending the stream.
        buffer.Clear();
        return buffer.Length;
    }

    public void Seek(int offset) => throw new NotSupportedException();

    public void Dispose()
    {
        _disposed = true;
    }
}
