using Avalonia;

namespace SillyMIDI.Configuration;

public sealed record ResolvedWindowPlacement(
    double Width,
    double Height,
    PixelPoint? Position,
    bool IsMaximized);
