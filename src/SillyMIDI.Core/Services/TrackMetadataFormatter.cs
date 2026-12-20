using System.Globalization;
using System.Text.RegularExpressions;
using SillyMIDI.MusicAssistant.Models;

namespace SillyMIDI.Services;

public static partial class TrackMetadataFormatter
{
    private static readonly HashSet<string> LosslessCodecs = new(StringComparer.OrdinalIgnoreCase)
    {
        "FLAC",
        "ALAC",
        "WAV",
        "AIFF",
        "PCM",
        "DSD",
        "APE",
        "WV"
    };

    [GeneratedRegex(@"\b(19|20)\d{2}\b", RegexOptions.CultureInvariant)]
    private static partial Regex YearRegex();

    public static string? ExtractYearText(Track? fullTrack, MediaItem? mediaItem)
    {
        int? year = fullTrack?.Year is > 0 ? fullTrack.Year
            : fullTrack?.Album?.Year is > 0 ? fullTrack.Album.Year
            : mediaItem?.Year is > 0 ? mediaItem.Year
            : mediaItem?.Album?.Year is > 0 ? mediaItem.Album.Year
            : null;

        if (year is > 0)
        {
            return year.Value.ToString(CultureInfo.InvariantCulture);
        }

        var releaseDate = fullTrack?.Metadata?.ReleaseDate ?? mediaItem?.Metadata?.ReleaseDate;
        if (!string.IsNullOrWhiteSpace(releaseDate))
        {
            var match = YearRegex().Match(releaseDate);
            if (match.Success)
            {
                return match.Value;
            }
        }

        return null;
    }

    public static IReadOnlyList<string> ExtractGenres(Track? fullTrack, MediaItem? mediaItem)
    {
        var source = fullTrack?.Metadata?.Genres is { Count: > 0 } fullGenres
            ? fullGenres
            : mediaItem?.Metadata?.Genres;

        if (source is null || source.Count == 0)
        {
            return [];
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>(source.Count);

        foreach (var raw in source)
        {
            var trimmed = raw?.Trim();
            if (!string.IsNullOrEmpty(trimmed) && seen.Add(trimmed))
            {
                result.Add(trimmed);
            }
        }

        return result;
    }

    public static IReadOnlyList<string> BuildQualityTags(QueuedItem? currentItem, Track? fullTrack)
    {
        var format = currentItem?.StreamDetails?.AudioFormat
                     ?? fullTrack?.ProviderMappings?.FirstOrDefault(m => m.AudioFormat is not null)?.AudioFormat
                     ?? currentItem?.MediaItem?.ProviderMappings?.FirstOrDefault(m => m.AudioFormat is not null)?.AudioFormat;

        var tags = new List<string>();
        var isLossless = false;

        if (format is not null)
        {
            var codec = NormalizeCodec(format.CodecType) ?? NormalizeCodec(format.ContentType);
            if (!string.IsNullOrEmpty(codec))
            {
                tags.Add(codec);
                isLossless = LosslessCodecs.Contains(codec);
            }

            if (isLossless)
            {
                if (format.BitDepth is >= 24 || format.SampleRate > 48000)
                {
                    tags.Add("Hi-Res");
                }
                else
                {
                    tags.Add("Lossless");
                }
            }

            if (format.BitDepth is > 0)
            {
                tags.Add($"{format.BitDepth.Value}-bit");
            }

            if (format.SampleRate > 0)
            {
                var khz = format.SampleRate / 1000.0;
                var formattedKhz = Math.Abs(khz - Math.Round(khz)) < 0.05
                    ? Math.Round(khz).ToString("0", CultureInfo.InvariantCulture)
                    : khz.ToString("0.0", CultureInfo.InvariantCulture);
                tags.Add($"{formattedKhz} kHz");
            }

            if (format.BitRate is > 0 && (!isLossless || format.BitDepth is null or <= 0))
            {
                var kbps = format.BitRate.Value >= 10000
                    ? (int)Math.Round(format.BitRate.Value / 1000.0)
                    : format.BitRate.Value;
                if (kbps > 0)
                {
                    tags.Add($"{kbps} kbps");
                }
            }

            if (format.Channels is > 2)
            {
                var channelTag = format.Channels.Value switch
                {
                    6 => "5.1",
                    8 => "7.1",
                    var ch => $"{ch}ch"
                };
                tags.Add(channelTag);
            }
        }

        var isExplicit = fullTrack?.Metadata?.Explicit ?? currentItem?.MediaItem?.Metadata?.Explicit;
        if (isExplicit == true)
        {
            tags.Add("Explicit");
        }

        return tags;
    }

    private static string? NormalizeCodec(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var cleaned = raw.Trim();
        if (cleaned is "?" || cleaned.Equals("unknown", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var slashIndex = cleaned.LastIndexOf('/');
        if (slashIndex >= 0 && slashIndex < cleaned.Length - 1)
        {
            cleaned = cleaned[(slashIndex + 1)..];
        }

        var upper = cleaned.ToUpperInvariant();
        return upper switch
        {
            "MPEG" or "MP3" => "MP3",
            "MP4" or "M4A" or "AAC" => "AAC",
            "X-FLAC" or "FLAC" => "FLAC",
            "X-ALAC" or "ALAC" => "ALAC",
            "X-WAV" or "WAVE" or "WAV" => "WAV",
            "X-AIFF" or "AIFF" => "AIFF",
            "PCM" or "PCM_S16LE" or "PCM_S24LE" or "PCM_S32LE" or "PCM_F32LE" => "PCM",
            "OPUS" => "OPUS",
            "OGG" or "VORBIS" => "OGG",
            "DSF" or "DFF" or "DSD" => "DSD",
            "APE" => "APE",
            "WV" or "WAVPACK" => "WV",
            _ => upper
        };
    }
}
