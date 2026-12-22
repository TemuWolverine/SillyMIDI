using SillyMIDI.Services;
using SkiaSharp;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class DynamicColorServiceTests
{
    private static byte[] CreateSolidPng(byte r, byte g, byte b)
    {
        using var bitmap = new SKBitmap(32, 32);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(new SKColor(r, g, b));
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Fact]
    public void ExtractSeedColor_DetectsVibrantColor_AndRejectsGrayscale()
    {
        var vibrant = CreateSolidPng(220, 48, 82);
        var seed = DynamicColorService.ExtractSeedColor(vibrant);
        Assert.NotNull(seed);
        Assert.True(seed.Value.R > seed.Value.G);

        var gray = CreateSolidPng(120, 120, 120);
        Assert.Null(DynamicColorService.ExtractSeedColor(gray));
    }

    [Theory]
    [InlineData(220, 48, 82)]
    [InlineData(30, 144, 255)]
    [InlineData(46, 204, 113)]
    [InlineData(245, 196, 48)]
    [InlineData(242, 240, 220)] // Cream / off-white artwork
    [InlineData(59, 34, 20)]    // Very dark brown artwork
    public void GeneratePalette_MaintainsWcagContrastForKeyRoles(byte r, byte g, byte b)
    {
        var palette = DynamicColorService.GeneratePalette(Avalonia.Media.Color.FromRgb(r, g, b));

        Assert.True(DynamicColorService.ContrastRatio(palette.DarkColors["OnPrimaryColor"], palette.DarkColors["PrimaryColor"]) >= 4.5);
        Assert.True(DynamicColorService.ContrastRatio(palette.DarkColors["OnPrimaryContainerColor"], palette.DarkColors["PrimaryContainerColor"]) >= 4.5);
        Assert.True(DynamicColorService.ContrastRatio(palette.DarkColors["OnSurfaceColor"], palette.DarkColors["SurfaceContainerColor"]) >= 4.5);
        Assert.True(DynamicColorService.ContrastRatio(palette.DarkColors["OnSurfaceColor"], palette.DarkColors["SurfaceContainerHighestColor"]) >= 4.5);
        Assert.True(DynamicColorService.ContrastRatio(palette.DarkColors["OnSurfaceVariantColor"], palette.DarkColors["SurfaceContainerColor"]) >= 4.5);
        Assert.True(DynamicColorService.ContrastRatio(palette.LightColors["OnPrimaryColor"], palette.LightColors["PrimaryColor"]) >= 4.5);
        Assert.True(DynamicColorService.ContrastRatio(palette.LightColors["OnPrimaryContainerColor"], palette.LightColors["PrimaryContainerColor"]) >= 4.5);
        Assert.True(DynamicColorService.ContrastRatio(palette.LightColors["OnSurfaceColor"], palette.LightColors["SurfaceContainerColor"]) >= 4.5);
        Assert.True(DynamicColorService.ContrastRatio(palette.LightColors["OnSurfaceColor"], palette.LightColors["SurfaceContainerHighestColor"]) >= 4.5);
        Assert.True(DynamicColorService.ContrastRatio(palette.LightColors["OnSurfaceVariantColor"], palette.LightColors["SurfaceContainerColor"]) >= 4.5);
    }

    [Fact]
    public void EnsureContrast_DefaultsToWhite_WhenDarkTextLacksContrastOnDarkBackground()
    {
        var darkBackground = Avalonia.Media.Color.FromRgb(32, 30, 24);
        var tooDarkText = Avalonia.Media.Color.FromRgb(42, 38, 28);

        var result = DynamicColorService.EnsureContrast(tooDarkText, darkBackground, 4.5);

        Assert.Equal(Avalonia.Media.Colors.White, result);
    }
}
