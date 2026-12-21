using Microsoft.Extensions.Logging;
using SillyMIDI.Platform;

namespace SillyMIDI.Linux.Platform;

/// <summary>
/// Linux MPRIS (org.mpris.MediaPlayer2) integration host adapter.
/// Full D-Bus export requires adding a NativeAOT-compatible D-Bus client (e.g., Tmds.DBus.Protocol).
/// </summary>
public sealed class LinuxMprisMediaIntegration : ISystemMediaIntegration
{
    private readonly ILogger<LinuxMprisMediaIntegration> _logger;
    private MediaMetadataSnapshot? _lastSnapshot;

    public LinuxMprisMediaIntegration(ILogger<LinuxMprisMediaIntegration> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    public bool IsSupported => false;

    public event Action? PlayPauseRequested { add { } remove { } }
    public event Action? PlayRequested { add { } remove { } }
    public event Action? PauseRequested { add { } remove { } }
    public event Action? StopRequested { add { } remove { } }
    public event Action? NextRequested { add { } remove { } }
    public event Action? PreviousRequested { add { } remove { } }
    public event Action<TimeSpan>? SeekRequested { add { } remove { } }

    public void Initialize()
    {
        _logger.LogDebug("Linux MPRIS integration initialized in stub mode (no D-Bus package configured).");
    }

    public void UpdateState(MediaMetadataSnapshot snapshot)
    {
        _lastSnapshot = snapshot;
    }

    public void Clear()
    {
        _lastSnapshot = null;
    }

    public void Dispose()
    {
        _lastSnapshot = null;
    }
}
