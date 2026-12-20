namespace SillyMIDI.Platform;

public interface IPlatformPaths
{
    string GetConfigDirectory();
    string GetImageCacheDirectory();
    string GetLogDirectory();
}
