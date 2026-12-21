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

    private void OnPlayTrackClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlaylistDetailViewModel vm && sender is Button { DataContext: TrackRowViewModel row })
        {
            _ = vm.PlayTrackCommand.ExecuteAsync(row);
        }
    }

    private void OnAddQueueClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlaylistDetailViewModel vm && sender is Button { DataContext: TrackRowViewModel row })
        {
            _ = vm.AddToQueueCommand.ExecuteAsync(row);
        }
    }

    private void OnToggleFavoriteClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlaylistDetailViewModel vm && sender is Button { DataContext: TrackRowViewModel row })
        {
            _ = vm.ToggleTrackFavoriteCommand.ExecuteAsync(row);
        }
    }

    private void OnTrackArtistClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control control)
        {
            SillyMIDI.Behaviors.TrackRowActions.OpenArtist(control);
        }
    }

    private void OnMoreClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: TrackRowViewModel row } button)
        {
            SillyMIDI.Behaviors.MediaContextMenuBehavior.ShowTrackMenu(button, row);
        }
    }

    private void OnTracksSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is PlaylistDetailViewModel vm && sender is ListBox listBox)
        {
            var selected = listBox.SelectedItems?.OfType<TrackRowViewModel>() ?? [];
            vm.Selection.UpdateSelected(selected);
        }
    }

    private void OnClearSelectionRequested()
    {
        TracksListBox?.SelectedItems?.Clear();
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
