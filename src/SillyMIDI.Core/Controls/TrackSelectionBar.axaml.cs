using Avalonia.Controls;
using Avalonia.Interactivity;
using SillyMIDI.Behaviors;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Controls;

public partial class TrackSelectionBar : UserControl
{
    public event Action? ClearRequested;

    public TrackSelectionBar()
    {
        InitializeComponent();
    }

    private void OnAddToPlaylistClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TrackSelectionState state && sender is Control anchor && state.SelectedTracks.Count > 0)
        {
            var items = state.SelectedTracks.Select(r => r.Item).ToList();
            PlaylistPickerHelper.OpenAddToPlaylistFlyout(anchor, items);
        }
    }

    private void OnClearClick(object? sender, RoutedEventArgs e)
    {
        ClearRequested?.Invoke();
        if (DataContext is TrackSelectionState state)
        {
            state.ClearCommand.Execute(null);
        }
    }
}
