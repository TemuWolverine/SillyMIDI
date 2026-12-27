namespace SillyMIDI.Playback;

public interface IAudioDeviceEnumerator
{
    IReadOnlyList<AudioDeviceInfo> GetDevices();
    AudioDeviceInfo? GetDefaultDevice();
}
