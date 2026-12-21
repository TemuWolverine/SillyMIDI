namespace SillyMIDI.Platform;

public sealed class NullSystemMediaIntegration : ISystemMediaIntegration
{
    public static NullSystemMediaIntegration Instance { get; } = new();

    private NullSystemMediaIntegration()
    {
    }

    public bool IsSupported => false;

    public event Action? PlayPauseRequested { add { } remove { } }
    public event Action? PlayRequested { add { } remove { } }
    public event Action? PauseRequested { add { } remove { } }
    public event Action? StopRequested { add { } remove { } }
    public event Action? NextRequested { add { } remove { } }
    public event Action? PreviousRequested { add { } remove { } }
    public event Action<TimeSpan>? SeekRequested { add { } remove { } }

    public void Initialize() { }
    public void UpdateState(MediaMetadataSnapshot snapshot) { }
    public void Clear() { }
    public void Dispose() { }
}
