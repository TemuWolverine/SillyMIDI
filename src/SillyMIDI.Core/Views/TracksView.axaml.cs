using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class TracksView : UserControl
{
    public TracksView()
    {
        InitializeComponent();
    }

    private void OnPlayTrackClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TracksViewModel vm && sender is Button { DataContext: TrackRowViewModel row })
        {
            _ = vm.PlayTrackCommand.ExecuteAsync(row);
        }
    }

    private void OnAddQueueClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TracksViewModel vm && sender is Button { DataContext: TrackRowViewModel row })
        {
            _ = vm.AddToQueueCommand.ExecuteAsync(row);
        }
    }

    private void OnToggleFavoriteClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TracksViewModel vm && sender is Button { DataContext: TrackRowViewModel row })
        {
            _ = vm.ToggleFavoriteCommand.ExecuteAsync(row);
        }
    }

    private void OnTrackArtistClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TracksViewModel vm && sender is Button { DataContext: TrackRowViewModel row })
        {
            vm.OpenTrackArtistCommand.Execute(row);
        }
    }

    private void OnTrackAlbumClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TracksViewModel vm && sender is Button { DataContext: TrackRowViewModel row })
        {
            vm.OpenTrackAlbumCommand.Execute(row);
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
        if (DataContext is TracksViewModel vm && sender is ListBox listBox)
        {
            var selected = listBox.SelectedItems?.OfType<TrackRowViewModel>() ?? [];
            vm.UpdateSelectedTracks(selected);
        }
    }

    private void OnClearSelectionClick(object? sender, RoutedEventArgs e)
    {
        TracksListBox?.SelectedItems?.Clear();
        if (DataContext is TracksViewModel vm)
        {
            vm.ClearSelectionCommand.Execute(null);
        }
    }

    private void OnAddSelectedToPlaylistClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TracksViewModel vm && sender is Control anchor && vm.SelectedTracks.Count > 0)
        {
            var items = vm.SelectedTracks.Select(r => r.Item).ToList();
            SillyMIDI.Behaviors.PlaylistPickerHelper.OpenAddToPlaylistFlyout(anchor, items);
        }
    }
}
