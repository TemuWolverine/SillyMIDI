using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class ArtistsView : UserControl
{
    public ArtistsView()
    {
        InitializeComponent();
    }

    private void OnArtistClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ArtistsViewModel vm && sender is Button { DataContext: MediaCardViewModel card })
        {
            vm.OpenArtistCommand.Execute(card);
        }
    }
}
