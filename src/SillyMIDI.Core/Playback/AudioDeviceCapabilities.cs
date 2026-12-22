namespace SillyMIDI.Playback;

/// <summary>
/// Audio capabilities reported by a platform playback backend.
/// </summary>
public sealed record AudioDeviceCapabilities
{
    public int NativeSampleRate { get; init; } = 48000;
    public int NativeBitDepth { get; init; } = 16;
    public int Channels { get; init; } = 2;

    public bool IsHighResolution => NativeSampleRate > 48000 || NativeBitDepth > 16;

    public string ToDisplayString()
    {
        var hiRes = IsHighResolution ? " Hi-Res" : string.Empty;
        return $"{NativeSampleRate / 1000.0:0.#}kHz/{NativeBitDepth}-bit{hiRes}";
    }
}
