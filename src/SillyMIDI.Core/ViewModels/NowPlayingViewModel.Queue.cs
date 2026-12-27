using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class NowPlayingViewModel
{
    [RelayCommand]
    private async Task RefreshQueueAsync()
    {
        var queueId = _playbackBar.ActiveQueueId;
        var version = Interlocked.Increment(ref _queueLoadVersion);

        if (string.IsNullOrWhiteSpace(queueId))
        {
            QueueItems.Clear();
            ActiveQueueItems.Clear();
            PlayedQueueItems.Clear();
            HasQueueItems = false;
            HasActiveQueueItems = false;
            HasPlayedItems = false;
            QueueSummaryText = string.Empty;
            PlayedSummaryText = string.Empty;
            _lastQueueId = null;
            IsLoadingQueue = false;
            return;
        }

        var isNewQueue = !string.Equals(_lastQueueId, queueId, StringComparison.Ordinal);
        _lastQueueId = queueId;
        if (isNewQueue || QueueItems.Count == 0)
        {
            IsLoadingQueue = true;
        }
        try
        {
            var serverUrl = _service.CurrentServerUrl;
            var vms = await Task.Run(async () =>
            {
                var items = await _service.GetQueueItemsAsync(queueId).ConfigureAwait(false);
                var list = new List<QueueTrackItemViewModel>(items.Count);
                for (var i = 0; i < items.Count; i++)
                {
                    list.Add(new QueueTrackItemViewModel(items[i], i, serverUrl));
                }

                return list;
            });

            if (_isDisposed || version != Volatile.Read(ref _queueLoadVersion))
            {
                return;
            }

            DispatchToUi(() =>
            {
                if (_isDisposed || version != Volatile.Read(ref _queueLoadVersion))
                {
                    return;
                }

                if (!isNewQueue && QueueListMatches(QueueItems, vms))
                {
                    UpdateQueueHighlight();
                    UpdateQueueSummaryText();
                    return;
                }

                QueueItems.ReplaceAll(vms);
                HasQueueItems = QueueItems.Count > 0;
                UpdateQueueHighlight();
                UpdateQueueSummaryText();
            });
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to load queue items for {QueueId}.", queueId);
            DispatchToUi(() =>
            {
                if (_isDisposed || version != Volatile.Read(ref _queueLoadVersion))
                {
                    return;
                }

                QueueItems.Clear();
                ActiveQueueItems.Clear();
                PlayedQueueItems.Clear();
                HasQueueItems = false;
                HasActiveQueueItems = false;
                HasPlayedItems = false;
                QueueSummaryText = "Could not load queue";
                PlayedSummaryText = string.Empty;
            });
        }
        finally
        {
            DispatchToUi(() =>
            {
                if (!_isDisposed && version == Volatile.Read(ref _queueLoadVersion))
                {
                    IsLoadingQueue = false;
                }
            });
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task PlayQueueItemAsync(QueueTrackItemViewModel? item)
    {
        var queueId = _playbackBar.ActiveQueueId;
        if (item is null || string.IsNullOrWhiteSpace(queueId))
        {
            return;
        }

        var target = !string.IsNullOrWhiteSpace(item.QueueItemId)
            ? item.QueueItemId
            : item.QueueIndex.ToString();

        try
        {
            await _service.PlayQueueItemAsync(queueId, target);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to play queue item {Target} on queue {QueueId}.", target, queueId);
            _playbackBar.StatusError = ex.Message;
        }
    }

    public void EnsureQueueLoadedForDrawer()
    {
        if (_queueDirty || QueueItems.Count == 0 || !string.Equals(_lastQueueId, _playbackBar.ActiveQueueId, StringComparison.Ordinal))
        {
            _queueDirty = false;
            _ = RefreshQueueAsync();
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task RemoveQueueItemAsync(QueueTrackItemViewModel? item)
    {
        var queueId = _playbackBar.ActiveQueueId;
        if (item is null || string.IsNullOrWhiteSpace(queueId))
        {
            return;
        }

        var target = !string.IsNullOrWhiteSpace(item.QueueItemId)
            ? item.QueueItemId
            : item.QueueIndex.ToString();

        try
        {
            await _service.RemoveQueueItemAsync(queueId, target);
            QueueItems.Remove(item);
            HasQueueItems = QueueItems.Count > 0;
            UpdateQueueHighlight();
            UpdateQueueSummaryText();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to remove queue item {Target} on queue {QueueId}.", target, queueId);
            _playbackBar.StatusError = ex.Message;
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task MoveQueueItemUpAsync(QueueTrackItemViewModel? item)
    {
        var queueId = _playbackBar.ActiveQueueId;
        if (item is null || string.IsNullOrWhiteSpace(queueId) || string.IsNullOrWhiteSpace(item.QueueItemId))
        {
            return;
        }

        var index = QueueItems.IndexOf(item);
        if (index <= 0)
        {
            return;
        }

        try
        {
            await _service.MoveQueueItemAsync(queueId, item.QueueItemId, -1);
            await RefreshQueueAsync();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to move queue item {ItemId} up on queue {QueueId}.", item.QueueItemId, queueId);
            _playbackBar.StatusError = ex.Message;
        }
    }

    public bool CanReorder => !IsLoadingQueue && ActiveQueueItems.Count > 1 && !string.IsNullOrWhiteSpace(_playbackBar.ActiveQueueId);

    public async Task ReorderAsync(int fromIndex, int toIndex)
    {
        var queueId = _playbackBar.ActiveQueueId;
        if (string.IsNullOrWhiteSpace(queueId) ||
            fromIndex < 0 || fromIndex >= ActiveQueueItems.Count ||
            toIndex < 0 || toIndex >= ActiveQueueItems.Count ||
            fromIndex == toIndex)
        {
            return;
        }

        var item = ActiveQueueItems[fromIndex];
        if (string.IsNullOrWhiteSpace(item.QueueItemId))
        {
            return;
        }

        var targetItem = ActiveQueueItems[toIndex];
        var fullFrom = QueueItems.IndexOf(item);
        var fullTo = QueueItems.IndexOf(targetItem);
        if (fullFrom < 0 || fullTo < 0 || fullFrom == fullTo)
        {
            return;
        }

        try
        {
            await _service.MoveQueueItemAsync(queueId, item.QueueItemId, fullTo - fullFrom);
            await RefreshQueueAsync();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to reorder queue item {ItemId} on queue {QueueId}.", item.QueueItemId, queueId);
            _playbackBar.StatusError = ex.Message;
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task MoveQueueItemDownAsync(QueueTrackItemViewModel? item)
    {
        var queueId = _playbackBar.ActiveQueueId;
        if (item is null || string.IsNullOrWhiteSpace(queueId) || string.IsNullOrWhiteSpace(item.QueueItemId))
        {
            return;
        }

        var index = QueueItems.IndexOf(item);
        if (index < 0 || index >= QueueItems.Count - 1)
        {
            return;
        }

        try
        {
            await _service.MoveQueueItemAsync(queueId, item.QueueItemId, 1);
            await RefreshQueueAsync();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to move queue item {ItemId} down on queue {QueueId}.", item.QueueItemId, queueId);
            _playbackBar.StatusError = ex.Message;
        }
    }

    [RelayCommand]
    private async Task ClearQueueAsync()
    {
        var queueId = _playbackBar.ActiveQueueId;
        if (string.IsNullOrWhiteSpace(queueId))
        {
            return;
        }

        try
        {
            await _service.ClearQueueAsync(queueId);
            QueueItems.Clear();
            ActiveQueueItems.Clear();
            PlayedQueueItems.Clear();
            HasQueueItems = false;
            HasActiveQueueItems = false;
            HasPlayedItems = false;
            UpdateQueueSummaryText();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to clear queue {QueueId}.", queueId);
            _playbackBar.StatusError = ex.Message;
        }
    }

    [RelayCommand]
    private async Task SaveQueueAsPlaylistAsync()
    {
        var queueId = _playbackBar.ActiveQueueId;
        var name = SaveQueuePlaylistName.Trim();
        if (string.IsNullOrWhiteSpace(queueId) || string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        try
        {
            await _service.SaveQueueAsPlaylistAsync(queueId, name);
            SaveQueuePlaylistName = string.Empty;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to save queue {QueueId} as playlist {Name}.", queueId, name);
            _playbackBar.StatusError = ex.Message;
        }
    }

    private void UpdateQueueSummaryText()
    {
        if (QueueItems.Count == 0)
        {
            QueueSummaryText = "Queue is empty";
            PlayedSummaryText = "No played tracks";
            return;
        }

        if (ActiveQueueItems.Count == 0)
        {
            QueueSummaryText = "Queue is empty";
        }
        else
        {
            var remainingSeconds = 0.0;
            foreach (var item in ActiveQueueItems)
            {
                remainingSeconds += item.DurationSeconds;
            }

            var countLabel = ActiveQueueItems.Count == 1 ? "1 track in queue" : $"{ActiveQueueItems.Count} tracks in queue";
            QueueSummaryText = remainingSeconds > 0
                ? $"{countLabel} · {TrackRowViewModel.FormatTime(remainingSeconds)} remaining"
                : countLabel;
        }

        PlayedSummaryText = PlayedQueueItems.Count switch
        {
            0 => "No played tracks",
            1 => "1 played track",
            _ => $"{PlayedQueueItems.Count} played tracks"
        };
    }

    private void UpdateQueueHighlight()
    {
        if (QueueItems.Count == 0)
        {
            ActiveQueueItems.Clear();
            PlayedQueueItems.Clear();
            HasActiveQueueItems = false;
            HasPlayedItems = false;
            UpdateQueueSummaryText();
            return;
        }

        var activeQueue = _playbackBar.ActiveQueue;
        var currentItemId = activeQueue?.CurrentItem?.QueueItemId;
        var nextItemId = activeQueue?.NextItem?.QueueItemId;
        var currentIndex = activeQueue?.CurrentIndex;
        var ended = activeQueue?.Ended ?? false;

        // Pass 1: locate the currently playing item inside QueueItems by QueueItemId first,
        // then fall back to QueueIndex == currentIndex.
        var matchedIndex = -1;
        if (!ended)
        {
            if (!string.IsNullOrEmpty(currentItemId))
            {
                for (var i = 0; i < QueueItems.Count; i++)
                {
                    if (string.Equals(QueueItems[i].QueueItemId, currentItemId, StringComparison.Ordinal))
                    {
                        matchedIndex = i;
                        break;
                    }
                }
            }

            if (matchedIndex < 0 && currentIndex.HasValue)
            {
                for (var i = 0; i < QueueItems.Count; i++)
                {
                    if (QueueItems[i].QueueIndex == currentIndex.Value)
                    {
                        matchedIndex = i;
                        break;
                    }
                }
            }
        }

        // Pass 2: derive IsCurrent / IsPlayed / IsNext from list position relative to matchedIndex.
        // Using list position avoids misclassifying upcoming tracks as played when item.Index is missing or 0.
        var firstPlayedIndex = -1;
        var firstUpNextIndex = -1;

        for (var i = 0; i < QueueItems.Count; i++)
        {
            var row = QueueItems[i];
            var isCurrent = !ended && i == matchedIndex;
            var isPlayed = ended || (matchedIndex >= 0
                ? i < matchedIndex
                : currentIndex.HasValue && row.QueueIndex < currentIndex.Value);

            var isNext = !ended && !isCurrent && !isPlayed && (
                (!string.IsNullOrEmpty(nextItemId) && string.Equals(row.QueueItemId, nextItemId, StringComparison.Ordinal)) ||
                (string.IsNullOrEmpty(nextItemId) && matchedIndex >= 0 && i == matchedIndex + 1));

            row.IsCurrent = isCurrent;
            row.IsPlayed = isPlayed;
            row.IsNext = isNext;
            row.ShowPlayedHeader = false;
            row.ShowNowPlayingHeader = false;
            row.ShowUpNextHeader = false;

            if (isPlayed && firstPlayedIndex < 0)
            {
                firstPlayedIndex = i;
            }
            else if (!isCurrent && !isPlayed && firstUpNextIndex < 0)
            {
                firstUpNextIndex = i;
            }
        }

        if (firstPlayedIndex >= 0)
        {
            QueueItems[firstPlayedIndex].ShowPlayedHeader = true;
        }

        if (matchedIndex >= 0)
        {
            QueueItems[matchedIndex].ShowNowPlayingHeader = true;
        }

        if (firstUpNextIndex >= 0)
        {
            QueueItems[firstUpNextIndex].ShowUpNextHeader = true;
        }

        var active = new List<QueueTrackItemViewModel>(QueueItems.Count);
        var played = new List<QueueTrackItemViewModel>();
        foreach (var row in QueueItems)
        {
            if (row.IsPlayed)
            {
                played.Add(row);
            }
            else
            {
                active.Add(row);
            }
        }

        if (!ListMatches(ActiveQueueItems, active))
        {
            ActiveQueueItems.ReplaceAll(active);
        }

        if (!ListMatches(PlayedQueueItems, played))
        {
            PlayedQueueItems.ReplaceAll(played);
        }

        HasActiveQueueItems = active.Count > 0;
        HasPlayedItems = played.Count > 0;

        UpdateQueueSummaryText();
    }

    private static bool ListMatches(
        IReadOnlyList<QueueTrackItemViewModel> current,
        List<QueueTrackItemViewModel> next)
    {
        if (current.Count != next.Count)
        {
            return false;
        }

        for (var i = 0; i < current.Count; i++)
        {
            if (!ReferenceEquals(current[i], next[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool QueueListMatches(
        IReadOnlyList<QueueTrackItemViewModel> current,
        List<QueueTrackItemViewModel> next)
    {
        if (current.Count != next.Count)
        {
            return false;
        }

        for (var i = 0; i < current.Count; i++)
        {
            if (string.IsNullOrEmpty(current[i].QueueItemId) ||
                !string.Equals(current[i].QueueItemId, next[i].QueueItemId, StringComparison.Ordinal) ||
                !string.Equals(current[i].Title, next[i].Title, StringComparison.Ordinal) ||
                current[i].QueueIndex != next[i].QueueIndex)
            {
                return false;
            }
        }

        return true;
    }
}
