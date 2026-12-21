using Sendspin.SDK.Models;

namespace SillyMIDI.Playback;

/// <summary>
/// Builds prioritized audio format lists based on device capabilities for Sendspin protocol negotiation.
/// </summary>
public static class AudioFormatBuilder
{
    public static List<AudioFormat> BuildFormats(
        AudioDeviceCapabilities capabilities,
        string preferredCodec = "flac")
    {
        ArgumentNullException.ThrowIfNull(capabilities);

        var formats = new List<AudioFormat>();
        var sampleRate = capabilities.NativeSampleRate;
        var bitDepth = capabilities.NativeBitDepth;
        var flacBitDepth = Math.Min(bitDepth, 24);
        var channels = capabilities.Channels;

        if (string.Equals(preferredCodec, "flac", StringComparison.OrdinalIgnoreCase))
        {
            formats.Add(new AudioFormat
            {
                Codec = "flac",
                SampleRate = sampleRate,
                Channels = channels,
                BitDepth = flacBitDepth
            });

            formats.Add(new AudioFormat
            {
                Codec = "opus",
                SampleRate = Math.Min(sampleRate, 48000),
                Channels = channels,
                Bitrate = 256
            });
        }
        else
        {
            formats.Add(new AudioFormat
            {
                Codec = "opus",
                SampleRate = Math.Min(sampleRate, 48000),
                Channels = channels,
                Bitrate = 256
            });

            formats.Add(new AudioFormat
            {
                Codec = "flac",
                SampleRate = sampleRate,
                Channels = channels,
                BitDepth = flacBitDepth
            });
        }

        formats.Add(new AudioFormat
        {
            Codec = "pcm",
            SampleRate = sampleRate,
            Channels = channels,
            BitDepth = bitDepth
        });

        if (sampleRate != 48000 || bitDepth != 16)
        {
            formats.Add(new AudioFormat
            {
                Codec = "flac",
                SampleRate = 48000,
                Channels = channels,
                BitDepth = 16
            });

            formats.Add(new AudioFormat
            {
                Codec = "pcm",
                SampleRate = 48000,
                Channels = channels,
                BitDepth = 16
            });
        }

        return formats;
    }

    public static string GetCodecOrderDisplay(IEnumerable<AudioFormat> formats)
    {
        var codecs = formats
            .Select(f => f.Codec.ToUpperInvariant())
            .Distinct();
        return string.Join(" → ", codecs);
    }

    public static string GetFormatsDisplay(IEnumerable<AudioFormat> formats)
    {
        var resolutions = formats
            .Select(f => $"{f.SampleRate / 1000.0:0.#}kHz/{f.BitDepth ?? 16}-bit")
            .Distinct();
        return string.Join(", ", resolutions);
    }
}

/// <summary>
/// Audio capabilities reported by a platform playback backend.
/// </summary>
public sealed record AudioDeviceCapabilities
{
    public int NativeSampleRate { get; init; } = 48000;
    public int NativeBitDepth { get; init; } = 16;
    public int Channels { get; init; } = 2;

    public bool IsHighResolution => NativeSampleRate > 48000 || NativeBitDepth > 16;

    public string ToDisplayString()
    {
        var hiRes = IsHighResolution ? " Hi-Res" : string.Empty;
        return $"{NativeSampleRate / 1000.0:0.#}kHz/{NativeBitDepth}-bit{hiRes}";
    }
}
