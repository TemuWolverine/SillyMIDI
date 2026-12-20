using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SillyMIDI.Services;

public sealed partial class ArtworkColorService : ObservableObject, IArtworkColorService
{
    public const double DefaultFuzzinessThreshold = DominantColorExtractor.DefaultColorSimilarityThreshold;
    public const double DefaultMinContrastRatio = DominantColorExtractor.DefaultMinContrastRatio;

    private ResourceDictionary? _activeResources;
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
    private ArtworkColorSet _colorSetA = ArtworkColorSet.Empty;

    [ObservableProperty]
    private ArtworkColorSet _colorSetB = ArtworkColorSet.Empty;

    [ObservableProperty]
    private Color _accentColor = Colors.White;

    [ObservableProperty]
    private IBrush _accentBrush = new SolidColorBrush(Colors.White);

    [ObservableProperty]
    private ArtworkColorSlot _activeSlot = ArtworkColorSlot.A;

    [ObservableProperty]
    private bool _hasColors;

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
            UpdateApplicationResources();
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
            UpdateApplicationResources();
            ActiveSlot = targetSlot;
        }
        else
        {
            // Keep Set B intact for cross-fade transitions while writing the new album to Set A.
            targetSlot = ArtworkColorSlot.A;
            ColorSetA = normalizedSet;
            AccentColor = accent;
            AccentBrush = new SolidColorBrush(accent);
            UpdateApplicationResources();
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

        if (_activeResources is not null && Application.Current is not null)
        {
            Application.Current.Resources.MergedDictionaries.Remove(_activeResources);
            _activeResources = null;
        }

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

    private void UpdateApplicationResources()
    {
        var app = Application.Current;
        if (app is null)
        {
            return;
        }

        var dict = new ResourceDictionary();
        WriteSlotResources(dict, "A", ColorSetA);
        WriteSlotResources(dict, "B", ColorSetB);
        dict["ArtworkAccentColor"] = AccentColor;
        dict["ArtworkAccentBrush"] = AccentBrush;

        if (_activeResources is not null)
        {
            app.Resources.MergedDictionaries.Remove(_activeResources);
        }

        _activeResources = dict;
        app.Resources.MergedDictionaries.Add(dict);
    }

    private static void WriteSlotResources(ResourceDictionary dict, string slotKey, ArtworkColorSet set)
    {
        dict[$"ArtworkColor{slotKey}1"] = set.Primary;
        dict[$"ArtworkColor{slotKey}2"] = set.Secondary;
        dict[$"ArtworkColor{slotKey}3"] = set.Tertiary;
        dict[$"ArtworkAverageColor{slotKey}"] = set.Average;
        dict[$"ArtworkAccentColor{slotKey}"] = set.Accent;

        dict[$"ArtworkBrush{slotKey}1"] = new SolidColorBrush(set.Primary);
        dict[$"ArtworkBrush{slotKey}2"] = new SolidColorBrush(set.Secondary);
        dict[$"ArtworkBrush{slotKey}3"] = new SolidColorBrush(set.Tertiary);
        dict[$"ArtworkAverageBrush{slotKey}"] = new SolidColorBrush(set.Average);
    }
}
