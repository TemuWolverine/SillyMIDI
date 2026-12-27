using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace SillyMIDI.Configuration;

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AppConfig))]
[JsonSerializable(typeof(KeyboardShortcutAction))]
[JsonSerializable(typeof(Dictionary<KeyboardShortcutAction, string>))]
[JsonSerializable(typeof(SidebarVisibilitySettings))]
[JsonSerializable(typeof(WindowPlacementSettings))]
[JsonSerializable(typeof(AppThemeMode))]
[JsonSerializable(typeof(LogLevel))]
public sealed partial class AppJsonContext : JsonSerializerContext
{
}
