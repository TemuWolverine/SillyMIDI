using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.Behaviors;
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
        if (DataContext is SettingsViewModel vm)
        {
            await SendspinPairingUiHelper.CopyPairingTokenAsync(this, vm);
        }
    }

    private async void OnOpenMusicAssistantClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel vm)
        {
            await SendspinPairingUiHelper.OpenMusicAssistantSettingsAsync(this, vm, msg => vm.SendspinActionMessage = msg);
        }
    }
}
