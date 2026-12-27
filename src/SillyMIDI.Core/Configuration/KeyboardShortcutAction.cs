using System.Text.Json.Serialization;

namespace SillyMIDI.Configuration;

[JsonConverter(typeof(JsonStringEnumConverter<KeyboardShortcutAction>))]
public enum KeyboardShortcutAction
{
    PlayPause,
    SeekBack,
    SeekForward,
    VolumeUp,
    VolumeDown,
    ToggleMute,
    NextTrack,
    PreviousTrack,
    FocusSearch,
    ToggleMiniPlayer,
    GoBack
}
