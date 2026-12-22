using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class PlaybackBarView : UserControl
{
    private const double VolumeWheelStep = 5;
    private const double CompactPlayerPickerBreakpoint = 1120;

    private readonly DispatcherTimer _volumePopupCloseTimer;
    private bool _isPointerOverVolumeButton;
    private bool _isPointerOverVolumePopup;
    private bool _isDraggingVolumeSlider;

    public PlaybackBarView()
    {
        InitializeComponent();

        _volumePopupCloseTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(180)
        };
        _volumePopupCloseTimer.Tick += OnVolumePopupCloseTimerTick;

        VolumeVerticalSlider.AddHandler(PointerPressedEvent, OnVolumeSliderPointerPressed, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        VolumeVerticalSlider.AddHandler(PointerReleasedEvent, OnVolumeSliderPointerReleased, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        VolumeVerticalSlider.AddHandler(PointerCaptureLostEvent, OnVolumeSliderPointerCaptureLost, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += OnSizeChanged;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        ApplyWidthBrackets(Bounds.Width);
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width > 0)
        {
            ApplyWidthBrackets(e.NewSize.Width);
        }
    }

    private void ApplyWidthBrackets(double width)
    {
        var compactPlayerPicker = width < CompactPlayerPickerBreakpoint;
        PlayerPickerLabel.IsVisible = !compactPlayerPicker;
        PlayerPickerButton.Padding = compactPlayerPicker
            ? new Thickness(10)
            : new Thickness(12, 6);
    }

    private void OnVolumeSliderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _isDraggingVolumeSlider = true;
        OpenVolumePopup();
    }

    private void OnVolumeSliderPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _isDraggingVolumeSlider = false;
        ScheduleVolumePopupClose();
    }

    private void OnVolumeSliderPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _isDraggingVolumeSlider = false;
        ScheduleVolumePopupClose();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        _volumePopupCloseTimer.Stop();
        _isPointerOverVolumeButton = false;
        _isPointerOverVolumePopup = false;
        _isDraggingVolumeSlider = false;
        VolumePopup.IsOpen = false;
    }

    private void OnVolumeButtonPointerEntered(object? sender, PointerEventArgs e)
    {
        _isPointerOverVolumeButton = true;
        OpenVolumePopup();
    }

    private void OnVolumeButtonPointerExited(object? sender, PointerEventArgs e)
    {
        _isPointerOverVolumeButton = false;
        ScheduleVolumePopupClose();
    }

    private void OnVolumePopupPointerEntered(object? sender, PointerEventArgs e)
    {
        _isPointerOverVolumePopup = true;
        OpenVolumePopup();
    }

    private void OnVolumePopupPointerExited(object? sender, PointerEventArgs e)
    {
        _isPointerOverVolumePopup = false;
        ScheduleVolumePopupClose();
    }

    private void OnVolumePointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (DataContext is not PlaybackBarViewModel vm || Math.Abs(e.Delta.Y) < double.Epsilon)
        {
            return;
        }

        var delta = e.Delta.Y > 0 ? VolumeWheelStep : -VolumeWheelStep;
        vm.VolumeLevel = Math.Clamp(vm.VolumeLevel + delta, 0, 100);
        OpenVolumePopup();
        e.Handled = true;
    }

    private void OpenVolumePopup()
    {
        _volumePopupCloseTimer.Stop();
        if (!VolumePopup.IsOpen)
        {
            VolumePopup.IsOpen = true;
        }
    }

    private void ScheduleVolumePopupClose()
    {
        if (_isPointerOverVolumeButton || _isPointerOverVolumePopup || _isDraggingVolumeSlider)
        {
            return;
        }

        _volumePopupCloseTimer.Stop();
        _volumePopupCloseTimer.Start();
    }

    private void OnVolumePopupCloseTimerTick(object? sender, EventArgs e)
    {
        _volumePopupCloseTimer.Stop();
        if (!_isPointerOverVolumeButton && !_isPointerOverVolumePopup && !_isDraggingVolumeSlider)
        {
            VolumePopup.IsOpen = false;
        }
    }

    private void OnPlayerRowClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlaybackBarViewModel vm &&
            sender is Button { DataContext: PlayerItemViewModel player })
        {
            _ = vm.SelectPlayerCommand.ExecuteAsync(player);
            PlayerPickerButton.Flyout?.Hide();
        }
    }

    private void OnPlayerPowerClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlaybackBarViewModel vm &&
            sender is Button { DataContext: PlayerItemViewModel player })
        {
            _ = vm.TogglePlayerPowerCommand.ExecuteAsync(player);
        }
    }

    private void OnPlayerGroupCheckClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlaybackBarViewModel vm &&
            sender is CheckBox { DataContext: PlayerItemViewModel player })
        {
            _ = vm.TogglePlayerGroupMembershipCommand.ExecuteAsync(player);
        }
    }

    private void OnPlayerMuteClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlaybackBarViewModel vm &&
            sender is Button { DataContext: PlayerItemViewModel player })
        {
            _ = vm.TogglePlayerMuteCommand.ExecuteAsync(player);
        }
    }
}
