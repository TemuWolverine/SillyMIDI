using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SillyMIDI.Configuration;
using SillyMIDI.Controls;

namespace SillyMIDI.Views;

public partial class MiniPlayerWindow : Window
{
    private const double DragRegionHeight = 48;
    private const double DefaultMiniWidth = 400;
    private const double DefaultMiniHeight = 720;
    private static readonly TimeSpan SaveDebounceInterval = TimeSpan.FromMilliseconds(500);

    private readonly IAppConfigService? _configService;
    private readonly DispatcherTimer? _saveDebounceTimer;

    private bool _isPlacementTrackingActive;
    private bool _isClosing;
    private bool _pendingMaximize;
    private bool _hadScreensAtInit;
    private bool _wasMaximizedBeforeMinimize;
    private PixelPoint? _pendingPosition;
    private double _lastNormalWidth = DefaultMiniWidth;
    private double _lastNormalHeight = DefaultMiniHeight;
    private PixelPoint? _lastNormalPosition;

    public MiniPlayerWindow() : this(null)
    {
    }

    public MiniPlayerWindow(IAppConfigService? configService)
    {
        _configService = configService;

        InitializeComponent();
        ApplyPlatformWindowIcon();
        UpdateContentMargin();
        WindowRoot.PointerPressed += OnWindowRootPointerPressed;

        if (_configService is not null)
        {
            _saveDebounceTimer = new DispatcherTimer
            {
                Interval = SaveDebounceInterval
            };
            _saveDebounceTimer.Tick += OnSaveDebounceTick;

            ApplyInitialPlacement(_configService.Current.MiniPlayerPlacement);

            Opened += OnWindowOpened;
            PositionChanged += OnWindowPositionChanged;
            Resized += OnWindowResized;
            Closing += OnWindowClosing;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == OffScreenMarginProperty || change.Property == WindowDecorationMarginProperty)
        {
            UpdateContentMargin();
        }
        else if (change.Property == WindowStateProperty && _isPlacementTrackingActive)
        {
            if (WindowState == WindowState.Maximized)
            {
                _wasMaximizedBeforeMinimize = true;
            }
            else if (WindowState == WindowState.Normal)
            {
                _wasMaximizedBeforeMinimize = false;
                CaptureNormalBounds();
            }

            ScheduleDebouncedSave();
        }
    }

