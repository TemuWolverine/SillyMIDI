using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.VisualTree;
using SillyMIDI.Configuration;
using SillyMIDI.Controls;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class MiniPlayerWindow : Window
{
    private const double DragRegionHeight = 48;
    private const double DefaultMiniWidth = 400;
    private const double DefaultMiniHeight = 720;

    private readonly IAppConfigService? _configService;
    private readonly KeyboardShortcutService? _shortcuts;
    private readonly WindowPlacementTracker? _placementTracker;

    public MiniPlayerWindow() : this(null)
    {
    }

    public MiniPlayerWindow(IAppConfigService? configService)
    {
        _configService = configService;

        InitializeComponent();
        ApplyPlatformWindowIcon();
        UpdateContentMargin();
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        WindowRoot.PointerPressed += OnWindowRootPointerPressed;

        if (_configService is not null)
        {
            _shortcuts = new KeyboardShortcutService(_configService);
            _placementTracker = new WindowPlacementTracker(
                this,
                _configService,
                DefaultMiniWidth,
                DefaultMiniHeight,
                c => c.MiniPlayerPlacement,
                (c, s) => c.MiniPlayerPlacement = s);
        }
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || !vm.IsAuthenticated)
        {
            return;
        }

        var isTextInput = (e.Source as Visual)?.FindAncestorOfType<TextBox>(includeSelf: true) is not null;

        if (_configService?.Current.KeyboardShortcuts is { Count: > 0 } && _shortcuts is not null &&
            _shortcuts.Match(e, isTextInput) is { } matchedAction &&
            MainWindow.ExecuteShortcutAction(vm, matchedAction))
        {
            e.Handled = true;
            return;
        }

        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        if (ctrl && !alt && !shift)
        {
            switch (e.Key)
            {
                case Key.Left when !isTextInput:
                    _ = vm.PlaybackBar.PreviousCommand.ExecuteAsync(null);
                    e.Handled = true;
                    return;
                case Key.Right when !isTextInput:
                    _ = vm.PlaybackBar.NextCommand.ExecuteAsync(null);
                    e.Handled = true;
                    return;
                case Key.S:
                    _ = vm.PlaybackBar.ToggleShuffleCommand.ExecuteAsync(null);
                    e.Handled = true;
                    return;
                case Key.R:
                    _ = vm.PlaybackBar.CycleRepeatCommand.ExecuteAsync(null);
                    e.Handled = true;
                    return;
            }
        }

        if (isTextInput || ctrl || alt || shift)
        {
            return;
        }

        var isInteractiveControl = (e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is not null
                                   || (e.Source as Visual)?.FindAncestorOfType<Slider>(includeSelf: true) is not null
                                   || (e.Source as Visual)?.FindAncestorOfType<ComboBox>(includeSelf: true) is not null;

        switch (e.Key)
        {
            case Key.Space when !isInteractiveControl:
                _ = vm.PlaybackBar.PlayPauseCommand.ExecuteAsync(null);
                e.Handled = true;
                break;
            case Key.M:
                _ = vm.PlaybackBar.ToggleMuteCommand.ExecuteAsync(null);
                e.Handled = true;
                break;
            case Key.Up when !isInteractiveControl:
                vm.AdjustVolume(5);
                e.Handled = true;
                break;
            case Key.Down when !isInteractiveControl:
                vm.AdjustVolume(-5);
                e.Handled = true;
                break;
            case Key.Left when !isInteractiveControl:
                _ = vm.PlaybackBar.SkipBack10Async();
                e.Handled = true;
                break;
            case Key.Right when !isInteractiveControl:
                _ = vm.PlaybackBar.SkipForward10Async();
                e.Handled = true;
                break;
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
