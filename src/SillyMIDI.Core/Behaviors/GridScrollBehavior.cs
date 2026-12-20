using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;

namespace SillyMIDI.Behaviors;

/// <summary>
/// Attached infinite-scroll behavior for ListBox controls using grid/WrapPanel layouts.
/// </summary>
public static class GridScrollBehavior
{
    public static readonly AttachedProperty<bool> HasMoreItemsProperty =
        AvaloniaProperty.RegisterAttached<ListBox, bool>("HasMoreItems", typeof(GridScrollBehavior), defaultValue: false);

    public static readonly AttachedProperty<bool> IsLoadingProperty =
        AvaloniaProperty.RegisterAttached<ListBox, bool>("IsLoading", typeof(GridScrollBehavior), defaultValue: false);

    public static readonly AttachedProperty<ICommand?> LoadMoreCommandProperty =
        AvaloniaProperty.RegisterAttached<ListBox, ICommand?>("LoadMoreCommand", typeof(GridScrollBehavior));

    public static readonly AttachedProperty<double> ThresholdRowsProperty =
        AvaloniaProperty.RegisterAttached<ListBox, double>("ThresholdRows", typeof(GridScrollBehavior), defaultValue: 3.0);

    private static readonly ConditionalWeakTable<ListBox, GridScrollAttachment> Attachments = new();

    static GridScrollBehavior()
    {
        LoadMoreCommandProperty.Changed.AddClassHandler<ListBox>(OnLoadMoreCommandChanged);
        HasMoreItemsProperty.Changed.AddClassHandler<ListBox>(OnHasMoreItemsChanged);
        IsLoadingProperty.Changed.AddClassHandler<ListBox>(OnIsLoadingChanged);
        ThresholdRowsProperty.Changed.AddClassHandler<ListBox>(OnThresholdRowsChanged);
    }

    public static bool GetHasMoreItems(ListBox element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetValue(HasMoreItemsProperty);
    }

    public static void SetHasMoreItems(ListBox element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(HasMoreItemsProperty, value);
    }

    public static bool GetIsLoading(ListBox element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetValue(IsLoadingProperty);
    }

    public static void SetIsLoading(ListBox element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(IsLoadingProperty, value);
    }

    public static ICommand? GetLoadMoreCommand(ListBox element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetValue(LoadMoreCommandProperty);
    }

    public static void SetLoadMoreCommand(ListBox element, ICommand? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(LoadMoreCommandProperty, value);
    }

    public static double GetThresholdRows(ListBox element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetValue(ThresholdRowsProperty);
    }

    public static void SetThresholdRows(ListBox element, double value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(ThresholdRowsProperty, value);
    }

    internal static bool ShouldTriggerByScroll(
        double extentHeight,
        double viewportHeight,
        double offsetY,
        double estimatedItemHeight,
        double thresholdRows)
    {
        if (extentHeight <= 0 || viewportHeight <= 0 || estimatedItemHeight <= 0)
        {
            return false;
        }

        var remainingScroll = extentHeight - offsetY - viewportHeight;
        var estimatedRemainingRows = remainingScroll / estimatedItemHeight;
        return estimatedRemainingRows <= thresholdRows;
    }

    private static void OnLoadMoreCommandChanged(ListBox listBox, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is ICommand)
        {
            if (!Attachments.TryGetValue(listBox, out var attachment))
            {
                attachment = new GridScrollAttachment(listBox);
                Attachments.Add(listBox, attachment);
            }

            attachment.ScheduleCheck();
        }
        else if (Attachments.TryGetValue(listBox, out var existing))
        {
            existing.Detach();
            Attachments.Remove(listBox);
        }
    }

    private static void OnHasMoreItemsChanged(ListBox listBox, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && Attachments.TryGetValue(listBox, out var attachment))
        {
            attachment.OnHasMoreItemsChanged();
        }
    }

    private static void OnIsLoadingChanged(ListBox listBox, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.OldValue is true && e.NewValue is false && Attachments.TryGetValue(listBox, out var attachment))
        {
            attachment.OnLoadingStateChanged();
        }
    }

    private static void OnThresholdRowsChanged(ListBox listBox, AvaloniaPropertyChangedEventArgs e)
    {
        if (Attachments.TryGetValue(listBox, out var attachment))
        {
            attachment.ScheduleCheck();
        }
    }
}
