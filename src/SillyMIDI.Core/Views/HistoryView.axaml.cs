using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class HistoryView : UserControl
{
    public HistoryView()
    {
        InitializeComponent();
    }

    private void OnPlayTrackClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is HistoryViewModel vm && sender is Button { DataContext: TrackRowViewModel row })
        {
            _ = vm.PlayTrackCommand.ExecuteAsync(row);
        }
    }

    private void OnAddQueueClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is HistoryViewModel vm && sender is Button { DataContext: TrackRowViewModel row })
        {
            _ = vm.AddToQueueCommand.ExecuteAsync(row);
        }
    }

    private void OnToggleFavoriteClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is HistoryViewModel vm && sender is Button { DataContext: TrackRowViewModel row })
        {
            _ = vm.ToggleFavoriteCommand.ExecuteAsync(row);
        }
    }

    private void OnTrackArtistClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is HistoryViewModel vm && sender is Button { DataContext: TrackRowViewModel row })
        {
            vm.OpenTrackArtistCommand.Execute(row);
        }
    }

    private void OnTrackAlbumClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is HistoryViewModel vm && sender is Button { DataContext: TrackRowViewModel row })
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
}
