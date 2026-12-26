using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace SillyMIDI.Configuration;

public sealed class WindowPlacementTracker : IDisposable
{
    private static readonly TimeSpan SaveDebounceInterval = TimeSpan.FromMilliseconds(500);

    private readonly Window _window;
    private readonly IAppConfigService _configService;
    private readonly double _defaultWidth;
    private readonly double _defaultHeight;
    private readonly Func<AppConfig, WindowPlacementSettings?> _readPlacement;
    private readonly Action<AppConfig, WindowPlacementSettings> _writePlacement;
    private readonly Func<WindowClosingEventArgs, bool>? _shouldCancelClose;
    private readonly DispatcherTimer _saveDebounceTimer;

    private bool _isPlacementTrackingActive;
    private bool _isClosing;
    private bool _pendingMaximize;
    private bool _hadScreensAtInit;
    private bool _wasMaximizedBeforeMinimize;
    private PixelPoint? _pendingPosition;
    private double _lastNormalWidth;
    private double _lastNormalHeight;
    private PixelPoint? _lastNormalPosition;

    public WindowPlacementTracker(
        Window window,
        IAppConfigService configService,
        double defaultWidth,
        double defaultHeight,
        Func<AppConfig, WindowPlacementSettings?> readPlacement,
        Action<AppConfig, WindowPlacementSettings> writePlacement,
        Func<WindowClosingEventArgs, bool>? shouldCancelClose = null)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(configService);
        ArgumentNullException.ThrowIfNull(readPlacement);
        ArgumentNullException.ThrowIfNull(writePlacement);

        _window = window;
        _configService = configService;
        _defaultWidth = defaultWidth;
        _defaultHeight = defaultHeight;
        _readPlacement = readPlacement;
        _writePlacement = writePlacement;
        _shouldCancelClose = shouldCancelClose;
        _lastNormalWidth = defaultWidth;
        _lastNormalHeight = defaultHeight;

        _saveDebounceTimer = new DispatcherTimer
        {
            Interval = SaveDebounceInterval
        };
        _saveDebounceTimer.Tick += OnSaveDebounceTick;

        ApplyInitialPlacement(_readPlacement(_configService.Current));

