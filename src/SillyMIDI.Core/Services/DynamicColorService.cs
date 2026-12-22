using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using SkiaSharp;

namespace SillyMIDI.Services;

public sealed class DynamicColorService : IDynamicColorService
{
    private ResourceDictionary? _activeOverrides;

    public Color? CurrentSeedColor { get; private set; }

    public void ApplyFromImageBytes(byte[]? imageBytes)
    {
        if (imageBytes is null || imageBytes.Length == 0)
        {
            Clear();
            return;
        }

        var colorSet = ArtworkColorService.ExtractDominantColors(imageBytes);
        ApplyFromColorSet(colorSet);
    }

    public void ApplyFromColorSet(ArtworkColorSet? colorSet)
    {
        var seed = SelectVibrantSeed(colorSet);
        if (seed is null)
        {
            Clear();
            return;
        }

        ApplySeedColor(seed.Value);
    }

    public static Color? SelectVibrantSeed(ArtworkColorSet? colorSet)
    {
        if (colorSet is null || colorSet.IsEmpty)
        {
            return null;
        }

        foreach (var color in colorSet.DominantColors)
        {
            if (IsVibrantEnough(color))
            {
                return color;
            }
        }

        return IsVibrantEnough(colorSet.Average) ? colorSet.Average : null;
    }

    private static bool IsVibrantEnough(Color color)
    {
        RgbToHsl(color.R, color.G, color.B, out _, out var s, out var l);
        return l is >= 0.14 and <= 0.86 && s >= 0.16;
    }

    public void ApplySeedColor(Color seed)
    {
        if (CurrentSeedColor == seed && _activeOverrides is not null)
        {
            return;
        }

        ApplyPalette(GeneratePalette(seed));
    }

    public void ApplyPalette(DynamicPalette palette)
    {
        if (CurrentSeedColor == palette.Seed && _activeOverrides is not null)
        {
            return;
        }

        CurrentSeedColor = palette.Seed;

        var app = Application.Current;
        if (app is null)
        {
            return;
        }

        var dictionary = BuildOverrideDictionary(palette);

        var merged = app.Resources.MergedDictionaries;
        if (_activeOverrides is not null)
        {
            var idx = merged.IndexOf(_activeOverrides);
            if (idx >= 0)
            {
                _activeOverrides = dictionary;
                merged[idx] = dictionary;
                return;
            }
        }

        _activeOverrides = dictionary;
        merged.Add(dictionary);
    }

    public void Clear()
    {
        CurrentSeedColor = null;
        if (_activeOverrides is null || Application.Current is null)
        {
            return;
        }

        Application.Current.Resources.MergedDictionaries.Remove(_activeOverrides);
        _activeOverrides = null;
    }

