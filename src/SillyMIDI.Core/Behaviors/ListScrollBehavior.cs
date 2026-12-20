using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;

namespace SillyMIDI.Behaviors;

/// <summary>
/// Attached infinite-scroll behavior for ListBox controls using vertical virtualized lists.
/// </summary>
public static class ListScrollBehavior
{
    public static readonly AttachedProperty<bool> HasMoreItemsProperty =
        AvaloniaProperty.RegisterAttached<ListBox, bool>("HasMoreItems", typeof(ListScrollBehavior), defaultValue: false);

    public static readonly AttachedProperty<bool> IsLoadingProperty =
        AvaloniaProperty.RegisterAttached<ListBox, bool>("IsLoading", typeof(ListScrollBehavior), defaultValue: false);

    public static readonly AttachedProperty<ICommand?> LoadMoreCommandProperty =
        AvaloniaProperty.RegisterAttached<ListBox, ICommand?>("LoadMoreCommand", typeof(ListScrollBehavior));

    public static readonly AttachedProperty<int> ThresholdProperty =
        AvaloniaProperty.RegisterAttached<ListBox, int>("Threshold", typeof(ListScrollBehavior), defaultValue: 10);

    private static readonly ConditionalWeakTable<ListBox, ListScrollAttachment> Attachments = new();

    static ListScrollBehavior()
    {
        LoadMoreCommandProperty.Changed.AddClassHandler<ListBox>(OnLoadMoreCommandChanged);
        HasMoreItemsProperty.Changed.AddClassHandler<ListBox>(OnHasMoreItemsChanged);
        IsLoadingProperty.Changed.AddClassHandler<ListBox>(OnIsLoadingChanged);
        ThresholdProperty.Changed.AddClassHandler<ListBox>(OnThresholdChanged);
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

    public static int GetThreshold(ListBox element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetValue(ThresholdProperty);
    }

    public static void SetThreshold(ListBox element, int value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(ThresholdProperty, value);
    }

    internal static bool ShouldTriggerByIndex(int preparedIndex, int totalItems, int threshold)
    {
        if (totalItems <= 0 || preparedIndex < 0)
        {
            return false;
        }

        var itemsFromEnd = totalItems - preparedIndex - 1;
        return itemsFromEnd <= Math.Max(0, threshold);
    }

    private static void OnLoadMoreCommandChanged(ListBox listBox, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is ICommand)
        {
            if (!Attachments.TryGetValue(listBox, out var attachment))
            {
                attachment = new ListScrollAttachment(listBox);
                Attachments.Add(listBox, attachment);
            }

            attachment.ScheduleProximityCheck();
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

    private static void OnThresholdChanged(ListBox listBox, AvaloniaPropertyChangedEventArgs e)
    {
        if (Attachments.TryGetValue(listBox, out var attachment))
        {
            attachment.ScheduleProximityCheck();
        }
    }
}
