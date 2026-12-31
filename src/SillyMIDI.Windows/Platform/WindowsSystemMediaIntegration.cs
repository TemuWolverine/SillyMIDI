using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using SillyMIDI.Platform;
using Windows.Media;
using Windows.Media.Playback;
using Windows.Storage.Streams;

namespace SillyMIDI.Windows.Platform;

/// <summary>
/// Windows System Media Transport Controls (SMTC) integration for the volume/media flyout,
/// lock screen, and hardware media keys. Falls back to Win32 RegisterHotKey if SMTC is unavailable.
/// </summary>
public sealed partial class WindowsSystemMediaIntegration : ISystemMediaIntegration
{
    private const int WmHotkey = 0x0312;
    private const int WmQuit = 0x0012;

    private const int HotkeyPlayPause = 1;
    private const int HotkeyNext = 2;
    private const int HotkeyPrevious = 3;
    private const int HotkeyStop = 4;

    private const uint VkMediaNextTrack = 0xB0;
    private const uint VkMediaPrevTrack = 0xB1;
    private const uint VkMediaStop = 0xB2;
    private const uint VkMediaPlayPause = 0xB3;
    private const uint ModNoRepeat = 0x4000;

    private readonly ILogger<WindowsSystemMediaIntegration> _logger;
    private readonly Lock _stateLock = new();
    private MediaPlayer? _mediaPlayer;
    private SystemMediaTransportControls? _smtc;
    private string? _lastArtworkUrl;
    private DateTimeOffset _lastTimelineUpdateUtc;

    private Thread? _messageThread;
    private uint _messageThreadId;
    private int _disposed;
    private readonly ManualResetEventSlim _started = new(false);

