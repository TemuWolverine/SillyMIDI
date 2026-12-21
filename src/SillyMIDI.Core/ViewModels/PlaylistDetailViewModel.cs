using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class PlaylistDetailViewModel : PageViewModelBase
{
    private readonly IMusicAssistantService _service;
    private readonly INavigationService _nav;
    private List<TrackRowViewModel> _allTracks = [];

    public PlaylistDetailViewModel(Playlist playlist, IMusicAssistantService service, INavigationService nav)
    {
        Playlist = playlist;
        _service = service;
        _nav = nav;
        Title = playlist.Name;
        OwnerText = string.IsNullOrWhiteSpace(playlist.Owner) ? "Playlist" : playlist.Owner;
        _summaryText = OwnerText;
        ImageUrl = ImageUrlHelper.ResolveMediaImageUrl(playlist, service.CurrentServerUrl, 512);
        _isFavorite = playlist.Favorite ?? false;
        _editName = playlist.Name ?? string.Empty;
        _editDescription = playlist.Metadata?.Description ?? string.Empty;
        IsEditable = playlist.IsEditable == true;
    }

    public Playlist Playlist { get; }
    public string OwnerText { get; }
    public string? ImageUrl { get; }
    public bool IsEditable { get; }

    [ObservableProperty]
    private string _summaryText = string.Empty;

    [ObservableProperty]
    private string _filterText = string.Empty;

    partial void OnFilterTextChanged(string value) => ApplyFilter();

    [ObservableProperty]
    private bool _isFavorite;

    [ObservableProperty]
    private string _editName = string.Empty;

    [ObservableProperty]
    private string _editDescription = string.Empty;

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
            var provider = Playlist.GetProviderInstance() ?? "library";
            var id = Playlist.ItemId ?? string.Empty;
            var serverUrl = _service.CurrentServerUrl;

            var rows = await Task.Run(async () =>
            {
                var tracks = await _service.GetPlaylistTracksAsync(id, provider).ConfigureAwait(false);
                return tracks.Select((t, i) => new TrackRowViewModel(t, serverUrl, i + 1)).ToList();
            });

            _allTracks = rows;
            var totalSeconds = rows.Sum(r => r.DurationSeconds);
            var countText = rows.Count == 1 ? "1 track" : $"{rows.Count} tracks";
            SummaryText = totalSeconds > 0
                ? $"{OwnerText} · {countText} · {TrackRowViewModel.FormatTime(totalSeconds)}"
                : $"{OwnerText} · {countText}";

            ApplyFilter();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to load playlist tracks: {ex.Message}";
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
                t.ArtistName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                t.AlbumName.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        Tracks.ReplaceAll(filtered);
        IsEmpty = Tracks.Count == 0;
    }

    [RelayCommand]
    private async Task PlayPlaylistAsync()
    {
        await _nav.PlayItemAsync(Playlist, PlayMode.Replace);
    }

    [RelayCommand]
    private async Task ShufflePlayPlaylistAsync()
    {
        await _nav.ShufflePlayItemAsync(Playlist);
    }

    [RelayCommand]
    private async Task QueuePlaylistNextAsync()
    {
        await _nav.PlayItemAsync(Playlist, PlayMode.Next);
    }

    [RelayCommand]
    private async Task AddPlaylistToQueueAsync()
    {
        await _nav.PlayItemAsync(Playlist, PlayMode.Add);
    }

    [RelayCommand]
    private async Task StartPlaylistRadioAsync()
    {
        await _nav.PlayItemAsync(Playlist, PlayMode.Replace, radioMode: true);
    }

    [RelayCommand]
    private void OpenTrackArtist(TrackRowViewModel? row)
    {
        if (row?.PrimaryArtist is { } artist && row.CanOpenArtist)
        {
            _nav.OpenArtist(artist);
        }
    }

    [RelayCommand]
    private async Task TogglePlaylistFavoriteAsync()
    {
        await _nav.ToggleFavoriteAsync(Playlist);
        IsFavorite = Playlist.Favorite ?? false;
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

    [RelayCommand]
    private async Task SavePlaylistDetailsAsync()
    {
        if (!IsEditable || string.IsNullOrWhiteSpace(EditName))
        {
            return;
        }

        ErrorMessage = null;
        try
        {
            var updated = await _service.UpdatePlaylistAsync(Playlist, EditName, EditDescription);
            if (updated is not null)
            {
                Title = updated.Name ?? EditName.Trim();
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to update playlist: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task DeletePlaylistAsync()
    {
        var id = Playlist.ItemId;
        if (!IsEditable || string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        ErrorMessage = null;
        try
        {
            await _service.DeletePlaylistAsync(id);
            _nav.GoBack();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to delete playlist: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task RemoveTrackAsync(TrackRowViewModel? row)
    {
        var id = Playlist.ItemId;
        if (!IsEditable || row is null || string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        var pos = Tracks.IndexOf(row);
        if (pos < 0)
        {
            return;
        }

        ErrorMessage = null;
        try
        {
            await _service.RemoveTracksFromPlaylistAsync(id, [pos]);
            await InitializeAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to remove track: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task MoveTrackUpAsync(TrackRowViewModel? row)
    {
        var id = Playlist.ItemId;
        if (!IsEditable || row is null || string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        var pos = Tracks.IndexOf(row);
        if (pos <= 0)
        {
            return;
        }

        ErrorMessage = null;
        try
        {
            await _service.MovePlaylistTrackAsync(id, pos, pos - 1, row.Item.Uri);
            await InitializeAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to reorder track: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task MoveTrackDownAsync(TrackRowViewModel? row)
    {
        var id = Playlist.ItemId;
        if (!IsEditable || row is null || string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        var pos = Tracks.IndexOf(row);
        if (pos < 0 || pos >= Tracks.Count - 1)
        {
            return;
        }

        ErrorMessage = null;
        try
        {
            await _service.MovePlaylistTrackAsync(id, pos, pos + 1, row.Item.Uri);
            await InitializeAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to reorder track: {ex.Message}";
        }
    }
}