    private void ApplyInitialPlacement(WindowPlacementSettings? saved)
    {
        var areas = GetScreenWorkingAreas(out var scaling);
        _hadScreensAtInit = areas.Count > 0;

        var resolved = WindowPlacementHelper.Resolve(
            saved,
            areas,
            scaling,
            DefaultMiniWidth,
            DefaultMiniHeight,
            MinWidth,
            MinHeight);

        Width = resolved.Width;
        Height = resolved.Height;
        _lastNormalWidth = resolved.Width;
        _lastNormalHeight = resolved.Height;
        _lastNormalPosition = resolved.Position;
        _pendingMaximize = resolved.IsMaximized;

        if (resolved.Position is { } pos)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            _pendingPosition = pos;
            Position = pos;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            _pendingPosition = null;
        }
    }

    private void OnWindowOpened(object? sender, EventArgs e)
    {
        if (!_hadScreensAtInit && _configService is not null)
        {
            var areas = GetScreenWorkingAreas(out var scaling);
            if (areas.Count > 0)
            {
                var resolved = WindowPlacementHelper.Resolve(
                    _configService.Current.MiniPlayerPlacement,
                    areas,
                    scaling,
                    DefaultMiniWidth,
                    DefaultMiniHeight,
                    MinWidth,
                    MinHeight);

                if (resolved.Position is { } pos)
                {
                    _pendingPosition = pos;
                    Position = pos;
                }
                else
                {
                    var primary = areas[0];
                    var centeredX = primary.X + Math.Max(0, (primary.Width - (int)Math.Round(resolved.Width * scaling)) / 2);
                    var centeredY = primary.Y + Math.Max(0, (primary.Height - (int)Math.Round(resolved.Height * scaling)) / 2);
                    Position = new PixelPoint(centeredX, centeredY);
                }

                Width = resolved.Width;
                Height = resolved.Height;
                _lastNormalWidth = resolved.Width;
                _lastNormalHeight = resolved.Height;
                _lastNormalPosition = Position;
            }
        }
        else if (_pendingPosition is { } pendingPos && WindowState == WindowState.Normal)
        {
            Position = pendingPos;
            _lastNormalPosition = pendingPos;
        }

        _pendingPosition = null;
        _isPlacementTrackingActive = true;

        if (_pendingMaximize)
        {
            _pendingMaximize = false;
            _wasMaximizedBeforeMinimize = true;
            WindowState = WindowState.Maximized;
        }
        else if (WindowState == WindowState.Normal)
        {
            CaptureNormalBounds();
        }
    }

    private void OnWindowPositionChanged(object? sender, PixelPointEventArgs e)
    {
        if (_isClosing || !_isPlacementTrackingActive || WindowState != WindowState.Normal)
        {
            return;
        }

        if (e.Point == default && _lastNormalPosition is not null && _lastNormalPosition.Value != default)
        {
            return;
        }

        if (WindowPlacementHelper.IsValidPosition(e.Point))
        {
            _lastNormalPosition = e.Point;
            ScheduleDebouncedSave();
        }
    }

    private void OnWindowResized(object? sender, WindowResizedEventArgs e)
    {
        if (_isClosing || !_isPlacementTrackingActive || WindowState != WindowState.Normal)
        {
            return;
        }

        if (e.ClientSize.Width >= MinWidth && double.IsFinite(e.ClientSize.Width))
        {
            _lastNormalWidth = e.ClientSize.Width;
        }

        if (e.ClientSize.Height >= MinHeight && double.IsFinite(e.ClientSize.Height))
        {
            _lastNormalHeight = e.ClientSize.Height;
        }

        ScheduleDebouncedSave();
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_isClosing)
        {
            return;
        }

        _isClosing = true;
        _isPlacementTrackingActive = false;
        _saveDebounceTimer?.Stop();
        PositionChanged -= OnWindowPositionChanged;
        Resized -= OnWindowResized;

        if (_configService is null)
        {
            return;
        }

        if (WindowState == WindowState.Normal)
        {
            CaptureNormalBounds(skipOriginIfAlreadyTracked: true);
        }

        var snapshot = BuildPlacementSnapshot();
        _configService.UpdateSync(c => c.MiniPlayerPlacement = snapshot);
    }

    private void OnSaveDebounceTick(object? sender, EventArgs e)
    {
        _saveDebounceTimer?.Stop();

        if (_isClosing || _configService is null)
        {
            return;
        }

        var snapshot = BuildPlacementSnapshot();
        _ = _configService.UpdateAsync(c => c.MiniPlayerPlacement = snapshot);
    }

    private void ScheduleDebouncedSave()
    {
        if (_isClosing || _saveDebounceTimer is null)
        {
            return;
        }

        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    private void CaptureNormalBounds(bool skipOriginIfAlreadyTracked = false)
    {
        var currentPos = Position;
        if (WindowPlacementHelper.IsValidPosition(currentPos) &&
            (!skipOriginIfAlreadyTracked || currentPos != default || _lastNormalPosition is null))
        {
            _lastNormalPosition = currentPos;
        }

        var w = ClientSize.Width > 0 ? ClientSize.Width : Width;
        var h = ClientSize.Height > 0 ? ClientSize.Height : Height;
        if (double.IsFinite(w) && w >= MinWidth)
        {
            _lastNormalWidth = w;
        }

        if (double.IsFinite(h) && h >= MinHeight)
        {
            _lastNormalHeight = h;
        }
    }

    private WindowPlacementSettings BuildPlacementSnapshot()
    {
        var isMaximized = WindowState == WindowState.Maximized ||
                          (WindowState == WindowState.Minimized && _wasMaximizedBeforeMinimize);

        return new WindowPlacementSettings
        {
            X = _lastNormalPosition?.X,
            Y = _lastNormalPosition?.Y,
            Width = _lastNormalWidth >= MinWidth ? Math.Round(_lastNormalWidth) : DefaultMiniWidth,
            Height = _lastNormalHeight >= MinHeight ? Math.Round(_lastNormalHeight) : DefaultMiniHeight,
            IsMaximized = isMaximized
        };
    }

    private List<PixelRect> GetScreenWorkingAreas(out double scaling)
    {
        scaling = 1.0;
        var areas = new List<PixelRect>();

        try
        {
            var screens = Screens;
            if (screens is null)
            {
                return areas;
            }

            if (screens.Primary is { Scaling: > 0 } primary)
            {
                scaling = primary.Scaling;
            }

            foreach (var screen in screens.All)
            {
                if (screen.WorkingArea.Width > 0 && screen.WorkingArea.Height > 0)
                {
                    areas.Add(screen.WorkingArea);
                }
            }
        }
        catch
        {
            // Fall back to defaults if platform screen metrics aren't available yet.
        }

        return areas;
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
