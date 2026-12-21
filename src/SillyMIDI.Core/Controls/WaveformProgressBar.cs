using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;

namespace SillyMIDI.Controls;

public class WaveformProgressBar : Control
{
    public static readonly StyledProperty<IReadOnlyList<double>?> PeaksProperty =
        AvaloniaProperty.Register<WaveformProgressBar, IReadOnlyList<double>?>(nameof(Peaks));

    public static readonly StyledProperty<IBrush?> PlayedBrushProperty =
        AvaloniaProperty.Register<WaveformProgressBar, IBrush?>(nameof(PlayedBrush));

    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<WaveformProgressBar, double>(nameof(Progress), defaultValue: 0.0, defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<int> ResolutionProperty =
        AvaloniaProperty.Register<WaveformProgressBar, int>(nameof(Resolution), defaultValue: 0);

    public static readonly StyledProperty<IBrush?> UnplayedBrushProperty =
        AvaloniaProperty.Register<WaveformProgressBar, IBrush?>(nameof(UnplayedBrush));

    public static readonly StyledProperty<IBrush?> BackgroundProperty =
        AvaloniaProperty.Register<WaveformProgressBar, IBrush?>(nameof(Background), Brushes.Transparent);

    public static readonly StyledProperty<ICommand?> SeekCommandProperty =
        AvaloniaProperty.Register<WaveformProgressBar, ICommand?>(nameof(SeekCommand));

    public static readonly StyledProperty<ICommand?> PointerPressedCommandProperty =
        AvaloniaProperty.Register<WaveformProgressBar, ICommand?>(nameof(PointerPressedCommand));

    public static readonly StyledProperty<ICommand?> PointerReleasedCommandProperty =
        AvaloniaProperty.Register<WaveformProgressBar, ICommand?>(nameof(PointerReleasedCommand));

    public static readonly StyledProperty<ICommand?> SeekCancelledCommandProperty =
        AvaloniaProperty.Register<WaveformProgressBar, ICommand?>(nameof(SeekCancelledCommand));

    public static readonly DirectProperty<WaveformProgressBar, bool> IsScrubbingProperty =
        AvaloniaProperty.RegisterDirect<WaveformProgressBar, bool>(nameof(IsScrubbing), o => o.IsScrubbing);

    private static Cursor? _handCursor;

    private bool _isScrubbing;
    private double[]? _cachedNormalizedPeaks;
    private StreamGeometry? _cachedWaveformGeometry;
    private Size _cachedGeometrySize;
    private bool _peaksDirty = true;

    public bool IsScrubbing
    {
        get => _isScrubbing;
        private set => SetAndRaise(IsScrubbingProperty, ref _isScrubbing, value);
    }

    public IReadOnlyList<double>? Peaks
    {
        get => GetValue(PeaksProperty);
        set => SetValue(PeaksProperty, value);
    }

    public IBrush? PlayedBrush
    {
        get => GetValue(PlayedBrushProperty);
        set => SetValue(PlayedBrushProperty, value);
    }

    /// <summary>
    /// Playback progress from 0.0 to 100.0.
    /// </summary>
    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    /// <summary>
    /// Waveform resolution level.
    /// 0 = full resolution, 1 = 1 bar per 2 samples, 2 = 1 bar per 4 samples, etc.
    /// </summary>
    public int Resolution
    {
        get => GetValue(ResolutionProperty);
        set => SetValue(ResolutionProperty, value);
    }

    public IBrush? UnplayedBrush
    {
        get => GetValue(UnplayedBrushProperty);
        set => SetValue(UnplayedBrushProperty, value);
    }

    public IBrush? Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    public ICommand? SeekCommand
    {
        get => GetValue(SeekCommandProperty);
        set => SetValue(SeekCommandProperty, value);
    }

    public ICommand? PointerPressedCommand
    {
        get => GetValue(PointerPressedCommandProperty);
        set => SetValue(PointerPressedCommandProperty, value);
    }

    public ICommand? PointerReleasedCommand
    {
        get => GetValue(PointerReleasedCommandProperty);
        set => SetValue(PointerReleasedCommandProperty, value);
    }

    public ICommand? SeekCancelledCommand
    {
        get => GetValue(SeekCancelledCommandProperty);
        set => SetValue(SeekCancelledCommandProperty, value);
    }

    static WaveformProgressBar()
    {
        AffectsRender<WaveformProgressBar>(
            PeaksProperty,
            ProgressProperty,
            ResolutionProperty,
            PlayedBrushProperty,
            UnplayedBrushProperty,
            BackgroundProperty);
    }

    public WaveformProgressBar()
    {
        Cursor = _handCursor ??= new Cursor(StandardCursorType.Hand);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == PeaksProperty || change.Property == ResolutionProperty)
        {
            _peaksDirty = true;
            _cachedNormalizedPeaks = null;
            _cachedWaveformGeometry = null;
        }
    }

