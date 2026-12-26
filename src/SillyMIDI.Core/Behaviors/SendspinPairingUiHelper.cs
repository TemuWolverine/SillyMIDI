using Avalonia.Controls;
using SillyMIDI.Services;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Behaviors;

public static class SendspinPairingUiHelper
{
    public static async Task CopyPairingTokenAsync(Control host, SettingsViewModel settings)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(settings);

        try
        {
            var token = settings.SendspinPairingToken;
            if (string.IsNullOrWhiteSpace(token))
            {
                return;
            }

            if (await ClipboardHelper.TryCopyTextAsync(host, token))
            {
                settings.MarkPairingTokenCopied();
            }
        }
        catch
        {
            // Never allow clipboard errors to escape UI event handlers.
        }
    }

    public static async Task OpenMusicAssistantSettingsAsync(Control host, SettingsViewModel settings, Action<string> onError)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(onError);

        try
        {
            var uri = settings.GetMusicAssistantPlayersSettingsUri();
            if (uri is null)
            {
                return;
            }

            var launcher = TopLevel.GetTopLevel(host)?.Launcher;
            if (launcher is not null)
            {
                await launcher.LaunchUriAsync(uri);
            }
        }
        catch (Exception ex)
        {
            onError($"Could not open Music Assistant: {ex.Message}");
        }
    }
}
