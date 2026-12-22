using SillyMIDI.Services;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class DynamicColorServiceTests
{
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
