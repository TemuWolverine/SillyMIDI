using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class AlbumsView : UserControl
{
    public AlbumsView()
    {
        InitializeComponent();
    }

    private void OnAlbumClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is AlbumsViewModel vm && sender is Button { DataContext: MediaCardViewModel card })
        {
            vm.OpenAlbumCommand.Execute(card);
        }
    }
}
