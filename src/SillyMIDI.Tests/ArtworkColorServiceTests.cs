using Avalonia.Media;
using SillyMIDI.Services;
using SkiaSharp;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class ArtworkColorServiceTests
{
    private static byte[] CreateBandsPng(params (SKColor Color, int Rows)[] bands)
    {
        var height = bands.Sum(b => b.Rows);
        using var bitmap = new SKBitmap(20, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            var y = 0;
            foreach (var (color, rows) in bands)
            {
                using var paint = new SKPaint { Color = color };
                canvas.DrawRect(0, y, 20, rows, paint);
                y += rows;
            }
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Fact]
    public void ExtractDominantColors_QuantizesNearIdenticalColors_AndMergesByFuzzinessThreshold()
    {
        // #000000 and #000001 fall in the same 3-bit quantized bucket and merge at threshold 1.
        var nearIdentical = CreateBandsPng(
            (new SKColor(0, 0, 0), 10),
            (new SKColor(0, 0, 1), 10));

        var mergedIdentical = ArtworkColorService.ExtractDominantColors(nearIdentical, fuzzinessThreshold: 1.0);
        Assert.NotNull(mergedIdentical);
        Assert.Single(mergedIdentical!.DominantColors);
        Assert.Equal(Color.FromRgb(0, 0, 0), mergedIdentical.Primary);

        // (0,0,0) and (36,0,0) are adjacent 3-bit buckets (Euclidean distance 36).
        var adjacentBuckets = CreateBandsPng(
            (new SKColor(0, 0, 0), 10),
            (new SKColor(36, 0, 0), 10));

        var separate = ArtworkColorService.ExtractDominantColors(adjacentBuckets, fuzzinessThreshold: 1.0);
        Assert.NotNull(separate);
        Assert.Equal(2, separate!.DominantColors.Count);

        var merged = ArtworkColorService.ExtractDominantColors(adjacentBuckets, fuzzinessThreshold: 50.0);
        Assert.NotNull(merged);
        Assert.Single(merged!.DominantColors);
    }

    [Fact]
    public void ExtractDominantColors_FiltersForWhiteTextContrast_AndDarkensLightFallback()
    {
        // Only bright colors that fail 4.5:1 white text contrast -> darkened by 0.6.
        var brightPng = CreateBandsPng(
            (new SKColor(250, 250, 10), 10),
            (new SKColor(10, 250, 250), 10));

        var fallback = ArtworkColorService.ExtractDominantColors(brightPng, fuzzinessThreshold: 1.0);
        Assert.NotNull(fallback);
        Assert.Equal(2, fallback!.DominantColors.Count);
        foreach (var color in fallback.DominantColors)
        {
            Assert.True(color.R < 200 || color.G < 200 || color.B < 200);
            Assert.True(fallback.DominantColors.All(c => c.R <= 153 && c.G <= 153 && c.B <= 153));
        }

        // 3 dark contrast-safe colors plus a dominant bright white band -> white is skipped.
        var mixedPng = CreateBandsPng(
            (new SKColor(255, 255, 255), 10),
            (new SKColor(16, 16, 16), 5),
            (new SKColor(16, 16, 110), 3),
            (new SKColor(110, 16, 16), 2));

        var filtered = ArtworkColorService.ExtractDominantColors(mixedPng, fuzzinessThreshold: 1.0);
        Assert.NotNull(filtered);
        Assert.Equal(3, filtered!.DominantColors.Count);
        foreach (var color in filtered.DominantColors)
        {
            Assert.True(DominantColorExtractor.HasSufficientContrastWithWhite(color, 4.5));
        }
    }

    [Fact]
    public void ExtractDominantColors_ReturnsTopThreeByDominance_AndComputesTriadAccent()
    {
        var darkBlue = new SKColor(0, 0, 146);     // quantized -> (0, 0, 146)
        var darkRed = new SKColor(146, 0, 0);      // quantized -> (146, 0, 0)
        var darkGreen = new SKColor(0, 109, 0);    // quantized -> (0, 109, 0)
        var darkPurple = new SKColor(73, 0, 109);  // quantized -> (73, 0, 109)

        var png = CreateBandsPng(
            (darkBlue, 9),    // 45%
            (darkRed, 6),     // 30%
            (darkGreen, 3),   // 15%
            (darkPurple, 2)); // 10%

        var result = ArtworkColorService.ExtractDominantColors(png, fuzzinessThreshold: 1.0);
        Assert.NotNull(result);
        Assert.Equal(3, result!.DominantColors.Count);
        Assert.Equal(Color.FromRgb(0, 0, 146), result.Primary);
        Assert.Equal(Color.FromRgb(146, 0, 0), result.Secondary);
        Assert.Equal(Color.FromRgb(0, 109, 0), result.Tertiary);
        Assert.Equal(DominantColorExtractor.GetTriadColor(result.Tertiary), result.Accent);
    }

    [Fact]
    public void ApplyColorSet_AlternatesBetweenSlotsAAndB_PreservesInactiveSet_AndUpdatesAccent()
    {
        var service = new ArtworkColorService();
        var events = new List<(ArtworkColorSlot Slot, ArtworkColorSet Set)>();
        service.ColorsChanged += (slot, set) => events.Add((slot, set));

        var album1 = new ArtworkColorSet(
            Color.FromRgb(200, 0, 0),
            Color.FromRgb(100, 0, 0),
            Color.FromRgb(50, 0, 0),
            Color.FromRgb(120, 0, 0),
            [Color.FromRgb(200, 0, 0), Color.FromRgb(100, 0, 0), Color.FromRgb(50, 0, 0)],
            Color.FromRgb(0, 50, 0));

        var album2 = new ArtworkColorSet(
            Color.FromRgb(0, 0, 200),
            Color.FromRgb(0, 0, 100),
            Color.FromRgb(0, 0, 50),
            Color.FromRgb(0, 0, 120),
            [Color.FromRgb(0, 0, 200), Color.FromRgb(0, 0, 100), Color.FromRgb(0, 0, 50)],
            Color.FromRgb(50, 0, 0));

        var album3 = new ArtworkColorSet(
            Color.FromRgb(0, 180, 0),
            Color.FromRgb(0, 90, 0),
            Color.FromRgb(0, 45, 0),
            Color.FromRgb(0, 105, 0),
            [Color.FromRgb(0, 180, 0), Color.FromRgb(0, 90, 0), Color.FromRgb(0, 45, 0)],
            Color.FromRgb(0, 0, 45));

        // First album populates Slot A
        service.ApplyColorSet(album1);
        Assert.True(service.HasColors);
        Assert.Equal(ArtworkColorSlot.A, service.ActiveSlot);
        Assert.True(service.IsSlotAActive);
        Assert.False(service.IsSlotBActive);
        Assert.Equal(album1, service.ColorSetA);
        Assert.True(service.ColorSetB.IsEmpty);
        Assert.Equal(album1.Accent, service.AccentColor);
        Assert.Equal(album1.Accent, Assert.IsAssignableFrom<ISolidColorBrush>(service.AccentBrush).Color);

        // Second album populates Slot B while keeping Slot A intact
        service.ApplyColorSet(album2);
        Assert.Equal(ArtworkColorSlot.B, service.ActiveSlot);
        Assert.False(service.IsSlotAActive);
        Assert.True(service.IsSlotBActive);
        Assert.Equal(album1, service.ColorSetA);
        Assert.Equal(album2, service.ColorSetB);
        Assert.Equal(album2, service.ActiveColorSet);
        Assert.Equal(album1, service.InactiveColorSet);
        Assert.Equal(album2.Accent, service.AccentColor);
        Assert.Equal(album2.Accent, Assert.IsAssignableFrom<ISolidColorBrush>(service.AccentBrush).Color);

        // Applying the same album again does not flip slots or raise an event
        service.ApplyColorSet(album2);
        Assert.Equal(ArtworkColorSlot.B, service.ActiveSlot);
        Assert.Equal(2, events.Count);

        // Third album populates Slot A while keeping Slot B intact
        service.ApplyColorSet(album3);
        Assert.Equal(ArtworkColorSlot.A, service.ActiveSlot);
        Assert.Equal(album3, service.ColorSetA);
        Assert.Equal(album2, service.ColorSetB);
        Assert.Equal(album3.Accent, service.AccentColor);
        Assert.Equal(3, events.Count);

        service.Clear();
        Assert.False(service.HasColors);
        Assert.True(service.ColorSetA.IsEmpty);
        Assert.True(service.ColorSetB.IsEmpty);
        Assert.Equal(Colors.White, service.AccentColor);
        Assert.Equal(Colors.White, Assert.IsAssignableFrom<ISolidColorBrush>(service.AccentBrush).Color);
    }

    [Fact]
    public void FromHex_ParsesRgbAndArgbFormats()
    {
        Assert.Equal(Color.FromArgb(0xFF, 0x09, 0x21, 0x27), DominantColorExtractor.FromHex("092127"));
        Assert.Equal(Color.FromArgb(0x80, 0x14, 0x47, 0x53), DominantColorExtractor.FromHex("#80144753"));
    }

    [Fact]
    public void ExtractDominantColors_LargeImage_UsesScaledDecodeAndPreservesThresholds()
    {
        using var bitmap = new SKBitmap(512, 512);
        using (var canvas = new SKCanvas(bitmap))
        {
            using var p1 = new SKPaint { Color = new SKColor(0, 0, 146) };
            using var p2 = new SKPaint { Color = new SKColor(36, 0, 146) };
            using var p3 = new SKPaint { Color = new SKColor(0, 109, 0) };
            canvas.DrawRect(0, 0, 512, 256, p1);
            canvas.DrawRect(0, 256, 512, 128, p2);
            canvas.DrawRect(0, 384, 512, 128, p3);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        var png = data.ToArray();

        var unmerged = ArtworkColorService.ExtractDominantColors(png, fuzzinessThreshold: 1.0);
        Assert.NotNull(unmerged);
        Assert.Equal(3, unmerged!.DominantColors.Count);
        Assert.Equal(Color.FromRgb(0, 0, 146), unmerged.Primary);

        // (0,0,146) and (36,0,146) are 36 units apart -> merge when threshold >= 36.
        var merged = ArtworkColorService.ExtractDominantColors(png, fuzzinessThreshold: 36.0);
        Assert.NotNull(merged);
        Assert.Equal(2, merged!.DominantColors.Count);
        Assert.Equal(Color.FromRgb(0, 0, 146), merged.Primary);
        Assert.Equal(Color.FromRgb(0, 109, 0), merged.Secondary);
    }
}
