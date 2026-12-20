namespace SillyMIDI.Linux.Playback;

public interface IAudioDeviceEnumerator
{
    IReadOnlyList<AudioDeviceInfo> GetDevices();
    AudioDeviceInfo? GetDefaultDevice();
}
