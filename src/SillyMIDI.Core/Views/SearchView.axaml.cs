using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class SearchView : UserControl
{
    public SearchView()
    {
        InitializeComponent();
    }

    private void OnCardClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SearchViewModel vm && sender is Button { DataContext: MediaCardVm card })
        {
            vm.OpenCardCommand.Execute(card);
        }
    }

    private void OnPlayTrackClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SearchViewModel vm && sender is Button { DataContext: TrackRowVm row })
        {
            _ = vm.PlayTrackCommand.ExecuteAsync(row);
        }
    }

    private void OnAddQueueClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SearchViewModel vm && sender is Button { DataContext: TrackRowVm row })
        {
            _ = vm.AddToQueueCommand.ExecuteAsync(row);
        }
    }
}
