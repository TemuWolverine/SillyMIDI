using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.VisualTree;
using SillyMIDI.Configuration;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class MainWindow : Window
{
    private const double TitleBarHeight = 36;

    private readonly IAppConfigService? _configService;
    private readonly KeyboardShortcutService? _shortcuts;
    private readonly WindowPlacementTracker? _placementTracker;
    public bool AllowClose { get; set; }

    public MainWindow() : this(null)
    {
    }

    public MainWindow(IAppConfigService? configService)
    {
        _configService = configService;

        InitializeComponent();
        ApplyPlatformWindowIcon();
        UpdateContentMargin();
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnWindowPointerPressed, RoutingStrategies.Tunnel);

        if (_configService is not null)
        {
            _shortcuts = new KeyboardShortcutService(_configService);
            _placementTracker = new WindowPlacementTracker(
                this,
                _configService,
                WindowPlacementHelper.DefaultWidth,
                WindowPlacementHelper.DefaultHeight,
                c => c.WindowPlacement,
                (c, s) => c.WindowPlacement = s,
                shouldCancelClose: e =>
                {
                    if (!AllowClose && _configService.Current.CloseToTray && e.CloseReason == WindowCloseReason.WindowClosing)
                    {
                        e.Cancel = true;
                        Hide();
                        return true;
                    }

                    return false;
                });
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
            if (WindowState == WindowState.Minimized && _configService?.Current.MinimizeToTray == true)
            {
                Hide();
            }

            _placementTracker?.OnWindowStateChanged(WindowState);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _placementTracker?.Dispose();
        base.OnClosed(e);
    }

    private void OnWindowPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || !vm.IsAuthenticated)
        {
            return;
        }

        var kind = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
        switch (kind)
        {
            case PointerUpdateKind.XButton1Pressed when vm.CanGoBack:
                vm.GoBackCommand.Execute(null);
                e.Handled = true;
                break;
            case PointerUpdateKind.XButton2Pressed when vm.CanGoForward:
                vm.GoForwardCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || !vm.IsAuthenticated)
        {
            return;
        }

        var isTextInput = (e.Source as Visual)?.FindAncestorOfType<TextBox>(includeSelf: true) is not null;

        // Check user-customized keyboard shortcuts first.
        if (_configService?.Current.KeyboardShortcuts is { Count: > 0 } && _shortcuts is not null &&
            _shortcuts.Match(e, isTextInput) is { } matchedAction)
        {
            if (ExecuteShortcutAction(vm, matchedAction))
            {
                e.Handled = true;
                return;
            }
        }

        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        // Modified shortcuts (work even when focused inside text boxes, except Ctrl+Left/Right text selection).
        if (alt && !ctrl && !shift)
        {
            switch (e.Key)
            {
                case Key.Left when vm.CanGoBack:
                    vm.GoBackCommand.Execute(null);
                    e.Handled = true;
                    return;
                case Key.Right when vm.CanGoForward:
                    vm.GoForwardCommand.Execute(null);
                    e.Handled = true;
                    return;
            }
        }

        if (ctrl && !alt && !shift)
        {
            switch (e.Key)
            {
                case Key.F:
                    vm.OpenSearchCommand.Execute(null);
                    e.Handled = true;
                    return;
                case Key.L:
                    vm.ToggleNowPlayingLyricsCommand.Execute(null);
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
                case Key.Left when !isTextInput:
                    _ = vm.PlaybackBar.PreviousCommand.ExecuteAsync(null);
                    e.Handled = true;
                    return;
                case Key.Right when !isTextInput:
                    _ = vm.PlaybackBar.NextCommand.ExecuteAsync(null);
                    e.Handled = true;
                    return;
            }
        }

        if (isTextInput || ctrl || alt || shift)
        {
            return;
        }

        // Single-key shortcuts (ignored when typing in a TextBox).
        var isInteractiveControl = (e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is not null
                                   || (e.Source as Visual)?.FindAncestorOfType<Slider>(includeSelf: true) is not null
                                   || (e.Source as Visual)?.FindAncestorOfType<ComboBox>(includeSelf: true) is not null;

        switch (e.Key)
        {
            case Key.Escape when WindowState == WindowState.FullScreen:
                WindowState = WindowState.Normal;
                e.Handled = true;
                break;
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

    internal static bool ExecuteShortcutAction(MainWindowViewModel vm, KeyboardShortcutAction action)
    {
        switch (action)
        {
            case KeyboardShortcutAction.PlayPause:
                _ = vm.PlaybackBar.PlayPauseCommand.ExecuteAsync(null);
                return true;
            case KeyboardShortcutAction.SeekBack:
                _ = vm.PlaybackBar.SkipBack10Async();
                return true;
            case KeyboardShortcutAction.SeekForward:
                _ = vm.PlaybackBar.SkipForward10Async();
                return true;
            case KeyboardShortcutAction.VolumeUp:
                vm.AdjustVolume(5);
                return true;
            case KeyboardShortcutAction.VolumeDown:
                vm.AdjustVolume(-5);
                return true;
            case KeyboardShortcutAction.ToggleMute:
                _ = vm.PlaybackBar.ToggleMuteCommand.ExecuteAsync(null);
                return true;
            case KeyboardShortcutAction.NextTrack:
                _ = vm.PlaybackBar.NextCommand.ExecuteAsync(null);
                return true;
            case KeyboardShortcutAction.PreviousTrack:
                _ = vm.PlaybackBar.PreviousCommand.ExecuteAsync(null);
                return true;
            case KeyboardShortcutAction.FocusSearch:
                vm.OpenSearchCommand.Execute(null);
                return true;
            case KeyboardShortcutAction.ToggleMiniPlayer:
                if (vm.IsDesktopMiniPlayerActive)
                {
                    vm.ExpandFromCompactModeCommand.Execute(null);
                }
                else
                {
                    vm.PlaybackBar.OpenMiniPlayerCommand.Execute(null);
                }
                return true;
            case KeyboardShortcutAction.GoBack when vm.CanGoBack:
                vm.GoBackCommand.Execute(null);
                return true;
            default:
                return false;
        }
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
            Math.Max(offScreen.Top + TitleBarHeight, deco.Top),
            Math.Max(offScreen.Right, deco.Right),
            Math.Max(offScreen.Bottom, deco.Bottom));
    }
}
