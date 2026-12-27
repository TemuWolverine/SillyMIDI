using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace SillyMIDI.Behaviors;

public interface IDragReorderTarget
{
    bool CanReorder { get; }
    Task ReorderAsync(int fromIndex, int toIndex);
}

/// <summary>
/// Pointer-based drag-and-drop reordering for <see cref="ListBox"/> items whose
/// DataContext implements <see cref="IDragReorderTarget"/>. Works cleanly with both
/// mouse and touch without relying on OS drag-and-drop formats.
/// </summary>
public static class DragReorderBehavior
{
    private const double DragThresholdPx = 8.0;

    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<ListBox, bool>("IsEnabled", typeof(DragReorderBehavior));

    private static readonly AttachedProperty<DragState?> StateProperty =
        AvaloniaProperty.RegisterAttached<ListBox, DragState?>("State", typeof(DragReorderBehavior));

    static DragReorderBehavior()
    {
        IsEnabledProperty.Changed.AddClassHandler<ListBox>(OnIsEnabledChanged);
    }

    public static bool GetIsEnabled(ListBox listBox) => listBox.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(ListBox listBox, bool value) => listBox.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(ListBox listBox, AvaloniaPropertyChangedEventArgs e)
    {
        if (listBox.GetValue(StateProperty) is { } existing)
        {
            existing.Detach();
            listBox.SetValue(StateProperty, null);
        }

        if (e.NewValue is true)
        {
            var state = new DragState(listBox);
            state.Attach();
            listBox.SetValue(StateProperty, state);
        }
    }

    private sealed class DragState
    {
        private readonly ListBox _listBox;
        private int _fromIndex = -1;
        private Point _pressPoint;
        private bool _dragging;

        public DragState(ListBox listBox)
        {
            _listBox = listBox;
        }

        public void Attach()
        {
            _listBox.AddHandler(InputElement.PointerPressedEvent, OnPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            _listBox.AddHandler(InputElement.PointerMovedEvent, OnPointerMoved, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            _listBox.AddHandler(InputElement.PointerReleasedEvent, OnPointerReleased, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            _listBox.PointerCaptureLost += OnPointerCaptureLost;
        }

        public void Detach()
        {
            _listBox.RemoveHandler(InputElement.PointerPressedEvent, OnPointerPressed);
            _listBox.RemoveHandler(InputElement.PointerMovedEvent, OnPointerMoved);
            _listBox.RemoveHandler(InputElement.PointerReleasedEvent, OnPointerReleased);
            _listBox.PointerCaptureLost -= OnPointerCaptureLost;
        }

        private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (!e.GetCurrentPoint(_listBox).Properties.IsLeftButtonPressed)
            {
                return;
            }

            if (_listBox.DataContext is not IDragReorderTarget { CanReorder: true })
            {
                return;
            }

            // Do not hijack clicks on buttons/sliders inside rows.
            if (e.Source is Visual source &&
                (source is Button || source.FindAncestorOfType<Button>() is not null ||
                 source is Slider || source.FindAncestorOfType<Slider>() is not null))
            {
                return;
            }

            var container = FindItemContainer(e.Source as Visual);
            if (container is null)
            {
                return;
            }

            var index = _listBox.IndexFromContainer(container);
            if (index < 0)
            {
                return;
            }

            _fromIndex = index;
            _pressPoint = e.GetPosition(_listBox);
            _dragging = false;
        }

        private void OnPointerMoved(object? sender, PointerEventArgs e)
        {
            if (_fromIndex < 0)
            {
                return;
            }

            var current = e.GetPosition(_listBox);
            if (!_dragging)
            {
                var delta = current - _pressPoint;
                if (Math.Abs(delta.Y) < DragThresholdPx)
                {
                    return;
                }

                _dragging = true;
                e.Pointer.Capture(_listBox);
            }
        }

        private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
        {
            var fromIndex = _fromIndex;
            var wasDragging = _dragging;
            Reset(e.Pointer);

            if (!wasDragging || fromIndex < 0)
            {
                return;
            }

            if (_listBox.DataContext is not IDragReorderTarget { CanReorder: true } target)
            {
                return;
            }

            var releasePoint = e.GetPosition(_listBox);
            var hit = _listBox.InputHitTest(releasePoint) as Visual;
            var dropContainer = FindItemContainer(hit);
            if (dropContainer is null)
            {
                return;
            }

            var toIndex = _listBox.IndexFromContainer(dropContainer);
            if (toIndex < 0 || toIndex == fromIndex)
            {
                return;
            }

            _ = target.ReorderAsync(fromIndex, toIndex);
            e.Handled = true;
        }

        private void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
        {
            Reset(null);
        }

        private void Reset(IPointer? pointer)
        {
            _fromIndex = -1;
            _dragging = false;
            if (pointer?.Captured == _listBox)
            {
                pointer.Capture(null);
            }
        }

        private ListBoxItem? FindItemContainer(Visual? visual)
        {
            if (visual is null)
            {
                return null;
            }

            return visual as ListBoxItem ?? visual.FindAncestorOfType<ListBoxItem>();
        }
    }
}
