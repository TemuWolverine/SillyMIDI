using Avalonia;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class PlaybackBarViewModel
{
    private static List<(string ItemId, string Provider)> BuildWaveformCandidates(QueuedItem? currentItem)
    {
        var candidates = new List<(string ItemId, string Provider)>();
        if (currentItem is null)
        {
            return candidates;
        }

        void AddCandidate(string? itemId, string? provider)
        {
            if (string.IsNullOrWhiteSpace(itemId) || string.IsNullOrWhiteSpace(provider))
            {
                return;
            }

            var pair = (itemId.Trim(), provider.Trim());
            if (!candidates.Contains(pair))
            {
                candidates.Add(pair);
            }
        }

        AddCandidate(currentItem.StreamDetails?.ItemId, currentItem.StreamDetails?.Provider);

        var firstMapping = currentItem.MediaItem?.ProviderMappings?.FirstOrDefault();
        if (firstMapping is not null)
        {
            AddCandidate(firstMapping.ItemId, firstMapping.ProviderInstance);
            AddCandidate(firstMapping.ItemId, firstMapping.ProviderDomain);
        }

        AddCandidate(currentItem.MediaItem?.ItemId, currentItem.MediaItem?.Provider);
        return candidates;
    }

    private void ClearWaveform()
    {
        _waveformCts?.Cancel();
        _waveformCts?.Dispose();
        _waveformCts = null;

        _lastWaveformTrackKey = null;
        WaveformPeaks = null;
    }

    private async Task RequestWaveformForQueueItemAsync(QueuedItem? currentItem)
    {
        var candidates = BuildWaveformCandidates(currentItem);
        if (candidates.Count == 0)
        {
            ClearWaveform();
            return;
        }

        var key = $"{candidates[0].Provider}::{candidates[0].ItemId}";
        if (string.Equals(_lastWaveformTrackKey, key, StringComparison.Ordinal))
        {
            return;
        }

        _waveformCts?.Cancel();
        _waveformCts?.Dispose();
        var cts = new CancellationTokenSource();
        var token = cts.Token;
        _waveformCts = cts;
        _lastWaveformTrackKey = key;
        WaveformPeaks = null;

        IReadOnlyList<double>? peaks;
        try
        {
            peaks = await FetchWaveformCandidatesAsync(candidates, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (token.IsCancellationRequested || !string.Equals(_lastWaveformTrackKey, key, StringComparison.Ordinal))
        {
            return;
        }

        if (peaks is { Count: > 0 })
        {
            _logger.LogDebug("Loaded {PeakCount} waveform peaks for {TrackKey}.", peaks.Count, key);
            ApplyWaveformPeaks(peaks, key, token);
            return;
        }

        // Music Assistant only generates waveforms after a track starts playing for the first time.
        var retryDelay = WaveformRetryDelay;
        if (retryDelay <= TimeSpan.Zero)
        {
            return;
        }

        _logger.LogDebug("No waveform data yet for {TrackKey}; retrying in {DelaySeconds}s.", key, retryDelay.TotalSeconds);

        try
        {
            await Task.Delay(retryDelay, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (token.IsCancellationRequested || !string.Equals(_lastWaveformTrackKey, key, StringComparison.Ordinal))
        {
            return;
        }

        IReadOnlyList<double>? retryPeaks;
        try
        {
            retryPeaks = await FetchWaveformCandidatesAsync(candidates, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (retryPeaks is { Count: > 0 } && !token.IsCancellationRequested && string.Equals(_lastWaveformTrackKey, key, StringComparison.Ordinal))
        {
            _logger.LogDebug("Loaded {PeakCount} waveform peaks for {TrackKey} on retry.", retryPeaks.Count, key);
            ApplyWaveformPeaks(retryPeaks, key, token);
        }
        else if (!token.IsCancellationRequested)
        {
            _logger.LogDebug("No waveform data available for {TrackKey} after retry.", key);
        }
    }

    private async Task<IReadOnlyList<double>?> FetchWaveformCandidatesAsync(
        List<(string ItemId, string Provider)> candidates,
        CancellationToken cancellationToken)
    {
        try
        {
            foreach (var (itemId, provider) in candidates)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return null;
                }

                var result = await _service.GetWaveformAsync(itemId, provider, cancellationToken).ConfigureAwait(false);
                if (result is { Count: > 0 })
                {
                    return result;
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Waveform fetch failed for candidate track.");
            return null;
        }

        return null;
    }

    private void ApplyWaveformPeaks(IReadOnlyList<double>? peaks, string key, CancellationToken token)
    {
        if (Application.Current is null)
        {
            if (!token.IsCancellationRequested && string.Equals(_lastWaveformTrackKey, key, StringComparison.Ordinal))
            {
                WaveformPeaks = peaks;
            }
        }
        else
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (!token.IsCancellationRequested && string.Equals(_lastWaveformTrackKey, key, StringComparison.Ordinal))
                {
                    WaveformPeaks = peaks;
                }
            });
        }
    }

    private void UpdateArtworkUrl(string? url)
    {
        if (string.Equals(_lastArtworkUrl, url, StringComparison.Ordinal))
        {
            return;
        }

        _lastArtworkUrl = url;
        ArtworkUrl = url;
        _ = ApplyArtworkDynamicColorAsync(url);
    }

    private async Task ApplyArtworkDynamicColorAsync(string? url)
    {
        _artworkColorCts?.Cancel();
        _artworkColorCts?.Dispose();
        _artworkColorCts = null;

        if (string.IsNullOrWhiteSpace(url))
        {
            _artworkColors.Clear();
            _dynamicColor.Clear();
            return;
        }

        var cts = new CancellationTokenSource();
        var token = cts.Token;
        _artworkColorCts = cts;

        byte[]? imageBytes;
        try
        {
            imageBytes = await _artworkBytes.GetImageBytesAsync(url, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (imageBytes is null || token.IsCancellationRequested || !string.Equals(_lastArtworkUrl, url, StringComparison.Ordinal))
        {
            return;
        }

        var applyDynamicTheme = _configService.Current.DynamicColorEnabled;
        (ArtworkColorSet? colorSet, DynamicPalette? palette) extractedPair;
        try
        {
            extractedPair = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                var extracted = _artworkColors.ExtractColors(imageBytes);
                if (!applyDynamicTheme)
                {
                    return (extracted, (DynamicPalette?)null);
                }

                var seed = DynamicColorService.SelectVibrantSeed(extracted);
                return (extracted, seed is null ? null : DynamicColorService.GeneratePalette(seed.Value));
            }, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (token.IsCancellationRequested || !string.Equals(_lastArtworkUrl, url, StringComparison.Ordinal))
        {
            return;
        }

        var (colorSet, palette) = extractedPair;

        void ApplyOnUi()
        {
            if (token.IsCancellationRequested || !string.Equals(_lastArtworkUrl, url, StringComparison.Ordinal))
            {
                return;
            }

            if (colorSet is null || colorSet.IsEmpty)
            {
                _artworkColors.Clear();
            }
            else
            {
                _artworkColors.ApplyColorSet(colorSet);
            }

            if (!_configService.Current.DynamicColorEnabled || palette is null)
            {
                _dynamicColor.Clear();
            }
            else
            {
                _dynamicColor.ApplyPalette(palette);
            }
        }

        if (Application.Current is null)
        {
            ApplyOnUi();
        }
        else
        {
            Dispatcher.UIThread.Post(ApplyOnUi);
        }
    }
}
