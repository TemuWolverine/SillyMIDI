using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class SearchViewModel : PageViewModelBase
{
    private readonly IMusicAssistantService _service;
    private readonly LibraryNavigationCallbacks _nav;
    private CancellationTokenSource? _debounceCts;
    private int _searchVersion;

    public SearchViewModel(IMusicAssistantService service, LibraryNavigationCallbacks nav)
    {
        _service = service;
        _nav = nav;
        Title = "Search";
        IsEmpty = true;
    }

    [ObservableProperty]
    private string _query = string.Empty;

    [ObservableProperty]
    private bool _libraryOnly;

    public BulkObservableCollection<MediaCardViewModel> Artists { get; } = [];
    public BulkObservableCollection<MediaCardViewModel> Albums { get; } = [];
    public BulkObservableCollection<MediaCardViewModel> Playlists { get; } = [];
    public BulkObservableCollection<TrackRowViewModel> Tracks { get; } = [];

    public bool HasArtists => Artists.Count > 0;
    public bool HasAlbums => Albums.Count > 0;
    public bool HasPlaylists => Playlists.Count > 0;
    public bool HasTracks => Tracks.Count > 0;
    public bool HasAnyResults => HasArtists || HasAlbums || HasPlaylists || HasTracks;

    partial void OnQueryChanged(string value)
    {
        ScheduleSearch();
    }

    partial void OnLibraryOnlyChanged(bool value)
    {
        if (!string.IsNullOrWhiteSpace(Query))
        {
            ScheduleSearch();
        }
    }

    private void ScheduleSearch()
    {
        _debounceCts?.Cancel();
        _debounceCts?.Dispose();
        _debounceCts = new CancellationTokenSource();
        var token = _debounceCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(300, token);
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(ExecuteSearchAsync);
            }
            catch (OperationCanceledException)
            {
            }
        });
    }

    [RelayCommand]
    private async Task ExecuteSearchAsync()
    {
        var term = Query.Trim();
        var version = Interlocked.Increment(ref _searchVersion);
        if (string.IsNullOrEmpty(term))
        {
            ClearResults();
            ErrorMessage = null;
            IsEmpty = true;
            IsLoading = false;
            return;
        }

        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var libraryOnly = LibraryOnly;
            var serverUrl = _service.CurrentServerUrl;
            var (artists, albums, playlists, tracks) = await Task.Run(async () =>
            {
                var results = await _service.SearchAsync(term, limit: 20, libraryOnly: libraryOnly).ConfigureAwait(false);
                var artistCards = results.Artists?.Select(a => new MediaCardViewModel(a, serverUrl, artworkSize: 256)).ToList() ?? [];
                var albumCards = results.Albums?.Select(a => new MediaCardViewModel(a, serverUrl, artworkSize: 256)).ToList() ?? [];
                var playlistCards = results.Playlists?.Select(p => new MediaCardViewModel(p, serverUrl, artworkSize: 256)).ToList() ?? [];
                var trackRows = results.Tracks?.Select((t, i) => new TrackRowViewModel(t, serverUrl, i + 1)).ToList() ?? [];
                return (artistCards, albumCards, playlistCards, trackRows);
            });

            if (version != Volatile.Read(ref _searchVersion))
            {
                return;
            }

            Artists.ReplaceAll(artists);
            Albums.ReplaceAll(albums);
            Playlists.ReplaceAll(playlists);
            Tracks.ReplaceAll(tracks);

            NotifyCounts();
            IsEmpty = !HasAnyResults;
        }
        catch (Exception ex)
        {
            if (version == Volatile.Read(ref _searchVersion))
            {
                ErrorMessage = $"Search failed: {ex.Message}";
            }
        }
        finally
        {
            if (version == Volatile.Read(ref _searchVersion))
            {
                IsLoading = false;
            }
        }
    }

    private void ClearResults()
    {
        Artists.Clear();
        Albums.Clear();
        Playlists.Clear();
        Tracks.Clear();
        NotifyCounts();
    }

    private void NotifyCounts()
    {
        OnPropertyChanged(nameof(HasArtists));
        OnPropertyChanged(nameof(HasAlbums));
        OnPropertyChanged(nameof(HasPlaylists));
        OnPropertyChanged(nameof(HasTracks));
        OnPropertyChanged(nameof(HasAnyResults));
    }

    [RelayCommand]
    private void OpenCard(MediaCardViewModel? card)
    {
        if (card is null) return;
        switch (card.Item)
        {
            case Artist artist: _nav.OpenArtist(artist); break;
            case Album album: _nav.OpenAlbum(album); break;
            case Playlist playlist: _nav.OpenPlaylist(playlist); break;
        }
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
}
