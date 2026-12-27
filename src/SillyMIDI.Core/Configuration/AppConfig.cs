using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace SillyMIDI.Configuration;

public sealed class AppConfig
{
    public string? ServerUrl { get; set; }
    public string? AuthToken { get; set; }
    public string? LastSelectedPlayerId { get; set; }
    public string? SendspinOutputDeviceId { get; set; }
    public AppThemeMode ThemeMode { get; set; } = AppThemeMode.System;
    public bool DynamicColorEnabled { get; set; } = true;
    public bool ShowRemainingTime { get; set; }
    public bool MinimizeToTray { get; set; }
    public bool CloseToTray { get; set; }
    public bool AlwaysOnTop { get; set; }
    public bool IsSidebarExpanded { get; set; }
    public bool StartInMiniPlayer { get; set; }
    public bool AutoCheckForUpdates { get; set; } = true;
    public bool LoggingEnabled { get; set; }

    [JsonConverter(typeof(JsonStringEnumConverter<LogLevel>))]
    public LogLevel FileLogLevel { get; set; } = LogLevel.Information;

    public List<string> RecentSearches { get; set; } = [];

    public Dictionary<KeyboardShortcutAction, string> KeyboardShortcuts { get; set; } = [];

    public SidebarVisibilitySettings SidebarVisibility { get; set; } = new();

    public WindowPlacementSettings? WindowPlacement { get; set; }

    public WindowPlacementSettings? MiniPlayerPlacement { get; set; }
}
