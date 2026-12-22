using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
    }

    private async void OnCopyPairingTokenClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel vm || string.IsNullOrWhiteSpace(vm.SendspinPairingToken))
        {
            return;
        }

        if (await SillyMIDI.Services.ClipboardHelper.TryCopyTextAsync(this, vm.SendspinPairingToken))
        {
            vm.MarkPairingTokenCopied();
        }
    }

    private async void OnOpenMusicAssistantClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel vm)
        {
            return;
        }

        var uri = vm.GetMusicAssistantPlayersSettingsUri();
        if (uri is null)
        {
            return;
        }

        var launcher = TopLevel.GetTopLevel(this)?.Launcher;
        if (launcher is not null)
        {
            await launcher.LaunchUriAsync(uri);
        }
    }
}
