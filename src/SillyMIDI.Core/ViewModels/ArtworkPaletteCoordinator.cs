using Avalonia;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using SillyMIDI.Configuration;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

/// <summary>
/// Coordinates artwork byte fetching, background color extraction, and dynamic palette updates
/// with cancellation and staleness guards.
/// </summary>
internal sealed class ArtworkPaletteCoordinator : IDisposable
{
    private readonly ArtworkBytesService _artworkBytes;
    private readonly IArtworkColorService _artworkColors;
    private readonly IDynamicColorService _dynamicColor;
    private readonly IAppConfigService _configService;
    private readonly ILogger _logger;
    private CancellationTokenSource? _cts;
    private string? _lastUrl;

    public ArtworkPaletteCoordinator(
        ArtworkBytesService artworkBytes,
        IArtworkColorService artworkColors,
        IDynamicColorService dynamicColor,
        IAppConfigService configService,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(artworkBytes);
        ArgumentNullException.ThrowIfNull(artworkColors);
        ArgumentNullException.ThrowIfNull(dynamicColor);
        ArgumentNullException.ThrowIfNull(configService);
        ArgumentNullException.ThrowIfNull(logger);

        _artworkBytes = artworkBytes;
        _artworkColors = artworkColors;
        _dynamicColor = dynamicColor;
        _configService = configService;
        _logger = logger;
    }

    public bool TrySetUrl(string? url)
    {
        if (string.Equals(_lastUrl, url, StringComparison.Ordinal))
        {
            return false;
        }

        _lastUrl = url;
        _ = ApplyAsync(url);
        return true;
    }

    public void Reset()
    {
        CancelInFlight();
        _lastUrl = null;
    }

    public async Task ApplyAsync(string? url)
    {
        CancelInFlight();

        if (string.IsNullOrWhiteSpace(url))
        {
            _artworkColors.Clear();
            _dynamicColor.Clear();
            return;
        }

        var cts = new CancellationTokenSource();
        var token = cts.Token;
        _cts = cts;

        byte[]? imageBytes;
        try
        {
            imageBytes = await _artworkBytes.GetImageBytesAsync(url, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to fetch artwork bytes for dynamic color extraction.");
            ApplyClearedOnUi(url, token);
            return;
        }

        if (imageBytes is null || token.IsCancellationRequested || !string.Equals(_lastUrl, url, StringComparison.Ordinal))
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
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to extract artwork colors for dynamic theme.");
            ApplyClearedOnUi(url, token);
            return;
        }

        if (token.IsCancellationRequested || !string.Equals(_lastUrl, url, StringComparison.Ordinal))
        {
            return;
        }

        var (colorSet, palette) = extractedPair;

        void ApplyOnUi()
        {
            if (token.IsCancellationRequested || !string.Equals(_lastUrl, url, StringComparison.Ordinal))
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

        PostOrInvoke(ApplyOnUi);
    }

    private void ApplyClearedOnUi(string url, CancellationToken token)
    {
        PostOrInvoke(() =>
        {
            if (token.IsCancellationRequested || !string.Equals(_lastUrl, url, StringComparison.Ordinal))
            {
                return;
            }

            _artworkColors.Clear();
            _dynamicColor.Clear();
        });
    }

    private static void PostOrInvoke(Action action)
    {
        if (Application.Current is null)
        {
            action();
        }
        else
        {
            Dispatcher.UIThread.Post(action);
        }
    }

    private void CancelInFlight()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    public void Dispose() => CancelInFlight();
}
