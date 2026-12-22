using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class NowPlayingViewModel
{
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task SeekToLyricAsync(LyricLineViewModel? line)
    {
        var queueId = _playbackBar.ActiveQueueId;
        if (line?.Timestamp is not { } timestamp || string.IsNullOrWhiteSpace(queueId))
        {
            return;
        }

        try
        {
            var seconds = (int)Math.Max(0, Math.Floor(timestamp.TotalSeconds));
            await _service.SeekAsync(queueId, seconds);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to seek to lyric timestamp {Timestamp}.", timestamp);
        }
    }

    private void EnsureLyricsLoaded()
    {
        var trackKey = _lastTrackKey;
        if (string.IsNullOrWhiteSpace(trackKey))
        {
            ClearLyricsState("Select a playing track to view lyrics.");
            return;
        }

        if (string.Equals(_loadedLyricsTrackKey, trackKey, StringComparison.Ordinal) ||
            string.Equals(_inFlightLyricsTrackKey, trackKey, StringComparison.Ordinal))
        {
            return;
        }

        var currentItem = _playbackBar.ActiveQueue?.CurrentItem;
        var metadataResult = ExtractLyricsFromMetadata(_currentFullTrack?.Metadata)
                             ?? ExtractLyricsFromMetadata(currentItem?.MediaItem?.Metadata);

        if (metadataResult is { HasSyncedLyrics: true })
        {
            _loadedLyricsTrackKey = trackKey;
            ApplyLyricsResult(metadataResult);
            return;
        }

        var trackForLookup = _currentFullTrack ?? BuildFallbackTrack(currentItem?.MediaItem);
        if (trackForLookup is null)
        {
            if (metadataResult is { HasPlainLyrics: true })
            {
                _loadedLyricsTrackKey = trackKey;
                ApplyLyricsResult(metadataResult);
            }
            else
            {
                _loadedLyricsTrackKey = trackKey;
                ClearLyricsState("No lyrics available for this track.");
            }
            return;
        }

        _ = FetchLyricsFromApiAsync(trackForLookup, metadataResult, trackKey);
    }

    private async Task FetchLyricsFromApiAsync(Track track, TrackLyricsResult? fallbackMetadataLyrics, string trackKey)
    {
        _lyricsCts?.Cancel();
        _lyricsCts?.Dispose();
        var cts = new CancellationTokenSource();
        var token = cts.Token;
        _lyricsCts = cts;
        _inFlightLyricsTrackKey = trackKey;

        IsLoadingLyrics = true;
        LyricsStatusMessage = "Loading lyrics...";

        TrackLyricsResult? apiResult = null;
        try
        {
            apiResult = await _service.GetTrackLyricsAsync(track, token);
        }
        catch (OperationCanceledException)
        {
            if (ReferenceEquals(_lyricsCts, cts))
            {
                _inFlightLyricsTrackKey = null;
                IsLoadingLyrics = false;
            }
            return;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Lyrics lookup failed for track {ItemId}.", track.ItemId);
        }

        if (token.IsCancellationRequested || _isDisposed || !string.Equals(_lastTrackKey, trackKey, StringComparison.Ordinal))
        {
            if (ReferenceEquals(_lyricsCts, cts))
            {
                _inFlightLyricsTrackKey = null;
                IsLoadingLyrics = false;
            }
            return;
        }

        var resolved = apiResult switch
        {
            { HasSyncedLyrics: true } => apiResult,
            { HasPlainLyrics: true } when fallbackMetadataLyrics is not { HasSyncedLyrics: true } => apiResult,
            _ => fallbackMetadataLyrics ?? apiResult
        };

        DispatchToUi(() =>
        {
            if (token.IsCancellationRequested || _isDisposed || !string.Equals(_lastTrackKey, trackKey, StringComparison.Ordinal))
            {
                return;
            }

            if (ReferenceEquals(_lyricsCts, cts))
            {
                _inFlightLyricsTrackKey = null;
            }
            _loadedLyricsTrackKey = trackKey;
            IsLoadingLyrics = false;

            if (resolved is { HasAnyLyrics: true })
            {
                ApplyLyricsResult(resolved);
            }
            else
            {
                ClearLyricsState("No lyrics available for this track.");
            }
        });
    }

    private void ApplyLyricsResult(TrackLyricsResult result)
    {
        IReadOnlyList<LyricLine> parsed = [];
        var synced = false;

        if (result.HasSyncedLyrics)
        {
            parsed = LrcParser.ParseLrc(result.SyncedLrcLyrics);
            synced = parsed.Count > 0;
        }

        if (parsed.Count == 0 && result.HasPlainLyrics)
        {
            parsed = LrcParser.ParsePlainLyrics(result.PlainLyrics);
            synced = false;
        }

        _parsedLines = parsed;
        if (parsed.Count == 0)
        {
            ClearLyricsState("No lyrics available for this track.");
            return;
        }

        var lineVms = new List<LyricLineViewModel>(parsed.Count);
        foreach (var line in parsed)
        {
            lineVms.Add(new LyricLineViewModel(line.Timestamp, line.Text));
        }

        LyricLines.ReplaceAll(lineVms);
        HasLyrics = true;
        IsSyncedLyrics = synced;
        LyricsBadgeText = synced ? "Synced" : "Unsynced";
        LyricsStatusMessage = string.Empty;
        ActiveLyricIndex = -1;

        if (synced)
        {
            UpdateActiveLyricHighlight(_playbackBar.ElapsedSeconds);
        }
    }

    private void UpdateActiveLyricHighlight(double elapsedSeconds)
    {
        if (!IsSyncedLyrics || _parsedLines.Count == 0 || LyricLines.Count != _parsedLines.Count)
        {
            return;
        }

        var adjusted = Math.Max(0, elapsedSeconds + LyricsOffsetSeconds);
        var nextIndex = LrcParser.FindActiveLineIndex(_parsedLines, TimeSpan.FromSeconds(adjusted));
        var prev = ActiveLyricIndex;
        if (nextIndex == prev)
        {
            return;
        }

        if (prev >= 0 && prev < LyricLines.Count && nextIndex == prev + 1 && nextIndex < LyricLines.Count)
        {
            LyricLines[prev].IsActive = false;
            LyricLines[prev].IsPast = true;
            LyricLines[nextIndex].IsPast = false;
            LyricLines[nextIndex].IsActive = true;
        }
        else
        {
            if (prev >= 0 && prev < LyricLines.Count)
            {
                LyricLines[prev].IsActive = false;
            }

            if (nextIndex >= 0 && nextIndex < LyricLines.Count)
            {
                LyricLines[nextIndex].IsActive = true;
                LyricLines[nextIndex].IsPast = false;
            }

            if (prev < 0)
            {
                var limit = Math.Min(nextIndex, LyricLines.Count);
                for (var i = 0; i < limit; i++)
                {
                    LyricLines[i].IsPast = true;
                }
            }
            else if (nextIndex < 0)
            {
                var limit = Math.Min(prev, LyricLines.Count - 1);
                for (var i = 0; i <= limit; i++)
                {
                    LyricLines[i].IsPast = false;
                }
            }
            else if (nextIndex > prev)
            {
                var limit = Math.Min(nextIndex, LyricLines.Count);
                for (var i = prev; i < limit; i++)
                {
                    LyricLines[i].IsPast = true;
                }
            }
            else
            {
                var limit = Math.Min(prev, LyricLines.Count - 1);
                for (var i = nextIndex; i <= limit; i++)
                {
                    LyricLines[i].IsPast = false;
                }
            }
        }

        ActiveLyricIndex = nextIndex;
        ActiveLyricIndexChanged?.Invoke(nextIndex);
    }
}
