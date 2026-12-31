using Avalonia;
using Avalonia.Threading;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

/// <summary>
/// Manages server-backed sleep timer state and local countdown display updates for a player.
/// </summary>
internal sealed class SleepTimerController : IDisposable
{
    private readonly IMusicAssistantService _service;
    private readonly Action<bool, string> _onStateChanged;
    private readonly Action<string> _onError;
    private DispatcherTimer? _timer;
    private DateTimeOffset? _deadlineUtc;
    private SleepTimerMode? _mode;

    public SleepTimerController(
        IMusicAssistantService service,
        Action<bool, string> onStateChanged,
        Action<string> onError)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(onStateChanged);
        ArgumentNullException.ThrowIfNull(onError);

        _service = service;
        _onStateChanged = onStateChanged;
        _onError = onError;
    }

    public async Task SetMinutesAsync(string? playerId, int minutes)
    {
        if (minutes <= 0)
        {
            await CancelAsync(playerId);
            return;
        }

        if (string.IsNullOrEmpty(playerId))
        {
            return;
        }

        try
        {
            var expiresAt = await _service.SetSleepTimerAsync(playerId, seconds: minutes * 60, mode: SleepTimerMode.Duration);
            ApplyServerState(
                expiresAt ?? (DateTimeOffset.UtcNow.AddMinutes(minutes).ToUnixTimeMilliseconds() / 1000.0),
                SleepTimerMode.Duration);
        }
        catch (Exception ex)
        {
            _onError($"Failed to set sleep timer: {ex.Message}");
        }
    }

    public async Task SetEndOfTrackAsync(string? playerId)
    {
        if (string.IsNullOrEmpty(playerId))
        {
            return;
        }

        try
        {
            var expiresAt = await _service.SetSleepTimerAsync(playerId, mode: SleepTimerMode.EndOfItem);
            ApplyServerState(expiresAt, SleepTimerMode.EndOfItem);
        }
        catch (Exception ex)
        {
            _onError($"Failed to set sleep timer: {ex.Message}");
        }
    }

    public async Task CancelAsync(string? playerId)
    {
        if (string.IsNullOrEmpty(playerId))
        {
            ClearLocalState();
            return;
        }

        try
        {
            await _service.ClearSleepTimerAsync(playerId);
            ClearLocalState();
        }
        catch (Exception ex)
        {
            _onError($"Failed to cancel sleep timer: {ex.Message}");
        }
    }

    public void ApplyServerState(double? expiresAtUnixSeconds, SleepTimerMode? mode)
    {
        var hasExpiry = expiresAtUnixSeconds is > 0;
        var hasActiveMode = mode is SleepTimerMode.Duration or SleepTimerMode.EndOfItem or SleepTimerMode.EndOfChapter;

        if (!hasExpiry && !hasActiveMode)
        {
            ClearLocalState();
            return;
        }

        DateTimeOffset? deadline = null;
        if (hasExpiry)
        {
            var candidate = DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Round(expiresAtUnixSeconds!.Value * 1000.0));
            if (candidate > DateTimeOffset.UtcNow || mode is SleepTimerMode.EndOfItem or SleepTimerMode.EndOfChapter)
            {
                deadline = candidate;
            }
            else
            {
                ClearLocalState();
                return;
            }
        }

        _mode = mode ?? (deadline.HasValue ? SleepTimerMode.Duration : null);
        _deadlineUtc = deadline;
        _onStateChanged(true, FormatText());

        if (_deadlineUtc.HasValue)
        {
            EnsureTimerRunning();
        }
        else
        {
            _timer?.Stop();
        }
    }

    public void ClearLocalState()
    {
        _timer?.Stop();
        _deadlineUtc = null;
        _mode = null;
        _onStateChanged(false, string.Empty);
    }

    private void EnsureTimerRunning()
    {
        if (Application.Current is null)
        {
            return;
        }

        if (_timer is null)
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += OnTick;
        }

        _timer.Start();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (_deadlineUtc is not { } deadline)
        {
            _timer?.Stop();
            return;
        }

        var remaining = deadline - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            // Music Assistant executes the actual stop on the server; just clear the local countdown display.
            if (_mode is SleepTimerMode.EndOfItem or SleepTimerMode.EndOfChapter)
            {
                _timer?.Stop();
                _onStateChanged(true, FormatText());
            }
            else
            {
                ClearLocalState();
            }
            return;
        }

        _onStateChanged(true, FormatText());
    }

    private string FormatText()
    {
        if (_mode == SleepTimerMode.EndOfItem)
        {
            return "End of track";
        }

        if (_mode == SleepTimerMode.EndOfChapter)
        {
            return "End of chapter";
        }

        if (_deadlineUtc is not { } deadline)
        {
            return string.Empty;
        }

        var remaining = deadline - DateTimeOffset.UtcNow;
        return remaining > TimeSpan.Zero
            ? TrackRowViewModel.FormatTime(remaining.TotalSeconds)
            : "0:00";
    }

    public void Dispose()
    {
        if (_timer is not null)
        {
            _timer.Stop();
            _timer.Tick -= OnTick;
            _timer = null;
        }
    }
}
