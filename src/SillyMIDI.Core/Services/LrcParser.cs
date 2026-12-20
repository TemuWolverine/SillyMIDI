using System.Text.RegularExpressions;

namespace SillyMIDI.Services;

public static partial class LrcParser
{
    [GeneratedRegex(@"\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]", RegexOptions.CultureInvariant)]
    private static partial Regex TimestampRegex();

    [GeneratedRegex(@"\[offset:\s*([+-]?\d+)\s*\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OffsetRegex();

    [GeneratedRegex(@"^\[[a-zA-Z]+:.*\]$", RegexOptions.CultureInvariant)]
    private static partial Regex MetadataTagRegex();

    [GeneratedRegex(@"<\d{1,3}:\d{1,2}(?:[.:]\d{1,3})?>", RegexOptions.CultureInvariant)]
    private static partial Regex EnhancedWordTagRegex();

    public static bool HasTimestamps(string? text)
        => !string.IsNullOrWhiteSpace(text) && TimestampRegex().IsMatch(text);

    public static IReadOnlyList<LyricLine> ParseLrc(string? lrcText)
    {
        if (string.IsNullOrWhiteSpace(lrcText))
        {
            return [];
        }

        var offset = TimeSpan.Zero;
        var lines = lrcText.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n');

        foreach (var rawLine in lines)
        {
            var offsetMatch = OffsetRegex().Match(rawLine);
            if (offsetMatch.Success && int.TryParse(offsetMatch.Groups[1].Value, out var offsetMs))
            {
                offset = TimeSpan.FromMilliseconds(offsetMs);
                break;
            }
        }

        var result = new List<LyricLine>();

        foreach (var rawLine in lines)
        {
            var trimmed = rawLine.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            var matches = TimestampRegex().Matches(trimmed);
            if (matches.Count == 0)
            {
                continue;
            }

            if (MetadataTagRegex().IsMatch(trimmed))
            {
                continue;
            }

            var lyricText = TimestampRegex().Replace(trimmed, string.Empty);
            lyricText = EnhancedWordTagRegex().Replace(lyricText, string.Empty).Trim();

            foreach (Match match in matches)
            {
                if (!int.TryParse(match.Groups[1].Value, out var minutes) ||
                    !int.TryParse(match.Groups[2].Value, out var seconds))
                {
                    continue;
                }

                var milliseconds = 0;
                if (match.Groups[3].Success)
                {
                    var frac = match.Groups[3].Value;
                    if (int.TryParse(frac, out var parsedFrac))
                    {
                        milliseconds = frac.Length switch
                        {
                            1 => parsedFrac * 100,
                            2 => parsedFrac * 10,
                            _ => parsedFrac
                        };
                    }
                }

                var timestamp = new TimeSpan(0, 0, minutes, seconds, milliseconds) + offset;
                if (timestamp < TimeSpan.Zero)
                {
                    timestamp = TimeSpan.Zero;
                }

                result.Add(new LyricLine(timestamp, lyricText));
            }
        }

        result.Sort(static (a, b) => Nullable.Compare(a.Timestamp, b.Timestamp));
        return result;
    }

    public static IReadOnlyList<LyricLine> ParsePlainLyrics(string? plainText)
    {
        if (string.IsNullOrWhiteSpace(plainText))
        {
            return [];
        }

        var rawLines = plainText.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n');

        var start = 0;
        var end = rawLines.Length - 1;
        while (start <= end && string.IsNullOrWhiteSpace(rawLines[start]))
        {
            start++;
        }

        while (end >= start && string.IsNullOrWhiteSpace(rawLines[end]))
        {
            end--;
        }

        if (start > end)
        {
            return [];
        }

        var result = new List<LyricLine>(end - start + 1);
        for (var i = start; i <= end; i++)
        {
            result.Add(new LyricLine(null, rawLines[i].TrimEnd()));
        }

        return result;
    }

    public static int FindActiveLineIndex(IReadOnlyList<LyricLine> lines, TimeSpan elapsed)
    {
        if (lines.Count == 0)
        {
            return -1;
        }

        if (lines[0].Timestamp.HasValue && lines[^1].Timestamp.HasValue)
        {
            var lo = 0;
            var hi = lines.Count - 1;
            var binaryActiveIndex = -1;
            var validForBinarySearch = true;

            while (lo <= hi)
            {
                var mid = lo + ((hi - lo) >> 1);
                if (lines[mid].Timestamp is not { } ts)
                {
                    validForBinarySearch = false;
                    break;
                }

                if (ts <= elapsed)
                {
                    binaryActiveIndex = mid;
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            if (validForBinarySearch)
            {
                return binaryActiveIndex;
            }
        }

        var activeIndex = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Timestamp is not { } ts)
            {
                continue;
            }

            if (ts <= elapsed)
            {
                activeIndex = i;
            }
            else
            {
                break;
            }
        }

        return activeIndex;
    }
}
