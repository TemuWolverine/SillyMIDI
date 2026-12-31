using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

/// <summary>
/// Coalesces and throttles rapid player/group volume changes before sending commands to Music Assistant.
/// </summary>
internal sealed class VolumeThrottleController : IDisposable
{
    private sealed class Slot
    {
        public int LastSentVolume = -1;
        public DateTimeOffset LastSentUtc = DateTimeOffset.MinValue;
        public int? PendingVolume;
        public CancellationTokenSource? PendingCts;
    }

    private readonly IMusicAssistantService _service;
    private readonly Action<string> _onError;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, Slot> _slots = new(StringComparer.Ordinal);
    private bool _isDisposed;

    public VolumeThrottleController(
        IMusicAssistantService service,
        Action<string> onError,
        TimeSpan interval)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(onError);

        _service = service;
        _onError = onError;
        Interval = interval;
    }

    public TimeSpan Interval { get; set; }

    public void Schedule(string playerId, int level, bool isGroup)
    {
        if (string.IsNullOrEmpty(playerId))
        {
            return;
        }

        var key = isGroup ? $"g:{playerId}" : $"p:{playerId}";
        var sendNow = false;
        CancellationTokenSource? delayedCts = null;
        Slot? targetSlot = null;
        var delay = TimeSpan.Zero;

        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            if (!_slots.TryGetValue(key, out var slot))
            {
                slot = new Slot();
                _slots[key] = slot;
            }

            var now = DateTimeOffset.UtcNow;
            var interval = Interval;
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
            _ = SendSafeAsync(playerId, level, isGroup);
        }
        else if (delayedCts is not null && targetSlot is not null)
        {
            _ = FlushAfterDelayAsync(playerId, isGroup, targetSlot, delay, delayedCts);
        }
    }

    public void CancelAll()
    {
        lock (_lock)
        {
            foreach (var slot in _slots.Values)
            {
                if (slot.PendingCts is not null)
                {
                    slot.PendingCts.Cancel();
                    slot.PendingCts.Dispose();
                    slot.PendingCts = null;
                }

                slot.PendingVolume = null;
            }

            _slots.Clear();
        }
    }

    private async Task FlushAfterDelayAsync(
        string playerId,
        bool isGroup,
        Slot slot,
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
        lock (_lock)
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

        await SendSafeAsync(playerId, pending, isGroup).ConfigureAwait(false);
    }

    private async Task SendSafeAsync(string playerId, int volume, bool isGroup)
    {
        try
        {
            if (isGroup)
            {
                await _service.SetGroupVolumeAsync(playerId, volume);
            }
            else
            {
                await _service.SetVolumeAsync(playerId, volume);
            }
        }
        catch (Exception ex)
        {
            _onError(ex.Message);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _isDisposed = true;
        }

        CancelAll();
    }
}
