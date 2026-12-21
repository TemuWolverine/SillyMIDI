using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

/// <summary>
/// Shared multi-select track state and bulk queue commands used by track-list ViewModels.
/// </summary>
public sealed partial class TrackSelectionState : ObservableObject
{
    private readonly INavigationService _nav;

    public TrackSelectionState(INavigationService nav)
    {
        ArgumentNullException.ThrowIfNull(nav);
        _nav = nav;
    }

    public BulkObservableCollection<TrackRowViewModel> SelectedTracks { get; } = [];

    public bool HasSelectedTracks => SelectedTracks.Count > 0;

    public string SelectedTracksSummary =>
        SelectedTracks.Count == 1 ? "1 track selected" : $"{SelectedTracks.Count} tracks selected";

    public void UpdateSelected(IEnumerable<TrackRowViewModel> selected)
    {
        SelectedTracks.ReplaceAll(selected.ToList());
        OnPropertyChanged(nameof(HasSelectedTracks));
        OnPropertyChanged(nameof(SelectedTracksSummary));
    }

    [RelayCommand]
    private void Clear()
    {
        SelectedTracks.Clear();
        OnPropertyChanged(nameof(HasSelectedTracks));
        OnPropertyChanged(nameof(SelectedTracksSummary));
    }

    [RelayCommand]
    private async Task QueueNextAsync()
    {
        var items = SelectedTracks.ToList();
        for (var i = items.Count - 1; i >= 0; i--)
        {
            await _nav.PlayItemAsync(items[i].Item, PlayMode.Next);
        }

        Clear();
    }

    [RelayCommand]
    private async Task AddToQueueAsync()
    {
        var items = SelectedTracks.ToList();
        foreach (var row in items)
        {
            await _nav.PlayItemAsync(row.Item, PlayMode.Add);
        }

        Clear();
    }
}
