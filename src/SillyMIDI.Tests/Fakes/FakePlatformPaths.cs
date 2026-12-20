using SillyMIDI.Platform;

namespace SillyMIDI.Tests.Fakes;

internal sealed class FakePlatformPaths(string configDir, string cacheDir, string? logDir = null) : IPlatformPaths
{
    public string GetConfigDirectory() => configDir;
    public string GetImageCacheDirectory() => cacheDir;
    public string GetLogDirectory() => logDir ?? Path.Combine(configDir, "logs");
}
