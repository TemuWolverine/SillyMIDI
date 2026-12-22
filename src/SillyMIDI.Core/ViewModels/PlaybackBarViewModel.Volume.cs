using Avalonia;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class PlaybackBarViewModel
{
    private void OnMemberVolumeChangedByUser(PlayerItemViewModel player, int volume)
    {
        ScheduleVolumeSend(player.PlayerId, volume, isGroup: false);
    }

    private void ScheduleVolumeSend(string playerId, int level, bool isGroup)
    {
        if (string.IsNullOrEmpty(playerId))
        {
            return;
        }

        var key = isGroup ? $"g:{playerId}" : $"p:{playerId}";
        bool sendNow = false;
        CancellationTokenSource? delayedCts = null;
        VolumeThrottleSlot? targetSlot = null;
        TimeSpan delay = TimeSpan.Zero;

        lock (_volumeThrottleLock)
        {
            if (_isDisposed)
            {
                return;
            }

            if (!_volumeSlots.TryGetValue(key, out var slot))
            {
                slot = new VolumeThrottleSlot();
                _volumeSlots[key] = slot;
            }

            var now = DateTimeOffset.UtcNow;
            var interval = VolumeThrottleInterval;
            if (interval <= TimeSpan.Zero || (now - slot.LastSentUtc) >= interval)
            {
                if (slot.PendingCts is not null)
                {
                    slot.PendingCts.Cancel();
                    slot.PendingCts.Dispose();
                    slot.PendingCts = null;
                }

                slot.PendingVolume = null;
                slot.LastSentVolume = level;
                slot.LastSentUtc = now;
                sendNow = true;
            }
            else
            {
                if (slot.PendingVolume is null && slot.LastSentVolume == level)
                {
                    return;
                }

                slot.PendingVolume = level;
                if (slot.PendingCts is null)
                {
                    delayedCts = new CancellationTokenSource();
                    slot.PendingCts = delayedCts;
                    targetSlot = slot;
                    delay = interval - (now - slot.LastSentUtc);
                    if (delay < TimeSpan.FromMilliseconds(1))
                    {
                        delay = TimeSpan.FromMilliseconds(1);
                    }
                }
            }
        }

        if (sendNow)
        {
            _ = isGroup ? SendGroupVolumeSafeAsync(playerId, level) : SendVolumeSafeAsync(playerId, level);
        }
        else if (delayedCts is not null && targetSlot is not null)
        {
            _ = FlushPendingVolumeAfterDelayAsync(playerId, isGroup, targetSlot, delay, delayedCts);
        }
    }

    private async Task FlushPendingVolumeAfterDelayAsync(
        string playerId,
        bool isGroup,
        VolumeThrottleSlot slot,
        TimeSpan delay,
        CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(delay, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        int pending;
        lock (_volumeThrottleLock)
        {
            if (!ReferenceEquals(slot.PendingCts, cts))
            {
                return;
            }

            slot.PendingCts = null;
            cts.Dispose();

            if (_isDisposed || slot.PendingVolume is not { } value || value == slot.LastSentVolume)
            {
                slot.PendingVolume = null;
                return;
            }

            pending = value;
            slot.PendingVolume = null;
            slot.LastSentVolume = pending;
            slot.LastSentUtc = DateTimeOffset.UtcNow;
        }

        await (isGroup ? SendGroupVolumeSafeAsync(playerId, pending) : SendVolumeSafeAsync(playerId, pending)).ConfigureAwait(false);
    }

    private void CancelAllVolumeThrottles()
    {
        lock (_volumeThrottleLock)
        {
            foreach (var slot in _volumeSlots.Values)
            {
                if (slot.PendingCts is not null)
                {
                    slot.PendingCts.Cancel();
                    slot.PendingCts.Dispose();
                    slot.PendingCts = null;
                }

                slot.PendingVolume = null;
            }

            _volumeSlots.Clear();
        }
    }

    private void DetachAllPlayerHandlers()
    {
        foreach (var player in Players)
        {
            player.VolumeChangedByUser -= OnMemberVolumeChangedByUser;
        }
    }

    private async Task SendVolumeSafeAsync(string playerId, int volume)
    {
        try
        {
            await _service.SetVolumeAsync(playerId, volume);
        }
        catch (Exception ex)
        {
            SetStatusErrorOnUi(ex.Message);
        }
    }

    private async Task SendGroupVolumeSafeAsync(string playerId, int volume)
    {
        try
        {
            await _service.SetGroupVolumeAsync(playerId, volume);
        }
        catch (Exception ex)
        {
            SetStatusErrorOnUi(ex.Message);
        }
    }
}
