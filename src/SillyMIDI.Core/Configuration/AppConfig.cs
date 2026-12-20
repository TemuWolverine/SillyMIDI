namespace SillyMIDI.Configuration;

public sealed class AppConfig
{
    public string? ServerUrl { get; set; }
    public string? AuthToken { get; set; }
    public string? LastSelectedPlayerId { get; set; }
    public AppThemeMode ThemeMode { get; set; } = AppThemeMode.System;
    public bool DynamicColorEnabled { get; set; } = true;
    public bool AutoCheckForUpdates { get; set; } = true;
}
