namespace SillyMIDI.Platform;

public sealed record PlatformServices(
    string PlatformName,
    IPlatformPaths Paths,
    IAudioPlaybackService AudioPlayback)
{
    public static PlatformServices CreateDefault() => new(
        PlatformName: "Default",
        Paths: new DefaultPlatformPaths(),
        AudioPlayback: new NullAudioPlaybackService());
}
