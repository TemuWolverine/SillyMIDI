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
    private readonly LibraryNavigationCallbacks _nav;

    public AlbumDetailViewModel(Album album, IMusicAssistantService service, LibraryNavigationCallbacks nav)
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
        _isFavorite = album.Favorite ?? false;
    }

    public Album Album { get; }
    public string ArtistText { get; }
    public string YearText { get; }
    public string Subtitle { get; }
    public string? ImageUrl { get; }

    [ObservableProperty]
    private bool _isFavorite;

    public BulkObservableCollection<TrackRowViewModel> Tracks { get; } = [];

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

            Tracks.ReplaceAll(rows);
            IsEmpty = Tracks.Count == 0;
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
    private async Task PlayAlbumAsync()
    {
        await _nav.PlayItem(Album, PlayMode.Replace);
    }

    [RelayCommand]
    private async Task QueueAlbumNextAsync()
    {
        await _nav.PlayItem(Album, PlayMode.Next);
    }

    [RelayCommand]
    private async Task AddAlbumToQueueAsync()
    {
        await _nav.PlayItem(Album, PlayMode.Add);
    }

    [RelayCommand]
    private async Task ToggleAlbumFavoriteAsync()
    {
        await _nav.ToggleFavorite(Album);
        IsFavorite = Album.Favorite ?? false;
    }

    [RelayCommand]
    private async Task PlayTrackAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItem(row.Item, PlayMode.Play);
    }

    [RelayCommand]
    private async Task QueueNextAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItem(row.Item, PlayMode.Next);
    }

    [RelayCommand]
    private async Task AddToQueueAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItem(row.Item, PlayMode.Add);
    }

    [RelayCommand]
    private async Task ToggleTrackFavoriteAsync(TrackRowViewModel? row)
    {
        if (row is null) return;
        await _nav.ToggleFavorite(row.Item);
        row.IsFavorite = row.Item.Favorite ?? false;
    }
}
