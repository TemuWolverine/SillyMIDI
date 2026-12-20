using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace SillyMIDI.Behaviors;

internal sealed class GridScrollAttachment
{
    private const double DefaultEstimatedItemHeight = 220.0;

    private readonly ListBox _listBox;
    private ScrollViewer? _scrollViewer;
    private bool _hasTriggeredForCurrentBatch;
    private double _estimatedItemHeight = DefaultEstimatedItemHeight;
    private int _lastKnownItemCount;
    private bool _checkQueued;

    public GridScrollAttachment(ListBox listBox)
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
        ScheduleCheck();
    }

    public void OnLoadingStateChanged()
    {
        _hasTriggeredForCurrentBatch = false;
        ScheduleCheck();
    }

    public void ScheduleCheck()
    {
        if (_checkQueued)
        {
            return;
        }

        if (Application.Current is null)
        {
            CheckIfShouldLoadMore();
            return;
        }

        _checkQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _checkQueued = false;
            CheckIfShouldLoadMore();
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
            _estimatedItemHeight = e.Container.Bounds.Height;
        }

        if (_scrollViewer is null)
        {
            TryFindScrollViewer();
        }

        if (totalItems > 0)
        {
            ScheduleCheck();
        }
    }

    private void OnListBoxLoaded(object? sender, RoutedEventArgs e)
    {
        TryFindScrollViewer();
        ScheduleCheck();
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
        CheckIfShouldLoadMore();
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

    private void CheckIfShouldLoadMore()
    {
        var command = GridScrollBehavior.GetLoadMoreCommand(_listBox);
        if (command is null ||
            GridScrollBehavior.GetIsLoading(_listBox) ||
            !GridScrollBehavior.GetHasMoreItems(_listBox) ||
            _hasTriggeredForCurrentBatch)
        {
            return;
        }

        var totalItems = _listBox.ItemCount;
        if (totalItems != _lastKnownItemCount)
        {
            _lastKnownItemCount = totalItems;
            _hasTriggeredForCurrentBatch = false;
        }

        if (totalItems <= 0)
        {
            return;
        }

        if (_scrollViewer is null)
        {
            TryFindScrollViewer();
            if (_scrollViewer is null)
            {
                return;
            }
        }

        var estimatedItemHeight = _estimatedItemHeight > 0 ? _estimatedItemHeight : DefaultEstimatedItemHeight;
        var thresholdRows = GridScrollBehavior.GetThresholdRows(_listBox);

        if (GridScrollBehavior.ShouldTriggerByScroll(
                _scrollViewer.Extent.Height,
                _scrollViewer.Viewport.Height,
                _scrollViewer.Offset.Y,
                estimatedItemHeight,
                thresholdRows) &&
            command.CanExecute(null))
        {
            _hasTriggeredForCurrentBatch = true;
            command.Execute(null);
        }
    }
}
