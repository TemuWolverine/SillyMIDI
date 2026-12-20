using SillyMIDI.Platform;

namespace SillyMIDI.Tests.Fakes;

internal sealed class FakePlatformPaths(string configDir, string cacheDir) : IPlatformPaths
{
    public string GetConfigDirectory() => configDir;
    public string GetImageCacheDirectory() => cacheDir;
}
