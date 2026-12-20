using Avalonia;

namespace SillyMIDI.Configuration;

public static class WindowPlacementHelper
{
    public const double DefaultWidth = 1256;
    public const double DefaultHeight = 820;
    public const double MinValidWidth = 900;
    public const double MinValidHeight = 600;
    private const int SentinelCoordinateLimit = -10000;

    public static bool IsValidPosition(PixelPoint position)
        => position.X > SentinelCoordinateLimit && position.Y > SentinelCoordinateLimit;

    public static ResolvedWindowPlacement Resolve(
        WindowPlacementSettings? saved,
        IReadOnlyList<PixelRect> screenWorkingAreas,
        double scaling = 1.0,
        double defaultWidth = DefaultWidth,
        double defaultHeight = DefaultHeight,
        double minWidth = MinValidWidth,
        double minHeight = MinValidHeight)
    {
        var safeScale = scaling > 0 && !double.IsNaN(scaling) && !double.IsInfinity(scaling) ? scaling : 1.0;

        var width = saved?.Width is double sw && double.IsFinite(sw) && sw >= minWidth
            ? sw
            : defaultWidth;
        var height = saved?.Height is double sh && double.IsFinite(sh) && sh >= minHeight
            ? sh
            : defaultHeight;

        var isMaximized = saved?.IsMaximized ?? false;
        PixelPoint? candidatePos = saved?.X is int sx && saved.Y is int sy &&
                                   sx > SentinelCoordinateLimit && sy > SentinelCoordinateLimit
            ? new PixelPoint(sx, sy)
            : null;

        if (screenWorkingAreas.Count == 0)
        {
            return new ResolvedWindowPlacement(width, height, candidatePos, isMaximized);
        }

        if (candidatePos is { } pos)
        {
            var widthPx = Math.Max(1, (int)Math.Round(width * safeScale));
            var heightPx = Math.Max(1, (int)Math.Round(height * safeScale));
            var windowRect = new PixelRect(pos.X, pos.Y, widthPx, heightPx);
            var minOverlapW = Math.Min(100, widthPx);
            var minOverlapH = Math.Min(50, heightPx);

            for (var i = 0; i < screenWorkingAreas.Count; i++)
            {
                var area = screenWorkingAreas[i];
                var overlap = windowRect.Intersect(area);
                if (overlap.Width >= minOverlapW && overlap.Height >= minOverlapH)
                {
                    var (clampedW, clampedH) = ClampToArea(width, height, area, safeScale, minWidth, minHeight);
                    return new ResolvedWindowPlacement(clampedW, clampedH, pos, isMaximized);
                }
            }
        }

        var (fallbackW, fallbackH) = ClampToArea(width, height, screenWorkingAreas[0], safeScale, minWidth, minHeight);
        return new ResolvedWindowPlacement(fallbackW, fallbackH, null, isMaximized);
    }

    private static (double Width, double Height) ClampToArea(
        double width,
        double height,
        PixelRect area,
        double scaling,
        double minWidth,
        double minHeight)
    {
        var maxW = area.Width / scaling;
        var maxH = area.Height / scaling;

        var clampedW = maxW >= minWidth ? Math.Clamp(width, minWidth, maxW) : Math.Min(width, maxW);
        var clampedH = maxH >= minHeight ? Math.Clamp(height, minHeight, maxH) : Math.Min(height, maxH);
        return (Math.Max(1, clampedW), Math.Max(1, clampedH));
    }
}
