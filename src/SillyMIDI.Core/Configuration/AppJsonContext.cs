using System.Text.Json.Serialization;

namespace SillyMIDI.Configuration;

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AppConfig))]
[JsonSerializable(typeof(AppThemeMode))]
public sealed partial class AppJsonContext : JsonSerializerContext
{
}
