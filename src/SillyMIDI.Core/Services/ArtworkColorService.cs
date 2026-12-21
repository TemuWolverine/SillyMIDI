using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SillyMIDI.Services;

public sealed partial class ArtworkColorService : ObservableObject, IArtworkColorService
{
    public const double DefaultFuzzinessThreshold = DominantColorExtractor.DefaultColorSimilarityThreshold;
    public const double DefaultMinContrastRatio = DominantColorExtractor.DefaultMinContrastRatio;

    private double _fuzzinessThreshold = DefaultFuzzinessThreshold;
    private double _minContrastRatio = DefaultMinContrastRatio;

    public double FuzzinessThreshold
    {
        get => _fuzzinessThreshold;
        set
        {
            if (double.IsNaN(value) || value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "Fuzziness threshold must be a non-negative number.");
            }

            SetProperty(ref _fuzzinessThreshold, value);
        }
    }

    public double MinContrastRatio
    {
        get => _minContrastRatio;
        set
        {
            if (double.IsNaN(value) || value < 1.0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "Minimum contrast ratio must be at least 1.0.");
            }

            SetProperty(ref _minContrastRatio, value);
        }
    }

    [ObservableProperty]
    public partial ArtworkColorSet ColorSetA { get; set; } = ArtworkColorSet.Empty;

    [ObservableProperty]
    public partial ArtworkColorSet ColorSetB { get; set; } = ArtworkColorSet.Empty;

    [ObservableProperty]
    public partial Color AccentColor { get; set; } = Colors.White;

    [ObservableProperty]
    public partial IBrush AccentBrush { get; set; } = new SolidColorBrush(Colors.White);

    [ObservableProperty]
    public partial ArtworkColorSlot ActiveSlot { get; set; } = ArtworkColorSlot.A;

    [ObservableProperty]
    public partial bool HasColors { get; set; }

    public bool IsSlotAActive => HasColors && ActiveSlot == ArtworkColorSlot.A;
    public bool IsSlotBActive => HasColors && ActiveSlot == ArtworkColorSlot.B;
    public ArtworkColorSet ActiveColorSet => ActiveSlot == ArtworkColorSlot.A ? ColorSetA : ColorSetB;
    public ArtworkColorSet InactiveColorSet => ActiveSlot == ArtworkColorSlot.A ? ColorSetB : ColorSetA;

    public event Action<ArtworkColorSlot, ArtworkColorSet>? ColorsChanged;

    partial void OnColorSetAChanged(ArtworkColorSet value)
    {
        OnPropertyChanged(nameof(ActiveColorSet));
        OnPropertyChanged(nameof(InactiveColorSet));
    }

    partial void OnColorSetBChanged(ArtworkColorSet value)
    {
        OnPropertyChanged(nameof(ActiveColorSet));
        OnPropertyChanged(nameof(InactiveColorSet));
    }

    partial void OnActiveSlotChanged(ArtworkColorSlot value)
    {
        OnPropertyChanged(nameof(IsSlotAActive));
        OnPropertyChanged(nameof(IsSlotBActive));
        OnPropertyChanged(nameof(ActiveColorSet));
        OnPropertyChanged(nameof(InactiveColorSet));
    }

    partial void OnHasColorsChanged(bool value)
    {
        OnPropertyChanged(nameof(IsSlotAActive));
        OnPropertyChanged(nameof(IsSlotBActive));
    }

    public ArtworkColorSet? ExtractColors(byte[]? imageBytes, double? fuzzinessThreshold = null)
    {
        if (imageBytes is null || imageBytes.Length == 0)
        {
            return null;
        }

        var threshold = fuzzinessThreshold ?? FuzzinessThreshold;
        if (double.IsNaN(threshold) || threshold < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fuzzinessThreshold), "Fuzziness threshold must be a non-negative number.");
        }

        return DominantColorExtractor.ExtractFromImageBytes(
            imageBytes,
            DominantColorExtractor.DefaultSampleSize,
            MinContrastRatio,
            (int)Math.Round(threshold),
            maxColors: 3);
    }

    public ArtworkColorSet? ApplyFromImageBytes(byte[]? imageBytes, double? fuzzinessThreshold = null)
    {
        var colorSet = ExtractColors(imageBytes, fuzzinessThreshold);
        if (colorSet is null || colorSet.IsEmpty)
        {
            Clear();
            return null;
        }

        ApplyColorSet(colorSet);
        return colorSet;
    }

    public void ApplyColorSet(ArtworkColorSet colorSet)
    {
        ArgumentNullException.ThrowIfNull(colorSet);

        if (colorSet.IsEmpty)
        {
            Clear();
            return;
        }

        if (HasColors && ActiveColorSet.HasSameColors(colorSet))
        {
            return;
        }

        var accent = colorSet.Accent.A > 0
            ? colorSet.Accent
            : DominantColorExtractor.GetTriadColor(colorSet.Tertiary);
        var normalizedSet = colorSet.Accent.A > 0 ? colorSet : colorSet with { Accent = accent };

        ArtworkColorSlot targetSlot;
        if (!HasColors)
        {
            targetSlot = ArtworkColorSlot.A;
            ColorSetA = normalizedSet;
            AccentColor = accent;
            AccentBrush = new SolidColorBrush(accent);
            ActiveSlot = targetSlot;
            HasColors = true;
        }
        else if (ActiveSlot == ArtworkColorSlot.A)
        {
            // Keep Set A intact for cross-fade transitions while writing the new album to Set B.
            targetSlot = ArtworkColorSlot.B;
            ColorSetB = normalizedSet;
            AccentColor = accent;
            AccentBrush = new SolidColorBrush(accent);
            ActiveSlot = targetSlot;
        }
        else
        {
            // Keep Set B intact for cross-fade transitions while writing the new album to Set A.
            targetSlot = ArtworkColorSlot.A;
            ColorSetA = normalizedSet;
            AccentColor = accent;
            AccentBrush = new SolidColorBrush(accent);
            ActiveSlot = targetSlot;
        }

        ColorsChanged?.Invoke(targetSlot, normalizedSet);
    }

    public void Clear()
    {
        HasColors = false;
        ColorSetA = ArtworkColorSet.Empty;
        ColorSetB = ArtworkColorSet.Empty;
        AccentColor = Colors.White;
        AccentBrush = new SolidColorBrush(Colors.White);
        ActiveSlot = ArtworkColorSlot.A;

        ColorsChanged?.Invoke(ActiveSlot, ArtworkColorSet.Empty);
    }

    public static ArtworkColorSet? ExtractDominantColors(
        byte[] imageBytes,
        double fuzzinessThreshold = DefaultFuzzinessThreshold,
        int maxColors = 3)
    {
        if (double.IsNaN(fuzzinessThreshold) || fuzzinessThreshold < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fuzzinessThreshold), "Fuzziness threshold must be a non-negative number.");
        }

        return DominantColorExtractor.ExtractFromImageBytes(
            imageBytes,
            DominantColorExtractor.DefaultSampleSize,
            DefaultMinContrastRatio,
            (int)Math.Round(fuzzinessThreshold),
            maxColors);
    }
}
