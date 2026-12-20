using Avalonia;
using Avalonia.Styling;
using SillyMIDI.Configuration;

namespace SillyMIDI.Services;

public sealed class ThemeService : IThemeService
{
    public AppThemeMode CurrentMode { get; private set; } = AppThemeMode.System;

    public void ApplyTheme(AppThemeMode mode)
    {
        CurrentMode = mode;
        if (Application.Current is null)
        {
            return;
        }

        Application.Current.RequestedThemeVariant = mode switch
        {
            AppThemeMode.Dark => ThemeVariant.Dark,
            AppThemeMode.Light => ThemeVariant.Light,
            _ => ThemeVariant.Default
        };
    }

    public AppThemeMode CycleTheme()
    {
        var next = CurrentMode switch
        {
            AppThemeMode.System => AppThemeMode.Dark,
            AppThemeMode.Dark => AppThemeMode.Light,
            _ => AppThemeMode.System
        };
        ApplyTheme(next);
        return next;
    }
}
