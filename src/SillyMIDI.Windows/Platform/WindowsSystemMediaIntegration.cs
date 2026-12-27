using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using SillyMIDI.Platform;

namespace SillyMIDI.Windows.Platform;

/// <summary>
/// Windows hardware media key integration using NativeAOT-safe Win32 RegisterHotKey
/// on a dedicated background message loop.
/// Full WinRT SystemMediaTransportControls (SMTC) flyout requires a Windows SDK TFM
/// (e.g., net11.0-windows10.0.19041.0) with CsWinRT projections.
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
    public event Action? PlayRequested { add { } remove { } }
    public event Action? PauseRequested { add { } remove { } }
    public event Action? StopRequested;
    public event Action? NextRequested;
    public event Action? PreviousRequested;
    public event Action<TimeSpan>? SeekRequested { add { } remove { } }

    public void Initialize()
    {
        if (!OperatingSystem.IsWindows() || _messageThread is not null || Volatile.Read(ref _disposed) != 0)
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

    public void UpdateState(MediaMetadataSnapshot snapshot)
    {
        // Hardware media keys are stateless. Metadata push will feed SMTC once a Windows SDK TFM is enabled.
    }

    public void Clear()
    {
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

        var thread = _messageThread;
        _messageThread = null;
        if (thread is not null)
        {
            // Ensure the message thread has captured its thread ID and registered its queue before posting WM_QUIT.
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
