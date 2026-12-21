using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class AlbumDetailViewModel : PageViewModelBase
{
    private readonly IMusicAssistantService _service;
    private readonly INavigationService _nav;
    private List<TrackRowViewModel> _allTracks = [];

    public AlbumDetailViewModel(Album album, IMusicAssistantService service, INavigationService nav)
    {
        Album = album;
        _service = service;
        _nav = nav;
        Title = album.Name;
        ArtistText = album.Artists is { Count: > 0 }
            ? string.Join(", ", album.Artists.Select(a => a.Name))
            : "Unknown artist";
        YearText = album.Year is > 0 ? album.Year.Value.ToString() : string.Empty;
        _subtitle = string.IsNullOrEmpty(YearText) ? ArtistText : $"{ArtistText} · {YearText}";
        ImageUrl = ImageUrlHelper.ResolveMediaImageUrl(album, service.CurrentServerUrl, 512);
        _isFavorite = album.Favorite ?? false;
    }

    public Album Album { get; }
    public string ArtistText { get; }
    public string YearText { get; }
    public string? ImageUrl { get; }

    [ObservableProperty]
    private string _subtitle = string.Empty;

    [ObservableProperty]
    private string _filterText = string.Empty;

    [ObservableProperty]
    private bool _isFavorite;

    partial void OnFilterTextChanged(string value) => ApplyFilter();

    public BulkObservableCollection<TrackRowViewModel> Tracks { get; } = [];
    public BulkObservableCollection<TrackRowViewModel> SelectedTracks { get; } = [];

    public bool HasSelectedTracks => SelectedTracks.Count > 0;
    public string SelectedTracksSummary => SelectedTracks.Count == 1 ? "1 track selected" : $"{SelectedTracks.Count} tracks selected";

    public void UpdateSelectedTracks(IEnumerable<TrackRowViewModel> selected)
    {
        SelectedTracks.ReplaceAll(selected.ToList());
        OnPropertyChanged(nameof(HasSelectedTracks));
        OnPropertyChanged(nameof(SelectedTracksSummary));
    }

    [RelayCommand]
    private void ClearSelection()
    {
        SelectedTracks.Clear();
        OnPropertyChanged(nameof(HasSelectedTracks));
        OnPropertyChanged(nameof(SelectedTracksSummary));
    }

    [RelayCommand]
    private async Task QueueSelectedNextAsync()
    {
        var items = SelectedTracks.ToList();
        for (var i = items.Count - 1; i >= 0; i--)
        {
            await _nav.PlayItemAsync(items[i].Item, PlayMode.Next);
        }
        ClearSelection();
    }

    [RelayCommand]
    private async Task AddSelectedToQueueAsync()
    {
        var items = SelectedTracks.ToList();
        foreach (var row in items)
        {
            await _nav.PlayItemAsync(row.Item, PlayMode.Add);
        }
        ClearSelection();
    }

    public override async Task InitializeAsync()
    {
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var provider = Album.GetProviderInstance() ?? "library";
            var id = Album.ItemId ?? string.Empty;
            var serverUrl = _service.CurrentServerUrl;

            var rows = await Task.Run(async () =>
            {
                var tracks = await _service.GetAlbumTracksAsync(id, provider).ConfigureAwait(false);
                return tracks.Select((t, i) => new TrackRowViewModel(t, serverUrl, i + 1)).ToList();
            });

            _allTracks = rows;
            var totalSeconds = rows.Sum(r => r.DurationSeconds);
            var baseSubtitle = string.IsNullOrEmpty(YearText) ? ArtistText : $"{ArtistText} · {YearText}";
            var countText = rows.Count == 1 ? "1 track" : $"{rows.Count} tracks";
            Subtitle = totalSeconds > 0
                ? $"{baseSubtitle} · {countText} · {TrackRowViewModel.FormatTime(totalSeconds)}"
                : $"{baseSubtitle} · {countText}";

            ApplyFilter();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to load album tracks: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void ApplyFilter()
    {
        var query = FilterText.Trim();
        var filtered = string.IsNullOrEmpty(query)
            ? _allTracks
            : _allTracks.Where(t =>
                (t.Title?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                t.ArtistName.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        var isMultiDisc = _allTracks.Select(t => t.DiscNumber).Distinct().Count() > 1;
        var lastDisc = -1;
        foreach (var row in filtered)
        {
            row.ShowDiscHeader = isMultiDisc && row.DiscNumber != lastDisc;
            lastDisc = row.DiscNumber;
        }

        Tracks.ReplaceAll(filtered);
        IsEmpty = Tracks.Count == 0;
    }

    [RelayCommand]
    private async Task PlayAlbumAsync()
    {
        await _nav.PlayItemAsync(Album, PlayMode.Replace);
    }

    [RelayCommand]
    private async Task ShufflePlayAlbumAsync()
    {
        await _nav.ShufflePlayItemAsync(Album);
    }

    [RelayCommand]
    private async Task StartAlbumRadioAsync()
    {
        await _nav.PlayItemAsync(Album, PlayMode.Replace, radioMode: true);
    }

    [RelayCommand]
    private async Task QueueAlbumNextAsync()
    {
        await _nav.PlayItemAsync(Album, PlayMode.Next);
    }

    [RelayCommand]
    private async Task AddAlbumToQueueAsync()
    {
        await _nav.PlayItemAsync(Album, PlayMode.Add);
    }

    [RelayCommand]
    private async Task ToggleAlbumFavoriteAsync()
    {
        await _nav.ToggleFavoriteAsync(Album);
        IsFavorite = Album.Favorite ?? false;
    }

    [RelayCommand]
    private async Task PlayTrackAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItemAsync(row.Item, PlayMode.Play);
    }

    [RelayCommand]
    private async Task QueueNextAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItemAsync(row.Item, PlayMode.Next);
    }

    [RelayCommand]
    private async Task AddToQueueAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItemAsync(row.Item, PlayMode.Add);
    }

    [RelayCommand]
    private async Task ToggleTrackFavoriteAsync(TrackRowViewModel? row)
    {
        if (row is null) return;
        await _nav.ToggleFavoriteAsync(row.Item);
        row.IsFavorite = row.Item.Favorite ?? false;
    }
}
