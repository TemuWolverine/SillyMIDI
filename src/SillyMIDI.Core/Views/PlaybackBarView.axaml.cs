using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class PlaybackBarView : UserControl
{
    public PlaybackBarView()
    {
        InitializeComponent();
    }

    private void OnPlayerRowClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlaybackBarViewModel vm &&
            sender is Button { DataContext: PlayerItemViewModel player })
        {
            _ = vm.SelectPlayerCommand.ExecuteAsync(player);
            PlayerPickerButton.Flyout?.Hide();
        }
    }

    private void OnPlayerPowerClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlaybackBarViewModel vm &&
            sender is Button { DataContext: PlayerItemViewModel player })
        {
            _ = vm.TogglePlayerPowerCommand.ExecuteAsync(player);
        }
    }

    private void OnPlayerGroupCheckClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlaybackBarViewModel vm &&
            sender is CheckBox { DataContext: PlayerItemViewModel player })
        {
            _ = vm.TogglePlayerGroupMembershipCommand.ExecuteAsync(player);
        }
    }

    private void OnPlayerMuteClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlaybackBarViewModel vm &&
            sender is Button { DataContext: PlayerItemViewModel player })
        {
            _ = vm.TogglePlayerMuteCommand.ExecuteAsync(player);
        }
    }
}
