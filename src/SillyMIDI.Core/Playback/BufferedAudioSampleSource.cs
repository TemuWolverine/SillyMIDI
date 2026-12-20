using Sendspin.SDK.Audio;
using Sendspin.SDK.Models;

namespace SillyMIDI.Playback;

/// <summary>
/// Bridges <see cref="ITimedAudioBuffer"/> to <see cref="IAudioSampleSource"/>,
/// supplying the current local time and silence-filling underruns.
/// </summary>
public sealed class BufferedAudioSampleSource : IAudioSampleSource
{
    private readonly ITimedAudioBuffer _buffer;
    private readonly Func<long> _getCurrentTimeMicroseconds;

    public BufferedAudioSampleSource(
        ITimedAudioBuffer buffer,
        Func<long> getCurrentTimeMicroseconds)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(getCurrentTimeMicroseconds);

        _buffer = buffer;
        _getCurrentTimeMicroseconds = getCurrentTimeMicroseconds;
    }

    public AudioFormat Format => _buffer.Format;

    public ITimedAudioBuffer Buffer => _buffer;

    public int Read(float[] buffer, int offset, int count)
    {
        var currentTime = _getCurrentTimeMicroseconds();
        var span = buffer.AsSpan(offset, count);
        var read = _buffer.Read(span, currentTime);

        if (read < count)
        {
            buffer.AsSpan(offset + read, count - read).Fill(0f);
        }

        return count;
    }
}
