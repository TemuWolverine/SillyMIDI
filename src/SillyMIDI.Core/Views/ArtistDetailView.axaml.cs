using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class ArtistDetailView : UserControl
{
    public ArtistDetailView()
    {
        InitializeComponent();
    }

    private void OnAlbumClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ArtistDetailViewModel vm && sender is Button { DataContext: MediaCardVm card })
        {
            vm.OpenAlbumCommand.Execute(card);
        }
    }

    private void OnPlayTrackClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ArtistDetailViewModel vm && sender is Button { DataContext: TrackRowVm row })
        {
            _ = vm.PlayTrackCommand.ExecuteAsync(row);
        }
    }

    private void OnAddQueueClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ArtistDetailViewModel vm && sender is Button { DataContext: TrackRowVm row })
        {
            _ = vm.AddToQueueCommand.ExecuteAsync(row);
        }
    }
}
