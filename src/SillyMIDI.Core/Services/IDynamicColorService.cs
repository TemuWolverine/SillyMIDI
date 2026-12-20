using Avalonia.Media;

namespace SillyMIDI.Services;

public interface IDynamicColorService
{
    Color? CurrentSeedColor { get; }

    void ApplyFromImageBytes(byte[]? imageBytes);
    void ApplySeedColor(Color seed);
    void ApplyPalette(DynamicPalette palette);
    void Clear();
}