    public static Color? ExtractSeedColor(byte[] imageBytes)
    {
        try
        {
            using var decoded = SKBitmap.Decode(imageBytes);
            if (decoded is null || decoded.Width <= 0 || decoded.Height <= 0)
            {
                return null;
            }

            const int sampleSize = 32;
            using var resized = decoded.Resize(new SKImageInfo(sampleSize, sampleSize), SKSamplingOptions.Default) ?? decoded;

            // Bucket quantized hues (36 buckets of 10 degrees each) weighted by chroma & mid-tone preference.
            const int bucketCount = 36;
            Span<double> bucketWeight = stackalloc double[bucketCount];
            Span<double> bucketR = stackalloc double[bucketCount];
            Span<double> bucketG = stackalloc double[bucketCount];
            Span<double> bucketB = stackalloc double[bucketCount];

            for (var y = 0; y < resized.Height; y++)
            {
                for (var x = 0; x < resized.Width; x++)
                {
                    var px = resized.GetPixel(x, y);
                    if (px.Alpha < 180)
                    {
                        continue;
                    }

                    RgbToHsl(px.Red, px.Green, px.Blue, out var h, out var s, out var l);

                    // Ignore near-black, near-white, and desaturated grays.
                    if (l is < 0.14 or > 0.86 || s < 0.16)
                    {
                        continue;
                    }

                    var lightnessWeight = 1.0 - Math.Abs(l - 0.5) * 1.4;
                    var weight = (s * s) * Math.Max(0.15, lightnessWeight);
                    var bucket = Math.Clamp((int)(h / 10.0), 0, bucketCount - 1);

                    bucketWeight[bucket] += weight;
                    bucketR[bucket] += px.Red * weight;
                    bucketG[bucket] += px.Green * weight;
                    bucketB[bucket] += px.Blue * weight;
                }
            }

            var bestBucket = -1;
            var bestScore = 0.0;
            for (var i = 0; i < bucketCount; i++)
            {
                // Include mild neighbor cohesion so split hues still win accurately.
                var prev = bucketWeight[(i + bucketCount - 1) % bucketCount];
                var next = bucketWeight[(i + 1) % bucketCount];
                var score = bucketWeight[i] + 0.35 * (prev + next);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestBucket = i;
                }
            }

            if (bestBucket < 0 || bucketWeight[bestBucket] < 0.25)
            {
                return null;
            }

            var w = bucketWeight[bestBucket];
            var r = (byte)Math.Clamp(Math.Round(bucketR[bestBucket] / w), 0, 255);
            var g = (byte)Math.Clamp(Math.Round(bucketG[bestBucket] / w), 0, 255);
            var b = (byte)Math.Clamp(Math.Round(bucketB[bestBucket] / w), 0, 255);
            return Color.FromRgb(r, g, b);
        }
        catch
        {
            return null;
        }
    }

    public static DynamicPalette GeneratePalette(Color seed)
    {
        RgbToHsl(seed.R, seed.G, seed.B, out var h, out var s, out _);

        var primarySat = Math.Clamp(s, 0.38, 0.78);
        var secondaryHue = (h + 18.0) % 360.0;
        var secondarySat = Math.Clamp(primarySat * 0.42, 0.14, 0.38);
        var tertiaryHue = (h + 58.0) % 360.0;
        var tertiarySat = Math.Clamp(primarySat * 0.56, 0.24, 0.52);
        var neutralSat = Math.Clamp(primarySat * 0.16, 0.04, 0.12);

        // Dark scheme (M3 tonal roles)
        var darkPrimary = FromHsl(h, primarySat, 0.78);
        var darkOnPrimary = EnsureContrast(FromHsl(h, primarySat, 0.16), darkPrimary, 4.5);
        var darkPrimaryContainer = FromHsl(h, primarySat * 0.85, 0.28);
        var darkOnPrimaryContainer = EnsureContrast(FromHsl(h, primarySat * 0.55, 0.91), darkPrimaryContainer, 4.5);
        var darkPrimaryFill = FromHsl(h, primarySat * 0.9, 0.42);
        var darkOnPrimaryFill = EnsureContrast(Colors.White, darkPrimaryFill, 4.5);

        var darkSecondary = FromHsl(secondaryHue, secondarySat, 0.79);
        var darkOnSecondary = EnsureContrast(FromHsl(secondaryHue, secondarySat, 0.17), darkSecondary, 4.5);
        var darkSecondaryContainer = FromHsl(secondaryHue, secondarySat * 0.9, 0.27);
        var darkOnSecondaryContainer = EnsureContrast(FromHsl(secondaryHue, secondarySat * 0.6, 0.90), darkSecondaryContainer, 4.5);

        var darkTertiary = FromHsl(tertiaryHue, tertiarySat, 0.80);
        var darkOnTertiary = EnsureContrast(FromHsl(tertiaryHue, tertiarySat, 0.17), darkTertiary, 4.5);
        var darkTertiaryContainer = FromHsl(tertiaryHue, tertiarySat * 0.8, 0.29);
        var darkOnTertiaryContainer = EnsureContrast(FromHsl(tertiaryHue, tertiarySat * 0.5, 0.92), darkTertiaryContainer, 4.5);

        var darkSurfaceContainerLowest = FromHsl(h, neutralSat, 0.045);
        var darkSurfaceContainerLow = FromHsl(h, neutralSat, 0.085);
        var darkSurfaceContainer = FromHsl(h, neutralSat, 0.115);
        var darkSurfaceContainerHigh = FromHsl(h, neutralSat, 0.155);
        var darkSurfaceContainerHighest = FromHsl(h, neutralSat, 0.20);
        var darkBackground = FromHsl(h, neutralSat, 0.055);
        var darkOnSurface = EnsureContrast(FromHsl(h, neutralSat * 0.5, 0.92), darkSurfaceContainerHighest, 4.5);
        var darkOnSurfaceVariant = EnsureContrast(FromHsl(h, neutralSat * 0.6, 0.78), darkSurfaceContainerHighest, 4.5);

        var darkColors = new Dictionary<string, Color>
        {
            ["PrimaryColor"] = darkPrimary,
            ["OnPrimaryColor"] = darkOnPrimary,
            ["PrimaryContainerColor"] = darkPrimaryContainer,
            ["OnPrimaryContainerColor"] = darkOnPrimaryContainer,
            ["PrimaryFillColor"] = darkPrimaryFill,
            ["OnPrimaryFillColor"] = darkOnPrimaryFill,
            ["SecondaryColor"] = darkSecondary,
            ["OnSecondaryColor"] = darkOnSecondary,
            ["SecondaryContainerColor"] = darkSecondaryContainer,
            ["OnSecondaryContainerColor"] = darkOnSecondaryContainer,
            ["TertiaryColor"] = darkTertiary,
            ["OnTertiaryColor"] = darkOnTertiary,
            ["TertiaryContainerColor"] = darkTertiaryContainer,
            ["OnTertiaryContainerColor"] = darkOnTertiaryContainer,
            ["InversePrimaryColor"] = FromHsl(h, primarySat * 0.9, 0.36),
            ["SurfaceTintColor"] = darkPrimary,
            ["AccentColor"] = darkPrimary,
            ["AccentStrongColor"] = darkSecondary,
            ["OnSurfaceColor"] = darkOnSurface,
            ["OnSurfaceVariantColor"] = darkOnSurfaceVariant,
            ["SurfaceContainerLowestColor"] = darkSurfaceContainerLowest,
            ["SurfaceContainerLowColor"] = darkSurfaceContainerLow,
            ["SurfaceContainerColor"] = darkSurfaceContainer,
            ["SurfaceContainerHighColor"] = darkSurfaceContainerHigh,
            ["SurfaceContainerHighestColor"] = darkSurfaceContainerHighest,
            ["BackgroundColor"] = darkBackground,
            ["SurfaceColor"] = darkBackground,
        };

        // Light scheme (M3 tonal roles)
        var lightPrimary = FromHsl(h, primarySat * 0.92, 0.36);
        var lightOnPrimary = EnsureContrast(Colors.White, lightPrimary, 4.5);
        var lightPrimaryContainer = FromHsl(h, primarySat * 0.72, 0.89);
        var lightOnPrimaryContainer = EnsureContrast(FromHsl(h, primarySat * 0.9, 0.16), lightPrimaryContainer, 4.5);
        var lightPrimaryFill = FromHsl(h, primarySat * 0.92, 0.38);
        var lightOnPrimaryFill = EnsureContrast(Colors.White, lightPrimaryFill, 4.5);

        var lightSecondary = FromHsl(secondaryHue, secondarySat * 0.95, 0.38);
        var lightOnSecondary = EnsureContrast(Colors.White, lightSecondary, 4.5);
        var lightSecondaryContainer = FromHsl(secondaryHue, secondarySat * 0.75, 0.88);
        var lightOnSecondaryContainer = EnsureContrast(FromHsl(secondaryHue, secondarySat, 0.15), lightSecondaryContainer, 4.5);

        var lightTertiary = FromHsl(tertiaryHue, tertiarySat * 0.9, 0.36);
        var lightOnTertiary = EnsureContrast(Colors.White, lightTertiary, 4.5);
        var lightTertiaryContainer = FromHsl(tertiaryHue, tertiarySat * 0.75, 0.89);
        var lightOnTertiaryContainer = EnsureContrast(FromHsl(tertiaryHue, tertiarySat, 0.16), lightTertiaryContainer, 4.5);

        var lightSurfaceContainerLowest = Colors.White;
        var lightSurfaceContainerLow = FromHsl(h, neutralSat, 0.965);
        var lightSurfaceContainer = FromHsl(h, neutralSat, 0.94);
        var lightSurfaceContainerHigh = FromHsl(h, neutralSat, 0.91);
        var lightSurfaceContainerHighest = FromHsl(h, neutralSat, 0.875);
        var lightBackground = FromHsl(h, neutralSat, 0.975);
        var lightOnSurface = EnsureContrast(FromHsl(h, neutralSat * 0.6, 0.12), lightSurfaceContainerHighest, 4.5);
        var lightOnSurfaceVariant = EnsureContrast(FromHsl(h, neutralSat * 0.7, 0.30), lightSurfaceContainerHighest, 4.5);

        var lightColors = new Dictionary<string, Color>
        {
            ["PrimaryColor"] = lightPrimary,
            ["OnPrimaryColor"] = lightOnPrimary,
            ["PrimaryContainerColor"] = lightPrimaryContainer,
            ["OnPrimaryContainerColor"] = lightOnPrimaryContainer,
            ["PrimaryFillColor"] = lightPrimaryFill,
            ["OnPrimaryFillColor"] = lightOnPrimaryFill,
            ["SecondaryColor"] = lightSecondary,
            ["OnSecondaryColor"] = lightOnSecondary,
            ["SecondaryContainerColor"] = lightSecondaryContainer,
            ["OnSecondaryContainerColor"] = lightOnSecondaryContainer,
            ["TertiaryColor"] = lightTertiary,
            ["OnTertiaryColor"] = lightOnTertiary,
            ["TertiaryContainerColor"] = lightTertiaryContainer,
            ["OnTertiaryContainerColor"] = lightOnTertiaryContainer,
            ["InversePrimaryColor"] = darkPrimary,
            ["SurfaceTintColor"] = lightPrimary,
            ["AccentColor"] = lightPrimary,
            ["AccentStrongColor"] = lightSecondary,
            ["OnSurfaceColor"] = lightOnSurface,
            ["OnSurfaceVariantColor"] = lightOnSurfaceVariant,
            ["SurfaceContainerLowestColor"] = lightSurfaceContainerLowest,
            ["SurfaceContainerLowColor"] = lightSurfaceContainerLow,
            ["SurfaceContainerColor"] = lightSurfaceContainer,
            ["SurfaceContainerHighColor"] = lightSurfaceContainerHigh,
            ["SurfaceContainerHighestColor"] = lightSurfaceContainerHighest,
            ["BackgroundColor"] = lightBackground,
            ["SurfaceColor"] = lightBackground,
        };

        return new DynamicPalette(seed, darkColors, lightColors);
    }

    public static double ContrastRatio(Color foreground, Color background)
    {
        var l1 = RelativeLuminance(foreground);
        var l2 = RelativeLuminance(background);
        var lighter = Math.Max(l1, l2);
        var darker = Math.Min(l1, l2);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double RelativeLuminance(Color c) => DominantColorExtractor.GetRelativeLuminance(c);

    public static Color EnsureContrast(Color preferred, Color background, double minRatio)
    {
        if (ContrastRatio(preferred, background) >= minRatio)
        {
            return preferred;
        }

        var whiteRatio = ContrastRatio(Colors.White, background);
        var darkText = Color.FromRgb(16, 16, 20);
        var darkRatio = ContrastRatio(darkText, background);
        if (whiteRatio >= darkRatio)
        {
            return Colors.White;
        }

        if (darkRatio >= minRatio)
        {
            return darkText;
        }

        var blackRatio = ContrastRatio(Colors.Black, background);
        return blackRatio >= minRatio ? Colors.Black : (whiteRatio >= blackRatio ? Colors.White : Colors.Black);
    }

    private static ResourceDictionary BuildOverrideDictionary(DynamicPalette palette)
    {
        var root = new ResourceDictionary();
        root.ThemeDictionaries[ThemeVariant.Dark] = BuildVariantDictionary(palette.DarkColors);
        root.ThemeDictionaries[ThemeVariant.Light] = BuildVariantDictionary(palette.LightColors);
        return root;
    }

    private static ResourceDictionary BuildVariantDictionary(Dictionary<string, Color> colors)
    {
        var dict = new ResourceDictionary();
        foreach (var (key, color) in colors)
        {
            dict[key] = color;
            if (key.EndsWith("Color", StringComparison.Ordinal))
            {
                var brushKey = key[..^5];
                dict[brushKey] = new SolidColorBrush(color);
            }
        }

        return dict;
    }

    private static void RgbToHsl(byte r, byte g, byte b, out double h, out double s, out double l)
    {
        var rf = r / 255.0;
        var gf = g / 255.0;
        var bf = b / 255.0;

        var max = Math.Max(rf, Math.Max(gf, bf));
        var min = Math.Min(rf, Math.Min(gf, bf));
        var delta = max - min;

        l = (max + min) / 2.0;

        if (delta < 1e-6)
        {
            h = 0;
            s = 0;
            return;
        }

        s = l > 0.5 ? delta / (2.0 - max - min) : delta / (max + min);

        if (Math.Abs(max - rf) < 1e-6)
        {
            h = ((gf - bf) / delta + (gf < bf ? 6.0 : 0.0)) * 60.0;
        }
        else if (Math.Abs(max - gf) < 1e-6)
        {
            h = ((bf - rf) / delta + 2.0) * 60.0;
        }
        else
        {
            h = ((rf - gf) / delta + 4.0) * 60.0;
        }
    }

    private static Color FromHsl(double h, double s, double l)
    {
        h = ((h % 360.0) + 360.0) % 360.0;
        s = Math.Clamp(s, 0.0, 1.0);
        l = Math.Clamp(l, 0.0, 1.0);

        var c = (1.0 - Math.Abs(2.0 * l - 1.0)) * s;
        var x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
        var m = l - c / 2.0;

        double r, g, b;
        if (h < 60) { r = c; g = x; b = 0; }
        else if (h < 120) { r = x; g = c; b = 0; }
        else if (h < 180) { r = 0; g = c; b = x; }
        else if (h < 240) { r = 0; g = x; b = c; }
        else if (h < 300) { r = x; g = 0; b = c; }
        else { r = c; g = 0; b = x; }

        return Color.FromRgb(
            (byte)Math.Clamp(Math.Round((r + m) * 255.0), 0, 255),
            (byte)Math.Clamp(Math.Round((g + m) * 255.0), 0, 255),
            (byte)Math.Clamp(Math.Round((b + m) * 255.0), 0, 255));
    }
}