        _window.Opened += OnWindowOpened;
        _window.PositionChanged += OnWindowPositionChanged;
        _window.Resized += OnWindowResized;
        _window.Closing += OnWindowClosing;
    }

    public void OnWindowStateChanged(WindowState newState)
    {
        if (_isClosing || !_isPlacementTrackingActive)
        {
            return;
        }

        if (newState == WindowState.Maximized)
        {
            _wasMaximizedBeforeMinimize = true;
        }
        else if (newState == WindowState.Normal)
        {
            _wasMaximizedBeforeMinimize = false;
            CaptureNormalBounds(skipOriginIfAlreadyTracked: true);
        }

        ScheduleDebouncedSave();
    }

    private void ApplyInitialPlacement(WindowPlacementSettings? saved)
    {
        var areas = GetScreenWorkingAreas(out var scaling);
        _hadScreensAtInit = areas.Count > 0;

        var resolved = WindowPlacementHelper.Resolve(
            saved,
            areas,
            scaling,
            _defaultWidth,
            _defaultHeight,
            _window.MinWidth,
            _window.MinHeight);

        _window.Width = resolved.Width;
        _window.Height = resolved.Height;
        _lastNormalWidth = resolved.Width;
        _lastNormalHeight = resolved.Height;
        _lastNormalPosition = resolved.Position;
        _pendingMaximize = resolved.IsMaximized;

        if (resolved.Position is { } pos)
        {
            _window.WindowStartupLocation = WindowStartupLocation.Manual;
            _pendingPosition = pos;
            _window.Position = pos;
        }
        else
        {
            _window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            _pendingPosition = null;
        }
    }

    private void OnWindowOpened(object? sender, EventArgs e)
    {
        if (!_hadScreensAtInit)
        {
            var areas = GetScreenWorkingAreas(out var scaling);
            if (areas.Count > 0)
            {
                var resolved = WindowPlacementHelper.Resolve(
                    _readPlacement(_configService.Current),
                    areas,
                    scaling,
                    _defaultWidth,
                    _defaultHeight,
                    _window.MinWidth,
                    _window.MinHeight);

                if (resolved.Position is { } pos)
                {
                    _pendingPosition = pos;
                    _window.Position = pos;
                }
                else
                {
                    var primary = areas[0];
                    var centeredX = primary.X + Math.Max(0, (primary.Width - (int)Math.Round(resolved.Width * scaling)) / 2);
                    var centeredY = primary.Y + Math.Max(0, (primary.Height - (int)Math.Round(resolved.Height * scaling)) / 2);
                    _window.Position = new PixelPoint(centeredX, centeredY);
                }

                _window.Width = resolved.Width;
                _window.Height = resolved.Height;
                _lastNormalWidth = resolved.Width;
                _lastNormalHeight = resolved.Height;
                _lastNormalPosition = _window.Position;
            }
        }
        else if (_pendingPosition is { } pendingPos && _window.WindowState == WindowState.Normal)
        {
            _window.Position = pendingPos;
            _lastNormalPosition = pendingPos;
        }

        _pendingPosition = null;
        _isPlacementTrackingActive = true;

        if (_pendingMaximize)
        {
            _pendingMaximize = false;
            _wasMaximizedBeforeMinimize = true;
            _window.WindowState = WindowState.Maximized;
        }
        else if (_window.WindowState == WindowState.Normal)
        {
            CaptureNormalBounds(skipOriginIfAlreadyTracked: true);
        }
    }

    private void OnWindowPositionChanged(object? sender, PixelPointEventArgs e)
    {
        if (_isClosing || !_isPlacementTrackingActive || _window.WindowState != WindowState.Normal)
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
        if (_isClosing || !_isPlacementTrackingActive || _window.WindowState != WindowState.Normal)
        {
            return;
        }

        if (e.ClientSize.Width >= _window.MinWidth && double.IsFinite(e.ClientSize.Width))
        {
            _lastNormalWidth = e.ClientSize.Width;
        }

        if (e.ClientSize.Height >= _window.MinHeight && double.IsFinite(e.ClientSize.Height))
        {
            _lastNormalHeight = e.ClientSize.Height;
        }

        ScheduleDebouncedSave();
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_shouldCancelClose?.Invoke(e) == true)
        {
            return;
        }

        if (_isClosing)
        {
            return;
        }

        _isClosing = true;
        _isPlacementTrackingActive = false;
        _saveDebounceTimer.Stop();
        _window.PositionChanged -= OnWindowPositionChanged;
        _window.Resized -= OnWindowResized;

        if (_window.WindowState == WindowState.Normal)
        {
            CaptureNormalBounds(skipOriginIfAlreadyTracked: true);
        }

        var snapshot = BuildPlacementSnapshot();
        _configService.UpdateSync(c => _writePlacement(c, snapshot));
    }

    private void OnSaveDebounceTick(object? sender, EventArgs e)
    {
        _saveDebounceTimer.Stop();

        if (_isClosing)
        {
            return;
        }

        var snapshot = BuildPlacementSnapshot();
        _ = _configService.UpdateAsync(c => _writePlacement(c, snapshot));
    }

    private void ScheduleDebouncedSave()
    {
        if (_isClosing)
        {
            return;
        }

        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    private void CaptureNormalBounds(bool skipOriginIfAlreadyTracked)
    {
        var currentPos = _window.Position;
        if (WindowPlacementHelper.IsValidPosition(currentPos) &&
            (!skipOriginIfAlreadyTracked || currentPos != default || _lastNormalPosition is null))
        {
            _lastNormalPosition = currentPos;
        }

        var w = _window.ClientSize.Width > 0 ? _window.ClientSize.Width : _window.Width;
        var h = _window.ClientSize.Height > 0 ? _window.ClientSize.Height : _window.Height;
        if (double.IsFinite(w) && w >= _window.MinWidth)
        {
            _lastNormalWidth = w;
        }

        if (double.IsFinite(h) && h >= _window.MinHeight)
        {
            _lastNormalHeight = h;
        }
    }

    private WindowPlacementSettings BuildPlacementSnapshot()
    {
        var isMaximized = _window.WindowState == WindowState.Maximized ||
                          (_window.WindowState == WindowState.Minimized && _wasMaximizedBeforeMinimize);

        return new WindowPlacementSettings
        {
            X = _lastNormalPosition?.X,
            Y = _lastNormalPosition?.Y,
            Width = _lastNormalWidth >= _window.MinWidth ? Math.Round(_lastNormalWidth) : _defaultWidth,
            Height = _lastNormalHeight >= _window.MinHeight ? Math.Round(_lastNormalHeight) : _defaultHeight,
            IsMaximized = isMaximized
        };
    }

    private List<PixelRect> GetScreenWorkingAreas(out double scaling)
    {
        scaling = 1.0;
        var areas = new List<PixelRect>();

        try
        {
            var screens = _window.Screens;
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

    public void Dispose()
    {
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Tick -= OnSaveDebounceTick;
        _window.Opened -= OnWindowOpened;
        _window.PositionChanged -= OnWindowPositionChanged;
        _window.Resized -= OnWindowResized;
        _window.Closing -= OnWindowClosing;
    }
}
