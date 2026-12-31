using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

/// <summary>
/// Pure helper for updating <see cref="LyricLineViewModel.IsActive"/> and <see cref="LyricLineViewModel.IsPast"/>
/// incrementally as playback time advances or seeks.
/// </summary>
internal static class LyricsHighlighter
{
    public static int UpdateHighlight(
        IReadOnlyList<LyricLine> parsedLines,
        IReadOnlyList<LyricLineViewModel> lineVms,
        int previousIndex,
        double elapsedSeconds,
        double offsetSeconds)
    {
        if (parsedLines.Count == 0 || lineVms.Count != parsedLines.Count)
        {
            return previousIndex;
        }

        var adjusted = Math.Max(0, elapsedSeconds + offsetSeconds);
        var nextIndex = LrcParser.FindActiveLineIndex(parsedLines, TimeSpan.FromSeconds(adjusted));
        if (nextIndex == previousIndex)
        {
            return previousIndex;
        }

        if (previousIndex >= 0 && previousIndex < lineVms.Count && nextIndex == previousIndex + 1 && nextIndex < lineVms.Count)
        {
            lineVms[previousIndex].IsActive = false;
            lineVms[previousIndex].IsPast = true;
            lineVms[nextIndex].IsPast = false;
            lineVms[nextIndex].IsActive = true;
            return nextIndex;
        }

        if (previousIndex >= 0 && previousIndex < lineVms.Count)
        {
            lineVms[previousIndex].IsActive = false;
        }

        if (nextIndex >= 0 && nextIndex < lineVms.Count)
        {
            lineVms[nextIndex].IsActive = true;
            lineVms[nextIndex].IsPast = false;
        }

        if (previousIndex < 0)
        {
            var limit = Math.Min(nextIndex, lineVms.Count);
            for (var i = 0; i < limit; i++)
            {
                lineVms[i].IsPast = true;
            }
        }
        else if (nextIndex < 0)
        {
            var limit = Math.Min(previousIndex, lineVms.Count - 1);
            for (var i = 0; i <= limit; i++)
            {
                lineVms[i].IsPast = false;
            }
        }
        else if (nextIndex > previousIndex)
        {
            var limit = Math.Min(nextIndex, lineVms.Count);
            for (var i = previousIndex; i < limit; i++)
            {
                lineVms[i].IsPast = true;
            }
        }
        else
        {
            var limit = Math.Min(previousIndex, lineVms.Count - 1);
            for (var i = nextIndex; i <= limit; i++)
            {
                lineVms[i].IsPast = false;
            }
        }

        return nextIndex;
    }
}
