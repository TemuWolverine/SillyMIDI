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
        foreach (var rawLine in lrcText.AsSpan().EnumerateLines())
        {
            if (rawLine.IndexOf("offset:", StringComparison.OrdinalIgnoreCase) < 0)
            {
                continue;
            }

            var lineText = rawLine.ToString();
            var offsetMatch = OffsetRegex().Match(lineText);
            if (offsetMatch.Success && int.TryParse(offsetMatch.Groups[1].ValueSpan, out var offsetMs))
            {
                offset = TimeSpan.FromMilliseconds(offsetMs);
                break;
            }
        }

        var result = new List<LyricLine>();

        foreach (var rawLine in lrcText.AsSpan().EnumerateLines())
        {
            var trimmedSpan = rawLine.Trim();
            if (trimmedSpan.Length == 0 ||
                !TimestampRegex().IsMatch(trimmedSpan) ||
                MetadataTagRegex().IsMatch(trimmedSpan))
            {
                continue;
            }

            var trimmed = trimmedSpan.ToString();
            var matches = TimestampRegex().Matches(trimmed);
            if (matches.Count == 0)
            {
                continue;
            }

            string lyricText;
            var firstMatch = matches[0];
            if (matches.Count == 1)
            {
                lyricText = string.Concat(trimmed.AsSpan(0, firstMatch.Index), trimmed.AsSpan(firstMatch.Index + firstMatch.Length)).Trim();
            }
            else
            {
                var sb = new System.Text.StringBuilder(trimmed.Length);
                var pos = 0;
                foreach (Match match in matches)
                {
                    if (match.Index > pos)
                    {
                        sb.Append(trimmed, pos, match.Index - pos);
                    }

                    pos = match.Index + match.Length;
                }

                if (pos < trimmed.Length)
                {
                    sb.Append(trimmed, pos, trimmed.Length - pos);
                }

                lyricText = sb.ToString().Trim();
            }

            if (lyricText.Contains('<'))
            {
                lyricText = EnhancedWordTagRegex().Replace(lyricText, string.Empty).Trim();
            }

            foreach (Match match in matches)
            {
                if (!int.TryParse(match.Groups[1].ValueSpan, out var minutes) ||
                    !int.TryParse(match.Groups[2].ValueSpan, out var seconds))
                {
                    continue;
                }

                var milliseconds = 0;
                if (match.Groups[3].Success)
                {
                    var frac = match.Groups[3].ValueSpan;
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

        var lines = new List<string>();
        foreach (var rawLine in plainText.AsSpan().EnumerateLines())
        {
            lines.Add(rawLine.TrimEnd().ToString());
        }

        var start = 0;
        var end = lines.Count - 1;
        while (start <= end && lines[start].Length == 0)
        {
            start++;
        }

        while (end >= start && lines[end].Length == 0)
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
            result.Add(new LyricLine(null, lines[i]));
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
