using Avalonia.Input;

namespace SillyMIDI.Configuration;

/// <summary>
/// Manages customizable keyboard shortcut bindings with conflict detection and defaults.
/// </summary>
public sealed class KeyboardShortcutService
{
    private readonly IAppConfigService _configService;

    public static IReadOnlyDictionary<KeyboardShortcutAction, string> DefaultBindings { get; } =
        new Dictionary<KeyboardShortcutAction, string>
        {
            [KeyboardShortcutAction.PlayPause] = "Space",
            [KeyboardShortcutAction.SeekBack] = "Left",
            [KeyboardShortcutAction.SeekForward] = "Right",
            [KeyboardShortcutAction.VolumeUp] = "Up",
            [KeyboardShortcutAction.VolumeDown] = "Down",
            [KeyboardShortcutAction.ToggleMute] = "M",
            [KeyboardShortcutAction.NextTrack] = "Ctrl+Right",
            [KeyboardShortcutAction.PreviousTrack] = "Ctrl+Left",
            [KeyboardShortcutAction.FocusSearch] = "Ctrl+F",
            [KeyboardShortcutAction.ToggleMiniPlayer] = "Ctrl+M",
            [KeyboardShortcutAction.GoBack] = "Alt+Left"
        };

    public KeyboardShortcutService(IAppConfigService configService)
    {
        ArgumentNullException.ThrowIfNull(configService);
        _configService = configService;
    }

    public string GetBindingString(KeyboardShortcutAction action)
    {
        var map = _configService.Current.KeyboardShortcuts;
        if (map is not null && map.TryGetValue(action, out var custom) && !string.IsNullOrWhiteSpace(custom))
        {
            return custom;
        }

        return DefaultBindings.TryGetValue(action, out var fallback) ? fallback : string.Empty;
    }

    public KeyGesture? GetGesture(KeyboardShortcutAction action)
    {
        var text = GetBindingString(action);
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            return KeyGesture.Parse(text);
        }
        catch
        {
            return null;
        }
    }

    public KeyboardShortcutAction? FindConflict(KeyboardShortcutAction action, string gestureText)
    {
        if (string.IsNullOrWhiteSpace(gestureText))
        {
            return null;
        }

        KeyGesture parsed;
        try
        {
            parsed = KeyGesture.Parse(gestureText);
        }
        catch
        {
            return null;
        }

        foreach (var candidate in Enum.GetValues<KeyboardShortcutAction>())
        {
            if (candidate == action)
            {
                continue;
            }

            if (GetGesture(candidate) is { } existing &&
                existing.Key == parsed.Key &&
                existing.KeyModifiers == parsed.KeyModifiers)
            {
                return candidate;
            }
        }

        return null;
    }

    public Task SetBindingAsync(KeyboardShortcutAction action, string gestureText)
    {
        return _configService.UpdateAsync(cfg =>
        {
            cfg.KeyboardShortcuts ??= new Dictionary<KeyboardShortcutAction, string>();
            cfg.KeyboardShortcuts[action] = gestureText.Trim();
        });
    }

    public Task ResetToDefaultsAsync()
    {
        return _configService.UpdateAsync(cfg =>
        {
            cfg.KeyboardShortcuts = new Dictionary<KeyboardShortcutAction, string>(DefaultBindings);
        });
    }

    public KeyboardShortcutAction? Match(KeyEventArgs e, bool isTextInputFocused)
    {
        if (e.Key == Key.None)
        {
            return null;
        }

        // Ignore unmodified keys when the user is typing in a TextBox / editable control.
        if (isTextInputFocused && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)
        {
            return null;
        }

        foreach (var action in Enum.GetValues<KeyboardShortcutAction>())
        {
            var gesture = GetGesture(action);
            if (gesture is not null && gesture.Matches(e))
            {
                return action;
            }
        }

        return null;
    }
}
