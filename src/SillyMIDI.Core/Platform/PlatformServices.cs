namespace SillyMIDI.Platform;

public sealed record PlatformServices(
    string PlatformName,
    IPlatformPaths Paths,
    IAudioPlaybackService AudioPlayback,
    IUpdateService Updates)
{
    public static PlatformServices CreateDefault() => new(
        PlatformName: "Default",
        Paths: new DefaultPlatformPaths(),
        AudioPlayback: new NullAudioPlaybackService(),
        Updates: NullUpdateService.Instance);
}