    internal static double[] ComputeNormalizedPeaks(IReadOnlyList<double> peaks, int resolution)
    {
        if (peaks.Count == 0)
        {
            return [];
        }

        var res = Math.Max(0, resolution);
        var stride = 1 << Math.Min(res, 30);
        var barCount = (peaks.Count + stride - 1) / stride;
        var result = new double[barCount];

        for (var bar = 0; bar < barCount; bar++)
        {
            var start = bar * stride;
            var end = Math.Min(start + stride, peaks.Count);

            // Preserve transient peaks when reducing resolution.
            var peak = 0.0;
            for (var i = start; i < end; i++)
            {
                peak = Math.Max(peak, peaks[i]);
            }

            peak = Math.Clamp(peak, 0.0, 1.0);
            // Boost quieter sections visually.
            result[bar] = Math.Sqrt(peak);
        }

        return result;
    }

    private StreamGeometry? EnsureWaveformGeometry(double width, double height)
    {
        if (_peaksDirty)
        {
            _cachedNormalizedPeaks = Peaks is { Count: > 0 } peaks
                ? ComputeNormalizedPeaks(peaks, Resolution)
                : null;
            _peaksDirty = false;
            _cachedWaveformGeometry = null;
        }

        if (_cachedNormalizedPeaks is not { Length: > 0 } normalizedPeaks)
        {
            return null;
        }

        var size = new Size(width, height);
        if (_cachedWaveformGeometry is not null && _cachedGeometrySize == size)
        {
            return _cachedWaveformGeometry;
        }

        var barCount = normalizedPeaks.Length;
        var barWidth = width / barCount;
        var centreY = height / 2.0;

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            for (var bar = 0; bar < barCount; bar++)
            {
                var barHeight = Math.Max(2.0, normalizedPeaks[bar] * height);
                var x = bar * barWidth;
                var y = centreY - (barHeight / 2.0);
                var right = x + barWidth;
                var bottom = y + barHeight;

                ctx.BeginFigure(new Point(x, y), isFilled: true);
                ctx.LineTo(new Point(right, y));
                ctx.LineTo(new Point(right, bottom));
                ctx.LineTo(new Point(x, bottom));
                ctx.EndFigure(isClosed: true);
            }
        }

        _cachedWaveformGeometry = geometry;
        _cachedGeometrySize = size;
        return geometry;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            IsScrubbing = true;
            e.Pointer.Capture(this);
            UpdateProgressFromPointer(e);

            if (PointerPressedCommand?.CanExecute(Progress) == true)
                PointerPressedCommand.Execute(Progress);

            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (IsScrubbing)
        {
            UpdateProgressFromPointer(e);
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (IsScrubbing)
        {
            UpdateProgressFromPointer(e);
            IsScrubbing = false;
            e.Pointer.Capture(null);

            if (SeekCommand?.CanExecute(Progress) == true)
                SeekCommand.Execute(Progress);

            if (PointerReleasedCommand?.CanExecute(Progress) == true)
                PointerReleasedCommand.Execute(Progress);

            e.Handled = true;
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (IsScrubbing)
        {
            IsScrubbing = false;
            if (SeekCancelledCommand?.CanExecute(null) == true)
            {
                SeekCancelledCommand.Execute(null);
            }
        }
    }

    private void UpdateProgressFromPointer(PointerEventArgs e)
    {
        var width = Bounds.Width;
        if (width <= 0)
            return;

        var point = e.GetPosition(this);
        var fraction = Math.Clamp(point.X / width, 0.0, 1.0);
        Progress = fraction * 100.0;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 0 || height <= 0)
            return;

        context.FillRectangle(Background ?? Brushes.Transparent, new Rect(0, 0, width, height));

        var centreY = height / 2.0;
        var progress = Math.Clamp(Progress / 100.0, 0.0, 1.0);
        var progressX = width * progress;

        if (Peaks is null || Peaks.Count == 0)
        {
            var defaultBarHeight = Math.Min(4.0, height);
            var defaultY = centreY - (defaultBarHeight / 2.0);

            if (PlayedBrush is not null && progressX > 0)
            {
                context.FillRectangle(PlayedBrush, new Rect(0, defaultY, progressX, defaultBarHeight));
            }

            if (UnplayedBrush is not null && progressX < width)
            {
                context.FillRectangle(UnplayedBrush, new Rect(progressX, defaultY, width - progressX, defaultBarHeight));
            }

            return;
        }

        var geometry = EnsureWaveformGeometry(width, height);
        if (geometry is null)
        {
            return;
        }

        if (PlayedBrush is not null && progressX > 0)
        {
            using (context.PushClip(new Rect(0, 0, progressX, height)))
            {
                context.DrawGeometry(PlayedBrush, null, geometry);
            }
        }

        if (UnplayedBrush is not null && progressX < width)
        {
            using (context.PushClip(new Rect(progressX, 0, width - progressX, height)))
            {
                context.DrawGeometry(UnplayedBrush, null, geometry);
            }
        }
    }
}
