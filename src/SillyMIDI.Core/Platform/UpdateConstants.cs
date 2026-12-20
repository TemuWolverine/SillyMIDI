using System.Reflection;

namespace SillyMIDI.Platform;

public static class UpdateConstants
{
    public const string GitHubRepositoryUrl = "https://github.com/TemuWolverine/WateryTart";

    public static string GetDisplayVersion()
    {
        var assembly = Assembly.GetEntryAssembly();
        var infoVersion = assembly?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(infoVersion))
        {
            var plusIndex = infoVersion.IndexOf('+');
            return plusIndex >= 0 ? infoVersion[..plusIndex] : infoVersion;
        }

        var version = assembly?.GetName().Version;
        return version is not null ? version.ToString(3) : "1.0.0";
    }
}
