using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class PlaylistsView : UserControl
{
    public PlaylistsView()
    {
        InitializeComponent();
    }

    private void OnPlaylistClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlaylistsViewModel vm && sender is Button { DataContext: MediaCardVm card })
        {
            vm.OpenPlaylistCommand.Execute(card);
        }
    }
}
