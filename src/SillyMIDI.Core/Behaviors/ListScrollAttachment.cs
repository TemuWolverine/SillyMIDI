using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace SillyMIDI.Behaviors;

internal sealed class ListScrollAttachment
{
    private const double DefaultEstimatedRowHeight = 56.0;

    private readonly ListBox _listBox;
    private ScrollViewer? _scrollViewer;
    private double _estimatedRowHeight = DefaultEstimatedRowHeight;
    private bool _hasTriggeredForCurrentBatch;
    private int _lastKnownItemCount;
    private bool _checkQueued;

    public ListScrollAttachment(ListBox listBox)
    {
        _listBox = listBox;
        _listBox.ContainerPrepared += OnContainerPrepared;
        _listBox.Loaded += OnListBoxLoaded;
        _listBox.Unloaded += OnListBoxUnloaded;
        _listBox.TemplateApplied += OnTemplateApplied;

        TryFindScrollViewer();
    }

    public void Detach()
    {
        _listBox.ContainerPrepared -= OnContainerPrepared;
        _listBox.Loaded -= OnListBoxLoaded;
        _listBox.Unloaded -= OnListBoxUnloaded;
        _listBox.TemplateApplied -= OnTemplateApplied;

        DetachScrollViewer();
    }

    public void OnHasMoreItemsChanged()
    {
        _hasTriggeredForCurrentBatch = false;
        ScheduleProximityCheck();
    }

    public void OnLoadingStateChanged()
    {
        var totalItems = _listBox.ItemCount;
        if (totalItems == _lastKnownItemCount)
        {
            // Load finished without adding items (e.g. error or empty tail);
            // keep _hasTriggeredForCurrentBatch = true to prevent an infinite retry storm.
            return;
        }

        _lastKnownItemCount = totalItems;
        _hasTriggeredForCurrentBatch = false;
        ScheduleProximityCheck();
    }

    public void ScheduleProximityCheck()
    {
        if (_checkQueued)
        {
            return;
        }

        if (Application.Current is null)
        {
            TryCheckScrollProximity();
            return;
        }

        _checkQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _checkQueued = false;
            TryCheckScrollProximity();
        }, DispatcherPriority.Background);
    }

    private void OnContainerPrepared(object? sender, ContainerPreparedEventArgs e)
    {
        var totalItems = _listBox.ItemCount;
        if (totalItems != _lastKnownItemCount)
        {
            _lastKnownItemCount = totalItems;
            _hasTriggeredForCurrentBatch = false;
        }

        if (e.Container.Bounds.Height > 0)
        {
            _estimatedRowHeight = e.Container.Bounds.Height;
        }

        if (_scrollViewer is null)
        {
            TryFindScrollViewer();
        }

        if (totalItems <= 0)
        {
            return;
        }

        var threshold = ListScrollBehavior.GetThreshold(_listBox);
        if (ListScrollBehavior.ShouldTriggerByIndex(e.Index, totalItems, threshold))
        {
            TryExecuteLoadMore();
        }
    }

    private void OnListBoxLoaded(object? sender, RoutedEventArgs e)
    {
        TryFindScrollViewer();
        ScheduleProximityCheck();
    }

    private void OnListBoxUnloaded(object? sender, RoutedEventArgs e)
    {
        DetachScrollViewer();
    }

    private void OnTemplateApplied(object? sender, TemplateAppliedEventArgs e)
    {
        DetachScrollViewer();
        TryFindScrollViewer();
    }

    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        TryCheckScrollProximity();
    }

    private void TryFindScrollViewer()
    {
        if (_scrollViewer is not null)
        {
            return;
        }

        var candidate = _listBox.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault()
                        ?? _listBox.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();

        if (candidate is null)
        {
            return;
        }

        _scrollViewer = candidate;
        _scrollViewer.ScrollChanged += OnScrollChanged;
    }

    private void DetachScrollViewer()
    {
        if (_scrollViewer is null)
        {
            return;
        }

        _scrollViewer.ScrollChanged -= OnScrollChanged;
        _scrollViewer = null;
    }

    private void TryCheckScrollProximity()
    {
        if (_scrollViewer is null)
        {
            TryFindScrollViewer();
            if (_scrollViewer is null)
            {
                return;
            }
        }

        var totalItems = _listBox.ItemCount;
        if (totalItems != _lastKnownItemCount)
        {
            _lastKnownItemCount = totalItems;
            _hasTriggeredForCurrentBatch = false;
        }

        if (totalItems <= 0 || _scrollViewer.Extent.Height <= 0 || _scrollViewer.Viewport.Height <= 0)
        {
            return;
        }

        var threshold = Math.Max(1, ListScrollBehavior.GetThreshold(_listBox));
        var remainingScroll = _scrollViewer.Extent.Height - _scrollViewer.Offset.Y - _scrollViewer.Viewport.Height;
        if (remainingScroll <= threshold * _estimatedRowHeight)
        {
            TryExecuteLoadMore();
        }
        else if (_hasTriggeredForCurrentBatch && !ListScrollBehavior.GetIsLoading(_listBox))
        {
            _hasTriggeredForCurrentBatch = false;
        }
    }

    private void TryExecuteLoadMore()
    {
        var command = ListScrollBehavior.GetLoadMoreCommand(_listBox);
        if (command is null ||
            ListScrollBehavior.GetIsLoading(_listBox) ||
            !ListScrollBehavior.GetHasMoreItems(_listBox) ||
            _hasTriggeredForCurrentBatch)
        {
            return;
        }

        if (command.CanExecute(null))
        {
            _hasTriggeredForCurrentBatch = true;
            command.Execute(null);
        }
    }
}
