using System.ComponentModel;
using Avalonia.Media;

namespace SillyMIDI.Services;

public interface IArtworkColorService : INotifyPropertyChanged
{
    double FuzzinessThreshold { get; set; }
    double MinContrastRatio { get; set; }
    ArtworkColorSet ColorSetA { get; }
    ArtworkColorSet ColorSetB { get; }
    Color AccentColor { get; }
    IBrush AccentBrush { get; }
    ArtworkColorSlot ActiveSlot { get; }
    bool IsSlotAActive { get; }
    bool IsSlotBActive { get; }
    bool HasColors { get; }
    ArtworkColorSet ActiveColorSet { get; }
    ArtworkColorSet InactiveColorSet { get; }

    event Action<ArtworkColorSlot, ArtworkColorSet>? ColorsChanged;

    ArtworkColorSet? ExtractColors(byte[]? imageBytes, double? fuzzinessThreshold = null);
    ArtworkColorSet? ApplyFromImageBytes(byte[]? imageBytes, double? fuzzinessThreshold = null);
    void ApplyColorSet(ArtworkColorSet colorSet);
    void Clear();
}
