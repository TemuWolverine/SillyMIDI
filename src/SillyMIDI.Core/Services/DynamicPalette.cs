using Avalonia.Media;

namespace SillyMIDI.Services;

public sealed record DynamicPalette(
    Color Seed,
    Dictionary<string, Color> DarkColors,
    Dictionary<string, Color> LightColors);
