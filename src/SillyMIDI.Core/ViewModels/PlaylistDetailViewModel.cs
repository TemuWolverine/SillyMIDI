using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class PlaylistDetailViewModel : PageViewModelBase, ITrackRowHost, SillyMIDI.Behaviors.IDragReorderTarget
{
    ICommand ITrackRowHost.PlayTrackCommand => PlayTrackCommand;
    ICommand ITrackRowHost.AddToQueueCommand => AddToQueueCommand;
    ICommand ITrackRowHost.ToggleTrackFavoriteCommand => ToggleTrackFavoriteCommand;
    ICommand ITrackRowHost.OpenTrackArtistCommand => OpenTrackArtistCommand;
    ICommand ITrackRowHost.OpenTrackAlbumCommand => OpenTrackAlbumCommand;

    [RelayCommand]
    private void OpenTrackArtist(TrackRowViewModel? row)
    {
        if (row is { CanOpenArtist: true, PrimaryArtist: { } artist }) _nav.OpenArtist(artist);
    }

    [RelayCommand]
    private void OpenTrackAlbum(TrackRowViewModel? row)
    {
        if (row is { CanOpenAlbum: true, AlbumItem: { } album }) _nav.OpenAlbum(album);
    }
    private readonly IMusicAssistantService _service;
    private readonly INavigationService _nav;
    private List<TrackRowViewModel> _allTracks = [];
    private int _loadVersion;

    public PlaylistDetailViewModel(Playlist playlist, IMusicAssistantService service, INavigationService nav)
    {
        Playlist = playlist;
        _service = service;
        _nav = nav;
        Title = playlist.Name;
        OwnerText = string.IsNullOrWhiteSpace(playlist.Owner) ? "Playlist" : playlist.Owner;
        SummaryText = OwnerText;
        ImageUrl = ImageUrlHelper.ResolveMediaImageUrl(playlist, service.CurrentServerUrl, 512);
        IsFavorite = playlist.Favorite ?? false;
        EditName = playlist.Name ?? string.Empty;
        EditDescription = playlist.Metadata?.Description ?? string.Empty;
        IsEditable = playlist.IsEditable == true;
        Selection = new TrackSelectionState(nav);
        if (IsEditable)
        {
            Selection.OnRemoveSelected = RemoveTracksBatchAsync;
        }
    }

    public Playlist Playlist { get; }
    public string OwnerText { get; }
    public string? ImageUrl { get; }
    public bool IsEditable { get; }

    [ObservableProperty]
    public partial string SummaryText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FilterText { get; set; } = string.Empty;

    partial void OnFilterTextChanged(string value) => ApplyFilter();

    [ObservableProperty]
    public partial bool IsFavorite { get; set; }

    [ObservableProperty]
    public partial string EditName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditDescription { get; set; } = string.Empty;

    public BulkObservableCollection<TrackRowViewModel> Tracks { get; } = [];
    public TrackSelectionState Selection { get; }

    public override async Task InitializeAsync()
    {
        var version = Interlocked.Increment(ref _loadVersion);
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

            if (version != Volatile.Read(ref _loadVersion))
            {
                return;
            }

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
            if (version == Volatile.Read(ref _loadVersion))
            {
                ErrorMessage = $"Failed to load playlist tracks: {ex.Message}";
            }
        }
        finally
        {
            if (version == Volatile.Read(ref _loadVersion))
            {
                IsLoading = false;
            }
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
    private async Task TogglePlaylistFavoriteAsync()
    {
        await _nav.ToggleFavoriteAsync(Playlist);
        IsFavorite = Playlist.Favorite ?? false;
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task PlayTrackAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItemAsync(row.Item, PlayMode.Play);
    }

    [RelayCommand]
    private async Task QueueNextAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItemAsync(row.Item, PlayMode.Next);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task AddToQueueAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItemAsync(row.Item, PlayMode.Add);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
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

        var pos = _allTracks.IndexOf(row);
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

    private async Task RemoveTracksBatchAsync(IReadOnlyList<TrackRowViewModel> rows)
    {
        var id = Playlist.ItemId;
        if (!IsEditable || rows.Count == 0 || string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        var positions = new List<int>(rows.Count);
        foreach (var row in rows)
        {
            var pos = _allTracks.IndexOf(row);
            if (pos >= 0)
            {
                positions.Add(pos);
            }
        }

        if (positions.Count == 0)
        {
            return;
        }

        positions.Sort((a, b) => b.CompareTo(a));
        ErrorMessage = null;
        try
        {
            await _service.RemoveTracksFromPlaylistAsync(id, positions);
            await InitializeAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to remove tracks: {ex.Message}";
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

        var pos = _allTracks.IndexOf(row);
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

    public bool CanReorder => IsEditable && string.IsNullOrWhiteSpace(FilterText) && _allTracks.Count > 1;

    public async Task ReorderAsync(int fromIndex, int toIndex)
    {
        var id = Playlist.ItemId;
        if (!CanReorder || string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        if (fromIndex < 0 || fromIndex >= _allTracks.Count ||
            toIndex < 0 || toIndex >= _allTracks.Count ||
            fromIndex == toIndex)
        {
            return;
        }

        var row = _allTracks[fromIndex];
        ErrorMessage = null;
        try
        {
            await _service.MovePlaylistTrackAsync(id, fromIndex, toIndex, row.Item.Uri);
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

        var pos = _allTracks.IndexOf(row);
        if (pos < 0 || pos >= _allTracks.Count - 1)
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
