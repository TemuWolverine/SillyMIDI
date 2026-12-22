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

    private void OnTracksSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is TracksViewModel vm && sender is ListBox listBox)
        {
            var selected = listBox.SelectedItems?.OfType<TrackRowViewModel>() ?? [];
            vm.Selection.UpdateSelected(selected);
        }
    }

    private void OnClearSelectionRequested()
    {
        TracksListBox?.SelectedItems?.Clear();
    }
}
