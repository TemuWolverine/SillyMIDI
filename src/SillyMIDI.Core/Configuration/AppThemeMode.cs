using System.Text.Json.Serialization;

namespace SillyMIDI.Configuration;

[JsonConverter(typeof(JsonStringEnumConverter<AppThemeMode>))]
public enum AppThemeMode
{
    System,
    Dark,
    Light
}
