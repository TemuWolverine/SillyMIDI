using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia.Media;
using SkiaSharp;

namespace SillyMIDI.Services;

public static class DominantColorExtractor
{
    public const int DefaultSampleSize = 256;
    public const int DefaultTargetMaxDimension = 256;
    public const double DefaultMinContrastRatio = 4.5;
    public const int DefaultColorSimilarityThreshold = 80;
    public const double DefaultDarkenFactor = 0.6;
    public const double DefaultMinDistinctRgbDistance = 60.0;
    public const double DefaultMinDistinctHueDistance = 30.0;

    public static ArtworkColorSet? ExtractFromImageBytes(
        byte[]? imageBytes,
        int sampleSize = DefaultSampleSize,
        double minContrastRatio = DefaultMinContrastRatio,
        int colorSimilarityThreshold = DefaultColorSimilarityThreshold,
        int maxColors = 3)
    {
        if (sampleSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleSize), "Sample size must be greater than zero.");
        }

        if (double.IsNaN(minContrastRatio) || minContrastRatio < 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(minContrastRatio), "Minimum contrast ratio must be at least 1.0.");
        }

        if (colorSimilarityThreshold < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(colorSimilarityThreshold), "Color similarity threshold must be non-negative.");
        }

        if (imageBytes is null || imageBytes.Length == 0)
        {
            return null;
        }

        if (maxColors <= 0)
        {
            return ArtworkColorSet.Empty;
        }

        try
        {
            using var stream = new SKMemoryStream(imageBytes);
            using var codec = SKCodec.Create(stream);
            if (codec is null || codec.Info.Width <= 0 || codec.Info.Height <= 0)
            {
                return null;
            }

            var origWidth = codec.Info.Width;
            var origHeight = codec.Info.Height;
            var targetMaxDim = Math.Max(DefaultTargetMaxDimension, (int)Math.Ceiling(Math.Sqrt(sampleSize)) * 2);
            var maxDim = Math.Max(origWidth, origHeight);
            var decodeDims = maxDim > targetMaxDim
                ? codec.GetScaledDimensions((float)targetMaxDim / maxDim)
                : new SKSizeI(origWidth, origHeight);

            if (decodeDims.Width <= 0 || decodeDims.Height <= 0)
            {
                decodeDims = new SKSizeI(origWidth, origHeight);
            }

            if (decodeDims.Width > targetMaxDim || decodeDims.Height > targetMaxDim)
            {
                if (TryExtractViaScanlines(
                    codec,
                    origWidth,
                    origHeight,
                    sampleSize,
                    minContrastRatio,
                    colorSimilarityThreshold,
                    maxColors,
                    out var streamedSet))
                {
                    return streamedSet;
                }
            }

            var info = new SKImageInfo(decodeDims.Width, decodeDims.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
            using var skBitmap = new SKBitmap(info);
            var result = codec.GetPixels(info, skBitmap.GetPixels());

            if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
            {
                // Avoid allocating unbounded RGBA buffers on oversized/malformed fallback images.
                const long maxFallbackPixels = 4096L * 4096L;
                if ((long)origWidth * origHeight > maxFallbackPixels)
                {
                    return null;
                }

                var fullInfo = new SKImageInfo(origWidth, origHeight, SKColorType.Rgba8888, SKAlphaType.Unpremul);
                using var fullBitmap = new SKBitmap(fullInfo);
                var fullResult = codec.GetPixels(fullInfo, fullBitmap.GetPixels());
                if (fullResult is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
                {
                    return null;
                }

                return ExtractFromSkBitmap(fullBitmap, sampleSize, minContrastRatio, colorSimilarityThreshold, maxColors);
            }

            return ExtractFromSkBitmap(skBitmap, sampleSize, minContrastRatio, colorSimilarityThreshold, maxColors);
        }
        catch
        {
            return null;
        }
    }

    public static ArtworkColorSet? ExtractFromSkBitmap(
        SKBitmap bitmap,
        int sampleSize = DefaultSampleSize,
        double minContrastRatio = DefaultMinContrastRatio,
        int colorSimilarityThreshold = DefaultColorSimilarityThreshold,
        int maxColors = 3)
    {
        ArgumentNullException.ThrowIfNull(bitmap);

        if (sampleSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleSize), "Sample size must be greater than zero.");
        }

        if (double.IsNaN(minContrastRatio) || minContrastRatio < 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(minContrastRatio), "Minimum contrast ratio must be at least 1.0.");
        }

        if (colorSimilarityThreshold < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(colorSimilarityThreshold), "Color similarity threshold must be non-negative.");
        }

        if (maxColors <= 0)
        {
            return ArtworkColorSet.Empty;
        }

        var width = bitmap.Width;
        var height = bitmap.Height;
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        // 3-bit-per-channel quantized color space has exactly 512 buckets.
        Span<int> bucketCounts = stackalloc int[512];

        // Sample every nth pixel to improve performance on large images.
        var sampleStep = Math.Max(1, (int)Math.Sqrt((double)(width * height) / sampleSize));

        double totalR = 0;
        double totalG = 0;
        double totalB = 0;
        var totalCount = 0;

        if (bitmap.ColorType is SKColorType.Rgba8888 or SKColorType.Bgra8888)
        {
            ReadOnlySpan<byte> pixelSpan = bitmap.GetPixelSpan();
            var rowBytes = bitmap.RowBytes;
            var isBgra = bitmap.ColorType == SKColorType.Bgra8888;
            var isPremul = bitmap.AlphaType == SKAlphaType.Premul;

            for (var y = 0; y < height; y += sampleStep)
            {
                var rowOffset = y * rowBytes;
                for (var x = 0; x < width; x += sampleStep)
                {
                    var offset = rowOffset + (x << 2);
                    var a = pixelSpan[offset + 3];
                    if (a < 128)
                    {
                        continue;
                    }

                    byte r, g, b;
                    if (isBgra)
                    {
                        b = pixelSpan[offset];
                        g = pixelSpan[offset + 1];
                        r = pixelSpan[offset + 2];
                    }
                    else
                    {
                        r = pixelSpan[offset];
                        g = pixelSpan[offset + 1];
                        b = pixelSpan[offset + 2];
                    }

                    if (isPremul && a < 255)
                    {
                        r = (byte)Math.Min(255, (r * 255 + (a >> 1)) / a);
                        g = (byte)Math.Min(255, (g * 255 + (a >> 1)) / a);
                        b = (byte)Math.Min(255, (b * 255 + (a >> 1)) / a);
                    }

                    totalR += r;
                    totalG += g;
                    totalB += b;
                    totalCount++;

                    bucketCounts[QuantizeColor(r, g, b)]++;
                }
            }
        }
        else
        {
            for (var y = 0; y < height; y += sampleStep)
            {
                for (var x = 0; x < width; x += sampleStep)
                {
                    var pixel = bitmap.GetPixel(x, y);

                    // Skip mostly transparent pixels.
                    if (pixel.Alpha < 128)
                    {
                        continue;
                    }

                    totalR += pixel.Red;
                    totalG += pixel.Green;
                    totalB += pixel.Blue;
                    totalCount++;

                    bucketCounts[QuantizeColor(pixel.Red, pixel.Green, pixel.Blue)]++;
                }
            }
        }

        return BuildPaletteFromBuckets(bucketCounts, totalR, totalG, totalB, totalCount, colorSimilarityThreshold, minContrastRatio, maxColors);
    }

    private static bool TryExtractViaScanlines(
        SKCodec codec,
        int origWidth,
        int origHeight,
        int sampleSize,
        double minContrastRatio,
        int colorSimilarityThreshold,
        int maxColors,
        out ArtworkColorSet? result)
    {
        result = null;
        var rowInfo = new SKImageInfo(origWidth, origHeight, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        if (codec.StartScanlineDecode(rowInfo) != SKCodecResult.Success)
        {
            return false;
        }

        // Only stream top-down sequential scanlines; interlaced/bottom-up images fall back cleanly.
        if (codec.ScanlineOrder != SKCodecScanlineOrder.TopDown)
        {
            return false;
        }

        var rowBytes = origWidth * 4;
        var rowBuffer = ArrayPool<byte>.Shared.Rent(rowBytes);
        var handle = GCHandle.Alloc(rowBuffer, GCHandleType.Pinned);
        try
        {
            var ptr = handle.AddrOfPinnedObject();
            var sampleStep = Math.Max(1, (int)Math.Sqrt((double)origWidth * origHeight / sampleSize));
            Span<int> bucketCounts = stackalloc int[512];
            double totalR = 0;
            double totalG = 0;
            double totalB = 0;
            var totalCount = 0;

            var y = 0;
            while (y < origHeight)
            {
                var linesRead = codec.GetScanlines(ptr, 1, rowBytes);
                if (linesRead <= 0)
                {
                    break;
                }

                for (var x = 0; x < origWidth; x += sampleStep)
                {
                    var offset = x << 2;
                    var a = rowBuffer[offset + 3];
                    if (a < 128)
                    {
                        continue;
                    }

                    var r = rowBuffer[offset];
                    var g = rowBuffer[offset + 1];
                    var b = rowBuffer[offset + 2];

                    totalR += r;
                    totalG += g;
                    totalB += b;
                    totalCount++;
                    bucketCounts[QuantizeColor(r, g, b)]++;
                }

                y++;
                var remaining = origHeight - y;
                var toSkip = Math.Min(sampleStep - 1, remaining);
                if (toSkip > 0)
                {
                    if (!codec.SkipScanlines(toSkip))
                    {
                        // Fall back to reading and discarding if skipping isn't supported for this frame.
                        for (var s = 0; s < toSkip; s++)
                        {
                            if (codec.GetScanlines(ptr, 1, rowBytes) <= 0)
                            {
                                y = origHeight;
                                break;
                            }
                            y++;
                        }
                    }
                    else
                    {
                        y += toSkip;
                    }
                }
            }

            result = BuildPaletteFromBuckets(bucketCounts, totalR, totalG, totalB, totalCount, colorSimilarityThreshold, minContrastRatio, maxColors);
            return true;
        }
        finally
        {
            handle.Free();
            ArrayPool<byte>.Shared.Return(rowBuffer);
        }
    }

    private static ArtworkColorSet? BuildPaletteFromBuckets(
        ReadOnlySpan<int> bucketCounts,
        double totalR,
        double totalG,
        double totalB,
        int totalCount,
        int colorSimilarityThreshold,
        double minContrastRatio,
        int maxColors)
    {
        if (totalCount == 0)
        {
            return null;
        }

        var buckets = new List<(int Key, int Count)>();
        for (var i = 0; i < 512; i++)
        {
            var count = bucketCounts[i];
            if (count > 0)
            {
                buckets.Add((i, count));
            }
        }

        if (buckets.Count == 0)
        {
            return null;
        }

        buckets.Sort(static (a, b) =>
        {
            var cmp = b.Count.CompareTo(a.Count);
            return cmp != 0 ? cmp : a.Key.CompareTo(b.Key);
        });

        // Adjacent 3-bit quantized buckets are at least 36 RGB units apart, so merging below 36 is a no-op.
        if (colorSimilarityThreshold >= 36)
        {
            buckets = MergeSimilarColors(buckets, colorSimilarityThreshold);
        }

        var sortedColors = new List<Color>(buckets.Count);
        for (var i = 0; i < buckets.Count; i++)
        {
            sortedColors.Add(UnquantizeColor(buckets[i].Key));
        }

        var requiredCount = Math.Min(maxColors, sortedColors.Count);

        // Prefer contrast-safe colors that are distinct in RGB and hue for gradients.
        var contrastSafeColors = new List<Color>();
        for (var i = 0; i < sortedColors.Count; i++)
        {
            var color = sortedColors[i];
            if (HasSufficientContrastWithWhite(color, minContrastRatio))
            {
                contrastSafeColors.Add(color);
            }
        }

        List<Color> topColors;
        if (contrastSafeColors.Count >= requiredCount)
        {
            topColors = SelectDistinctColors(contrastSafeColors, requiredCount);
        }
        else
        {
            // If we don't have enough colors with good contrast, darken the original colors.
            var darkenedColors = new List<Color>(sortedColors.Count);
            for (var i = 0; i < sortedColors.Count; i++)
            {
                darkenedColors.Add(DarkenColor(sortedColors[i], DefaultDarkenFactor));
            }

            topColors = SelectDistinctColors(darkenedColors, requiredCount);
        }

        var primary = topColors[0];
        var secondary = topColors.Count > 1 ? topColors[1] : primary;
        var tertiary = topColors.Count > 2 ? topColors[2] : secondary;
        var average = Color.FromRgb(
            (byte)Math.Clamp(Math.Round(totalR / totalCount), 0, 255),
            (byte)Math.Clamp(Math.Round(totalG / totalCount), 0, 255),
            (byte)Math.Clamp(Math.Round(totalB / totalCount), 0, 255));
        var accent = GetTriadColor(tertiary);

        return new ArtworkColorSet(primary, secondary, tertiary, average, topColors, accent);
    }

    public static Color FromHex(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            throw new ArgumentException("Hex string cannot be null or empty.", nameof(hex));
        }

        hex = hex.StartsWith('#') ? hex[1..] : hex;

        if (hex.Length != 6 && hex.Length != 8)
        {
            throw new ArgumentException("Hex string must be 6 or 8 characters long (RRGGBB or AARRGGBB).", nameof(hex));
        }

        if (!uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
        {
            throw new ArgumentException("Invalid hex color format.", nameof(hex));
        }

        if (hex.Length == 6)
        {
            var r = (byte)((value >> 16) & 0xFF);
            var g = (byte)((value >> 8) & 0xFF);
            var b = (byte)(value & 0xFF);
            return Color.FromArgb(255, r, g, b);
        }
        else
        {
            var a = (byte)((value >> 24) & 0xFF);
            var r = (byte)((value >> 16) & 0xFF);
            var g = (byte)((value >> 8) & 0xFF);
            var b = (byte)(value & 0xFF);
            return Color.FromArgb(a, r, g, b);
        }
    }

    public static Color GetTriadColor(Color baseColor)
    {
        RgbToHsv(baseColor, out var h, out var s, out var v);
        h = (h + 120.0) % 360.0;
        return HsvToRgb(h, s, v, baseColor.A);
    }

    public static double GetRelativeLuminance(Color color)
    {
        var r = color.R / 255.0;
        var g = color.G / 255.0;
        var b = color.B / 255.0;

        r = r <= 0.03928 ? r / 12.92 : Math.Pow((r + 0.055) / 1.055, 2.4);
        g = g <= 0.03928 ? g / 12.92 : Math.Pow((g + 0.055) / 1.055, 2.4);
        b = b <= 0.03928 ? b / 12.92 : Math.Pow((b + 0.055) / 1.055, 2.4);

        return 0.2126 * r + 0.7152 * g + 0.0722 * b;
    }

    public static bool HasSufficientContrastWithWhite(Color color, double minContrastRatio = DefaultMinContrastRatio)
    {
        var colorLuminance = GetRelativeLuminance(color);
        const double whiteLuminance = 1.0;

        var contrastRatio = (whiteLuminance + 0.05) / (colorLuminance + 0.05);
        return contrastRatio >= minContrastRatio;
    }

    public static Color DarkenColor(Color color, double factor = DefaultDarkenFactor) => new(
        color.A,
        (byte)(color.R * factor),
        (byte)(color.G * factor),
        (byte)(color.B * factor));

    public static bool AreColorsDistinct(
        Color a,
        Color b,
        double minRgbDistance = DefaultMinDistinctRgbDistance,
        double minHueDistance = DefaultMinDistinctHueDistance)
    {
        var rDiff = a.R - b.R;
        var gDiff = a.G - b.G;
        var bDiff = a.B - b.B;
        var rgbDistSq = rDiff * rDiff + gDiff * gDiff + bDiff * bDiff;
        if (rgbDistSq < minRgbDistance * minRgbDistance)
        {
            return false;
        }

        RgbToHsv(a, out var ha, out var sa, out _);
        RgbToHsv(b, out var hb, out var sb, out _);
        if (sa >= 0.2 && sb >= 0.2)
        {
            var hueDiff = Math.Abs(ha - hb);
            hueDiff = Math.Min(hueDiff, 360.0 - hueDiff);
            return hueDiff >= minHueDistance;
        }

        return true;
    }

    private static List<Color> SelectDistinctColors(List<Color> candidates, int maxCount)
    {
        var selected = new List<Color>(maxCount);
        var used = new bool[candidates.Count];

        // First pass: pick the most dominant colors that are mutually distinct.
        for (var i = 0; i < candidates.Count && selected.Count < maxCount; i++)
        {
            var candidate = candidates[i];
            var isDistinct = true;
            for (var j = 0; j < selected.Count; j++)
            {
                if (!AreColorsDistinct(candidate, selected[j]))
                {
                    isDistinct = false;
                    break;
                }
            }

            if (isDistinct)
            {
                selected.Add(candidate);
                used[i] = true;
            }
        }

        // Second pass: backfill with remaining candidates if fewer than maxCount distinct colors exist.
        for (var i = 0; i < candidates.Count && selected.Count < maxCount; i++)
        {
            if (!used[i])
            {
                selected.Add(candidates[i]);
            }
        }

        return selected;
    }

    private static List<(int Key, int Count)> MergeSimilarColors(List<(int Key, int Count)> sortedBuckets, int threshold)
    {
        var count = sortedBuckets.Count;
        var unquantized = new Color[count];
        var mergedCounts = new int[count];
        var removed = new bool[count];

        for (var i = 0; i < count; i++)
        {
            unquantized[i] = UnquantizeColor(sortedBuckets[i].Key);
            mergedCounts[i] = sortedBuckets[i].Count;
        }

        // Matches (int)Math.Sqrt(distSq) <= threshold without taking square roots.
        var maxDistSq = (long)(threshold + 1) * (threshold + 1) - 1;

        for (var i = 0; i < count; i++)
        {
            if (removed[i])
            {
                continue;
            }

            var mainColor = unquantized[i];
            for (var j = i + 1; j < count; j++)
            {
                if (removed[j])
                {
                    continue;
                }

                var otherColor = unquantized[j];
                var rDiff = mainColor.R - otherColor.R;
                var gDiff = mainColor.G - otherColor.G;
                var bDiff = mainColor.B - otherColor.B;
                var distSq = (long)rDiff * rDiff + (long)gDiff * gDiff + (long)bDiff * bDiff;

                if (distSq <= maxDistSq)
                {
                    mergedCounts[i] += mergedCounts[j];
                    removed[j] = true;
                }
            }
        }

        var result = new List<(int Key, int Count)>(count);
        for (var i = 0; i < count; i++)
        {
            if (!removed[i])
            {
                result.Add((sortedBuckets[i].Key, mergedCounts[i]));
            }
        }

        result.Sort(static (a, b) =>
        {
            var cmp = b.Count.CompareTo(a.Count);
            return cmp != 0 ? cmp : a.Key.CompareTo(b.Key);
        });

        return result;
    }

    private static int QuantizeColor(byte r, byte g, byte b)
    {
        var qr = (r >> 5) & 0x07;
        var qg = (g >> 5) & 0x07;
        var qb = (b >> 5) & 0x07;
        return (qr << 6) | (qg << 3) | qb;
    }

    private static Color UnquantizeColor(int quantized)
    {
        var qr = (quantized >> 6) & 0x07;
        var qg = (quantized >> 3) & 0x07;
        var qb = quantized & 0x07;

        var r = (byte)((qr << 5) | (qr << 2) | (qr >> 1));
        var g = (byte)((qg << 5) | (qg << 2) | (qg >> 1));
        var b = (byte)((qb << 5) | (qb << 2) | (qb >> 1));

        return new Color(255, r, g, b);
    }

    private static void RgbToHsv(Color color, out double h, out double s, out double v)
    {
        var r = color.R / 255.0;
        var g = color.G / 255.0;
        var b = color.B / 255.0;

        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        v = max;

        var delta = max - min;
        s = max == 0 ? 0 : delta / max;

        if (delta == 0)
        {
            h = 0;
        }
        else if (max == r)
        {
            h = 60.0 * (((g - b) / delta) % 6.0);
        }
        else if (max == g)
        {
            h = 60.0 * (((b - r) / delta) + 2.0);
        }
        else
        {
            h = 60.0 * (((r - g) / delta) + 4.0);
        }

        if (h < 0)
        {
            h += 360.0;
        }
    }

    private static Color HsvToRgb(double h, double s, double v, byte alpha)
    {
        var c = v * s;
        var x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
        var m = v - c;

        double r1, g1, b1;
        if (h < 60.0)
        {
            r1 = c; g1 = x; b1 = 0;
        }
        else if (h < 120.0)
        {
            r1 = x; g1 = c; b1 = 0;
        }
        else if (h < 180.0)
        {
            r1 = 0; g1 = c; b1 = x;
        }
        else if (h < 240.0)
        {
            r1 = 0; g1 = x; b1 = c;
        }
        else if (h < 300.0)
        {
            r1 = x; g1 = 0; b1 = c;
        }
        else
        {
            r1 = c; g1 = 0; b1 = x;
        }

        var r = (byte)Math.Clamp(Math.Round((r1 + m) * 255.0), 0, 255);
        var g = (byte)Math.Clamp(Math.Round((g1 + m) * 255.0), 0, 255);
        var b = (byte)Math.Clamp(Math.Round((b1 + m) * 255.0), 0, 255);

        return Color.FromArgb(alpha, r, g, b);
    }
}
