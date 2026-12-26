using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.VisualTree;
using SillyMIDI.Configuration;
using SillyMIDI.Controls;

namespace SillyMIDI.Views;

public partial class MiniPlayerWindow : Window
{
    private const double DragRegionHeight = 48;
    private const double DefaultMiniWidth = 400;
    private const double DefaultMiniHeight = 720;

    private readonly WindowPlacementTracker? _placementTracker;

    public MiniPlayerWindow() : this(null)
    {
    }

    public MiniPlayerWindow(IAppConfigService? configService)
    {
        InitializeComponent();
        ApplyPlatformWindowIcon();
        UpdateContentMargin();
        WindowRoot.PointerPressed += OnWindowRootPointerPressed;

        if (configService is not null)
        {
            _placementTracker = new WindowPlacementTracker(
                this,
                configService,
                DefaultMiniWidth,
                DefaultMiniHeight,
                c => c.MiniPlayerPlacement,
                (c, s) => c.MiniPlayerPlacement = s);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == OffScreenMarginProperty || change.Property == WindowDecorationMarginProperty)
        {
            UpdateContentMargin();
        }
        else if (change.Property == WindowStateProperty)
        {
            _placementTracker?.OnWindowStateChanged(WindowState);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _placementTracker?.Dispose();
        base.OnClosed(e);
    }

    private void OnWindowRootPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed || point.Position.Y > DragRegionHeight)
        {
            return;
        }

        if (e.Source is Visual source && IsInteractiveControl(source))
        {
            return;
        }

        BeginMoveDrag(e);
    }

    private static bool IsInteractiveControl(Visual visual)
    {
        return visual.FindAncestorOfType<Button>(includeSelf: true) is not null
               || visual.FindAncestorOfType<ToggleButton>(includeSelf: true) is not null
               || visual.FindAncestorOfType<Slider>(includeSelf: true) is not null
               || visual.FindAncestorOfType<TextBox>(includeSelf: true) is not null
               || visual.FindAncestorOfType<ComboBox>(includeSelf: true) is not null
               || visual.FindAncestorOfType<ScrollBar>(includeSelf: true) is not null
               || visual.FindAncestorOfType<WaveformProgressBar>(includeSelf: true) is not null;
    }

    private void ApplyPlatformWindowIcon()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var iconStream = AssetLoader.Open(new Uri("avares://SillyMIDI.Core/Assets/logo.ico"));
        Icon = new WindowIcon(iconStream);
    }

    private void UpdateContentMargin()
    {
        if (WindowRoot is null)
        {
            return;
        }

        var offScreen = OffScreenMargin;
        var deco = WindowDecorationMargin;
        WindowRoot.Margin = new Thickness(
            Math.Max(offScreen.Left, deco.Left),
            offScreen.Top,
            Math.Max(offScreen.Right, deco.Right),
            Math.Max(offScreen.Bottom, deco.Bottom));
    }
}
