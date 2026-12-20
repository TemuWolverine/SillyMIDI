using SillyMIDI.Platform;

namespace SillyMIDI.Windows.Platform;

public sealed class WindowsPlatformPaths : IPlatformPaths
{
    public string GetConfigDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SillyMIDI");

    public string GetImageCacheDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SillyMIDI", "Images");

    public string GetLogDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SillyMIDI", "Logs");
}
