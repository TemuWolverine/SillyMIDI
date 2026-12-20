using Avalonia;
using SillyMIDI.Configuration;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class WindowPlacementHelperTests
{
    [Fact]
    public void Resolve_ReturnsDefaultsAndNullPosition_WhenSavedIsNullOrInvalid()
    {
        IReadOnlyList<PixelRect> screens = [new PixelRect(0, 0, 1920, 1080)];

        var nullResult = WindowPlacementHelper.Resolve(null, screens);
        Assert.Equal(WindowPlacementHelper.DefaultWidth, nullResult.Width);
        Assert.Equal(WindowPlacementHelper.DefaultHeight, nullResult.Height);
        Assert.Null(nullResult.Position);
        Assert.False(nullResult.IsMaximized);

        var invalidSize = new WindowPlacementSettings
        {
            Width = 200,
            Height = double.NaN
        };
        var invalidResult = WindowPlacementHelper.Resolve(invalidSize, screens);
        Assert.Equal(WindowPlacementHelper.DefaultWidth, invalidResult.Width);
        Assert.Equal(WindowPlacementHelper.DefaultHeight, invalidResult.Height);
        Assert.Null(invalidResult.Position);
    }

    [Fact]
    public void Resolve_PreservesValidPositionAndSize_AcrossMultiMonitorScreens()
    {
        IReadOnlyList<PixelRect> screens =
        [
            new PixelRect(0, 0, 1920, 1080),
            new PixelRect(1920, 0, 1920, 1080)
        ];

        var saved = new WindowPlacementSettings
        {
            X = 2100,
            Y = 120,
            Width = 1400,
            Height = 900,
            IsMaximized = true
        };

        var resolved = WindowPlacementHelper.Resolve(saved, screens);
        Assert.Equal(1400, resolved.Width);
        Assert.Equal(900, resolved.Height);
        Assert.Equal(new PixelPoint(2100, 120), resolved.Position);
        Assert.True(resolved.IsMaximized);
    }

    [Fact]
    public void Resolve_DropsPositionToCentered_WhenMonitorDisconnectedOrMinimizedSentinel()
    {
        IReadOnlyList<PixelRect> screens = [new PixelRect(0, 0, 1600, 900)];

        var disconnected = new WindowPlacementSettings
        {
            X = 2500,
            Y = 100,
            Width = 1800,
            Height = 1000,
            IsMaximized = false
        };

        var disconnectedResult = WindowPlacementHelper.Resolve(disconnected, screens);
        Assert.Null(disconnectedResult.Position);
        Assert.Equal(1600, disconnectedResult.Width);
        Assert.Equal(900, disconnectedResult.Height);

        var minimizedSentinel = new WindowPlacementSettings
        {
            X = -32000,
            Y = -32000,
            Width = 1200,
            Height = 800
        };

        var sentinelResult = WindowPlacementHelper.Resolve(minimizedSentinel, screens);
        Assert.Null(sentinelResult.Position);
        Assert.Equal(1200, sentinelResult.Width);
        Assert.Equal(800, sentinelResult.Height);
    }
}
