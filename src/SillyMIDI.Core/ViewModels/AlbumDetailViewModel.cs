using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class AlbumDetailViewModel : PageViewModelBase, ITrackRowHost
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
    private readonly INavigationService _nav;
    private readonly IMusicAssistantService _service;
    private List<TrackRowViewModel> _allTracks = [];

    public Album Album { get; }

    public string ArtistText { get; }

    [ObservableProperty]
    public partial string FilterText { get; set; } = string.Empty;

    public string? ImageUrl { get; }

    [ObservableProperty]
    public partial bool IsFavorite { get; set; }

    public TrackSelectionState Selection { get; }

    [ObservableProperty]
    public partial string Subtitle { get; set; } = string.Empty;

    public BulkObservableCollection<TrackRowViewModel> Tracks { get; } = [];

    public string YearText { get; }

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
        Subtitle = string.IsNullOrEmpty(YearText) ? ArtistText : $"{ArtistText} · {YearText}";
        ImageUrl = ImageUrlHelper.ResolveMediaImageUrl(album, service.CurrentServerUrl, 512);
        IsFavorite = album.Favorite ?? false;
        Selection = new TrackSelectionState(nav);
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

    [RelayCommand]
    private async Task AddAlbumToQueueAsync()
    {
        await _nav.PlayItemAsync(Album, PlayMode.Add);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task AddToQueueAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItemAsync(row.Item, PlayMode.Add);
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

    partial void OnFilterTextChanged(string value) => ApplyFilter();

    [RelayCommand]
    private async Task PlayAlbumAsync()
    {
        await _nav.PlayItemAsync(Album, PlayMode.Replace);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task PlayTrackAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItemAsync(row.Item, PlayMode.Play);
    }

    [RelayCommand]
    private async Task QueueAlbumNextAsync()
    {
        await _nav.PlayItemAsync(Album, PlayMode.Next);
    }

    [RelayCommand]
    private async Task QueueNextAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItemAsync(row.Item, PlayMode.Next);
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
    private async Task ToggleAlbumFavoriteAsync()
    {
        await _nav.ToggleFavoriteAsync(Album);
        IsFavorite = Album.Favorite ?? false;
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ToggleTrackFavoriteAsync(TrackRowViewModel? row)
    {
        if (row is null) return;
        await _nav.ToggleFavoriteAsync(row.Item);
        row.IsFavorite = row.Item.Favorite ?? false;
    }
}