    public WindowsSystemMediaIntegration(ILogger<WindowsSystemMediaIntegration> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    public bool IsSupported => OperatingSystem.IsWindows();

    public event Action? PlayPauseRequested;
    public event Action? PlayRequested;
    public event Action? PauseRequested;
    public event Action? StopRequested;
    public event Action? NextRequested;
    public event Action? PreviousRequested;
    public event Action<TimeSpan>? SeekRequested;

    public void Initialize()
    {
        if (!OperatingSystem.IsWindows() || Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        lock (_stateLock)
        {
            if (_smtc is not null || _messageThread is not null)
            {
                return;
            }

            try
            {
                var player = new MediaPlayer();
                player.CommandManager.IsEnabled = false;
                var smtc = player.SystemMediaTransportControls;
                smtc.IsEnabled = true;
                smtc.IsPlayEnabled = true;
                smtc.IsPauseEnabled = true;
                smtc.IsStopEnabled = true;
                smtc.IsNextEnabled = true;
                smtc.IsPreviousEnabled = true;
                smtc.PlaybackStatus = MediaPlaybackStatus.Closed;

                smtc.ButtonPressed += OnSmtcButtonPressed;
                smtc.PlaybackPositionChangeRequested += OnSmtcPositionChangeRequested;

                _mediaPlayer = player;
                _smtc = smtc;
                _logger.LogInformation("Windows SystemMediaTransportControls initialized.");
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "SMTC unavailable; falling back to Win32 RegisterHotKey media keys.");
            }
        }

        InitializeHotkeyFallback();
    }

    public void UpdateState(MediaMetadataSnapshot snapshot)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        SystemMediaTransportControls? smtc;
        bool clearOnly;
        bool updateArtwork;
        bool updateTimeline;
        lock (_stateLock)
        {
            smtc = _smtc;
            if (smtc is null)
            {
                return;
            }

            clearOnly = string.IsNullOrWhiteSpace(snapshot.Title);
            if (clearOnly)
            {
                ClearLocked(smtc);
                return;
            }

            updateArtwork = !string.Equals(_lastArtworkUrl, snapshot.ArtworkUrl, StringComparison.Ordinal);
            if (updateArtwork)
            {
                _lastArtworkUrl = snapshot.ArtworkUrl;
            }

            var now = DateTimeOffset.UtcNow;
            updateTimeline = snapshot.Duration > TimeSpan.Zero &&
                             (now - _lastTimelineUpdateUtc) >= TimeSpan.FromMilliseconds(500);
            if (updateTimeline)
            {
                _lastTimelineUpdateUtc = now;
            }
        }

        try
        {
            smtc.IsEnabled = true;
            smtc.PlaybackStatus = !snapshot.CanControlPlayback
                ? MediaPlaybackStatus.Stopped
                : snapshot.IsPlaying
                    ? MediaPlaybackStatus.Playing
                    : MediaPlaybackStatus.Paused;

            var updater = smtc.DisplayUpdater;
            updater.Type = MediaPlaybackType.Music;
            var music = updater.MusicProperties;
            music.Title = snapshot.Title ?? string.Empty;
            music.Artist = snapshot.Artist ?? string.Empty;
            music.AlbumTitle = snapshot.Album ?? string.Empty;

            if (updateArtwork)
            {
                if (!string.IsNullOrWhiteSpace(snapshot.ArtworkUrl) &&
                    Uri.TryCreate(snapshot.ArtworkUrl, UriKind.Absolute, out var artUri))
                {
                    updater.Thumbnail = RandomAccessStreamReference.CreateFromUri(artUri);
                }
                else
                {
                    updater.Thumbnail = null;
                }
            }

            updater.Update();

            if (updateTimeline)
            {
                var pos = snapshot.Position < TimeSpan.Zero
                    ? TimeSpan.Zero
                    : snapshot.Position > snapshot.Duration
                        ? snapshot.Duration
                        : snapshot.Position;

                smtc.UpdateTimelineProperties(new SystemMediaTransportControlsTimelineProperties
                {
                    StartTime = TimeSpan.Zero,
                    MinSeekTime = TimeSpan.Zero,
                    EndTime = snapshot.Duration,
                    MaxSeekTime = snapshot.Duration,
                    Position = pos
                });
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to update Windows SMTC state.");
        }
    }

    public void Clear()
    {
        lock (_stateLock)
        {
            if (_smtc is { } smtc)
            {
                ClearLocked(smtc);
            }
        }
    }

    private void ClearLocked(SystemMediaTransportControls smtc)
    {
        try
        {
            _lastArtworkUrl = null;
            smtc.PlaybackStatus = MediaPlaybackStatus.Closed;
            smtc.DisplayUpdater.ClearAll();
            smtc.DisplayUpdater.Update();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to clear Windows SMTC state.");
        }
    }

    private void OnSmtcButtonPressed(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
    {
        switch (args.Button)
        {
            case SystemMediaTransportControlsButton.Play:
                if (PlayRequested is { } play) play();
                else PlayPauseRequested?.Invoke();
                break;
            case SystemMediaTransportControlsButton.Pause:
                if (PauseRequested is { } pause) pause();
                else PlayPauseRequested?.Invoke();
                break;
            case SystemMediaTransportControlsButton.Stop:
                StopRequested?.Invoke();
                break;
            case SystemMediaTransportControlsButton.Next:
                NextRequested?.Invoke();
                break;
            case SystemMediaTransportControlsButton.Previous:
                PreviousRequested?.Invoke();
                break;
        }
    }

    private void OnSmtcPositionChangeRequested(SystemMediaTransportControls sender, PlaybackPositionChangeRequestedEventArgs args)
    {
        var pos = args.RequestedPlaybackPosition;
        if (pos < TimeSpan.Zero)
        {
            pos = TimeSpan.Zero;
        }

        SeekRequested?.Invoke(pos);
    }

    private void InitializeHotkeyFallback()
    {
        if (_messageThread is not null || Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        _messageThread = new Thread(MessageLoop)
        {
            IsBackground = true,
            Name = "SillyMIDI-MediaHotkeys"
        };
        _messageThread.Start();
        _started.Wait(TimeSpan.FromSeconds(1));
    }

    private void MessageLoop()
    {
        _messageThreadId = GetCurrentThreadId();

        TryRegister(HotkeyPlayPause, VkMediaPlayPause, "Play/Pause");
        TryRegister(HotkeyNext, VkMediaNextTrack, "Next");
        TryRegister(HotkeyPrevious, VkMediaPrevTrack, "Previous");
        TryRegister(HotkeyStop, VkMediaStop, "Stop");

        _started.Set();

        while (Volatile.Read(ref _disposed) == 0 && GetMessageW(out var msg, nint.Zero, 0, 0) > 0)
        {
            if (msg.Message == WmHotkey)
            {
                switch (msg.WParam.ToInt32())
                {
                    case HotkeyPlayPause:
                        PlayPauseRequested?.Invoke();
                        break;
                    case HotkeyNext:
                        NextRequested?.Invoke();
                        break;
                    case HotkeyPrevious:
                        PreviousRequested?.Invoke();
                        break;
                    case HotkeyStop:
                        StopRequested?.Invoke();
                        break;
                }
            }
        }

        UnregisterHotKey(nint.Zero, HotkeyPlayPause);
        UnregisterHotKey(nint.Zero, HotkeyNext);
        UnregisterHotKey(nint.Zero, HotkeyPrevious);
        UnregisterHotKey(nint.Zero, HotkeyStop);
    }

    private void TryRegister(int id, uint vk, string label)
    {
        if (!RegisterHotKey(nint.Zero, id, ModNoRepeat, vk))
        {
            _logger.LogDebug("Could not register Windows media hotkey {Label} (error {ErrorCode}).", label, Marshal.GetLastWin32Error());
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        MediaPlayer? player;
        SystemMediaTransportControls? smtc;
        lock (_stateLock)
        {
            smtc = _smtc;
            player = _mediaPlayer;
            _smtc = null;
            _mediaPlayer = null;
        }

        if (smtc is not null)
        {
            try
            {
                smtc.ButtonPressed -= OnSmtcButtonPressed;
                smtc.PlaybackPositionChangeRequested -= OnSmtcPositionChangeRequested;
                smtc.IsEnabled = false;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Ignored error while disposing Windows SMTC.");
            }
        }

        try
        {
            player?.Dispose();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Ignored error while disposing SMTC MediaPlayer.");
        }

        var thread = _messageThread;
        _messageThread = null;
        if (thread is not null)
        {
            _started.Wait(TimeSpan.FromSeconds(1));
            var threadId = Volatile.Read(ref _messageThreadId);
            if (threadId != 0)
            {
                PostThreadMessageW(threadId, WmQuit, nint.Zero, nint.Zero);
            }

            if (thread.Join(TimeSpan.FromMilliseconds(500)))
            {
                _started.Dispose();
            }
        }
        else
        {
            _started.Dispose();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public nint Hwnd;
        public uint Message;
        public nint WParam;
        public nint LParam;
        public uint Time;
        public int PtX;
        public int PtY;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint hWnd, int id);

    [LibraryImport("user32.dll")]
    private static partial int GetMessageW(out Msg lpMsg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostThreadMessageW(uint idThread, uint msg, nint wParam, nint lParam);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();
}
