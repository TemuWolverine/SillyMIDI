using SillyMIDI.Configuration;

namespace SillyMIDI.Services;

public interface IThemeService
{
    AppThemeMode CurrentMode { get; }

    void ApplyTheme(AppThemeMode mode);
    AppThemeMode CycleTheme();
}
