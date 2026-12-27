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

    public Func<IReadOnlyList<TrackRowViewModel>, Task>? OnRemoveSelected { get; set; }

    public bool CanRemoveSelected => HasSelectedTracks && OnRemoveSelected is not null;

    public string SelectedTracksSummary =>
        SelectedTracks.Count == 1 ? "1 track selected" : $"{SelectedTracks.Count} tracks selected";

    public void UpdateSelected(IEnumerable<TrackRowViewModel> selected)
    {
        SelectedTracks.ReplaceAll(selected.ToList());
        OnPropertyChanged(nameof(HasSelectedTracks));
        OnPropertyChanged(nameof(CanRemoveSelected));
        OnPropertyChanged(nameof(SelectedTracksSummary));
    }

    public void SelectAll(IEnumerable<TrackRowViewModel> all)
    {
        UpdateSelected(all);
    }

    public IReadOnlyList<string> GetSelectedUris()
    {
        var uris = new List<string>(SelectedTracks.Count);
        foreach (var row in SelectedTracks)
        {
            if (!string.IsNullOrWhiteSpace(row.Item.Uri))
            {
                uris.Add(row.Item.Uri);
            }
        }
        return uris;
    }

    [RelayCommand]
    private void Clear()
    {
        SelectedTracks.Clear();
        OnPropertyChanged(nameof(HasSelectedTracks));
        OnPropertyChanged(nameof(CanRemoveSelected));
        OnPropertyChanged(nameof(SelectedTracksSummary));
    }

    [RelayCommand]
    private async Task PlayNowAsync()
    {
        var items = SelectedTracks.ToList();
        if (items.Count == 0)
        {
            return;
        }

        await _nav.PlayItemAsync(items[0].Item, PlayMode.Replace);
        for (var i = 1; i < items.Count; i++)
        {
            await _nav.PlayItemAsync(items[i].Item, PlayMode.Add);
        }

        Clear();
    }

    [RelayCommand]
    private async Task RemoveSelectedAsync()
    {
        if (OnRemoveSelected is not { } handler || SelectedTracks.Count == 0)
        {
            return;
        }

        var items = SelectedTracks.ToList();
        await handler(items);
        Clear();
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
