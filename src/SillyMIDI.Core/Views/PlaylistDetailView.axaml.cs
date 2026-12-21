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
        if (DataContext is PlaylistDetailViewModel vm && sender is Button { DataContext: TrackRowViewModel row })
        {
            vm.OpenTrackArtistCommand.Execute(row);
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
            vm.UpdateSelectedTracks(selected);
        }
    }

    private void OnClearSelectionClick(object? sender, RoutedEventArgs e)
    {
        TracksListBox?.SelectedItems?.Clear();
        if (DataContext is PlaylistDetailViewModel vm)
        {
            vm.ClearSelectionCommand.Execute(null);
        }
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

    private void OnAddSelectedToPlaylistClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlaylistDetailViewModel vm && sender is Control anchor && vm.SelectedTracks.Count > 0)
        {
            var items = vm.SelectedTracks.Select(r => r.Item).ToList();
            SillyMIDI.Behaviors.PlaylistPickerHelper.OpenAddToPlaylistFlyout(anchor, items);
        }
    }
}
