using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class HomeView : UserControl
{
    public HomeView()
    {
        InitializeComponent();
    }

    private void OnCardClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is HomeViewModel vm && sender is Button { DataContext: MediaCardViewModel card })
        {
            _ = vm.OpenCardCommand.ExecuteAsync(card);
        }
    }
}
