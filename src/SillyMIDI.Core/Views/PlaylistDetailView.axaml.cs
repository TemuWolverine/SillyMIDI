using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class PlaylistDetailView : UserControl
{
    public PlaylistDetailView()
    {
        InitializeComponent();
    }

    private void OnSavePlaylistDetailsClick(object? sender, RoutedEventArgs e)
    {
        EditPlaylistButton.Flyout?.Hide();
        if (DataContext is PlaylistDetailViewModel vm)
        {
            _ = vm.SavePlaylistDetailsCommand.ExecuteAsync(null);
        }
    }

    private void OnCancelDeleteClick(object? sender, RoutedEventArgs e)
    {
        DeletePlaylistButton.Flyout?.Hide();
    }

    private void OnConfirmDeleteClick(object? sender, RoutedEventArgs e)
    {
        DeletePlaylistButton.Flyout?.Hide();
        if (DataContext is PlaylistDetailViewModel vm)
        {
            _ = vm.DeletePlaylistCommand.ExecuteAsync(null);
        }
    }
}
