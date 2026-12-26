using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class GenreDetailViewModel : PageViewModelBase, IMediaCardHost, ITrackRowHost
{
    ICommand IMediaCardHost.OpenCardCommand => OpenCardCommand;
    ICommand ITrackRowHost.PlayTrackCommand => PlayTrackCommand;
    ICommand ITrackRowHost.AddToQueueCommand => AddToQueueCommand;
    ICommand ITrackRowHost.ToggleTrackFavoriteCommand => ToggleTrackFavoriteCommand;
    ICommand ITrackRowHost.OpenTrackArtistCommand => OpenTrackArtistCommand;
    ICommand ITrackRowHost.OpenTrackAlbumCommand => OpenTrackAlbumCommand;

    public const int MaxDisplayedArtists = 8;
    public const int MaxDisplayedAlbums = 8;
    public const int MaxDisplayedTracks = 15;

    private readonly INavigationService _nav;
    private readonly IMusicAssistantService _service;
    private int _loadVersion;
    private List<MediaCardViewModel> _allArtists = [];
    private List<MediaCardViewModel> _allAlbums = [];
    private List<TrackRowViewModel> _allTracks = [];

    public Genre Genre { get; }
    public string? ImageUrl { get; }
    public BulkObservableCollection<MediaCardViewModel> Artists { get; } = [];
    public BulkObservableCollection<MediaCardViewModel> Albums { get; } = [];
    public BulkObservableCollection<TrackRowViewModel> Tracks { get; } = [];
    public BulkObservableCollection<object> DisplayItems { get; } = [];

    public IReadOnlyList<MediaCardViewModel> AllArtists => _allArtists;
    public IReadOnlyList<MediaCardViewModel> AllAlbums => _allAlbums;
    public IReadOnlyList<TrackRowViewModel> AllTracks => _allTracks;

    public bool HasArtists => Artists.Count > 0;
    public bool HasAlbums => Albums.Count > 0;
    public bool HasTracks => Tracks.Count > 0;
    public bool HasMoreArtists => _allArtists.Count > MaxDisplayedArtists;
    public bool HasMoreAlbums => _allAlbums.Count > MaxDisplayedAlbums;
    public bool HasMoreTracks => _allTracks.Count > MaxDisplayedTracks;

    public GenreDetailViewModel(Genre genre, IMusicAssistantService service, INavigationService nav)
    {
        ArgumentNullException.ThrowIfNull(genre);
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(nav);

        Genre = genre;
        _service = service;
        _nav = nav;
        Title = genre.Name;
        ImageUrl = ImageUrlHelper.ResolveMediaImageUrl(genre, service.CurrentServerUrl, 512);
        DisplayItems.ReplaceAll([new GenreHeroSection(this)]);
    }

    public override async Task InitializeAsync()
    {
        var version = Interlocked.Increment(ref _loadVersion);
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var id = Genre.ItemId ?? string.Empty;
            var serverUrl = _service.CurrentServerUrl;

            var (allArtists, allAlbums, allTracks) = await Task.Run(async () =>
            {
                var artistsTask = _service.GetGenreArtistsAsync(id);
                var albumsTask = _service.GetGenreAlbumsAsync(id);
                var tracksTask = _service.GetGenreTracksAsync(id);
                await Task.WhenAll(artistsTask, albumsTask, tracksTask).ConfigureAwait(false);

                var artists = artistsTask.Result.Select(a => new MediaCardViewModel(a, serverUrl, artworkSize: 240)).ToList();
                var albums = albumsTask.Result.Select(a => new MediaCardViewModel(a, serverUrl, artworkSize: 256)).ToList();
                var tracks = tracksTask.Result.Select((t, i) => new TrackRowViewModel(t, serverUrl, i + 1)).ToList();
                return (artists, albums, tracks);
            });

            if (version != Volatile.Read(ref _loadVersion))
            {
                return;
            }

            _allArtists = allArtists;
            _allAlbums = allAlbums;
            _allTracks = allTracks;

            var visibleArtists = allArtists.Count > MaxDisplayedArtists ? allArtists.Take(MaxDisplayedArtists).ToList() : allArtists;
            var visibleAlbums = allAlbums.Count > MaxDisplayedAlbums ? allAlbums.Take(MaxDisplayedAlbums).ToList() : allAlbums;
            var visibleTracks = allTracks.Count > MaxDisplayedTracks ? allTracks.Take(MaxDisplayedTracks).ToList() : allTracks;

            Artists.ReplaceAll(visibleArtists);
            Albums.ReplaceAll(visibleAlbums);
            Tracks.ReplaceAll(visibleTracks);

            var displayItems = new List<object>(4 + (visibleTracks.Count > 0 ? 1 + visibleTracks.Count : 0))
            {
                new GenreHeroSection(this)
            };
            if (visibleArtists.Count > 0)
            {
                displayItems.Add(new GenreArtistsSection(this));
            }
            if (visibleAlbums.Count > 0)
            {
                displayItems.Add(new GenreAlbumsSection(this));
            }
            if (visibleTracks.Count > 0)
            {
                displayItems.Add(new GenreTracksHeaderSection(this));
                displayItems.AddRange(visibleTracks);
            }

            DisplayItems.ReplaceAll(displayItems);

            OnPropertyChanged(nameof(HasArtists));
            OnPropertyChanged(nameof(HasAlbums));
            OnPropertyChanged(nameof(HasTracks));
            OnPropertyChanged(nameof(HasMoreArtists));
            OnPropertyChanged(nameof(HasMoreAlbums));
            OnPropertyChanged(nameof(HasMoreTracks));
            IsEmpty = _allArtists.Count == 0 && _allAlbums.Count == 0 && _allTracks.Count == 0;
        }
        catch (Exception ex)
        {
            if (version == Volatile.Read(ref _loadVersion))
            {
                ErrorMessage = $"Failed to load genre details: {ex.Message}";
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

    [RelayCommand]
    private void OpenCard(MediaCardViewModel? card)
    {
        switch (card?.Item)
        {
            case Album album:
                _nav.OpenAlbum(album);
                break;
            case Artist artist:
                _nav.OpenArtist(artist);
                break;
        }
    }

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

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ToggleTrackFavoriteAsync(TrackRowViewModel? row)
    {
        if (row is null) return;
        await _nav.ToggleFavoriteAsync(row.Item);
        row.IsFavorite = row.Item.Favorite ?? false;
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task PlayTrackAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItemAsync(row.Item, PlayMode.Play);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task AddToQueueAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItemAsync(row.Item, PlayMode.Add);
    }

    [RelayCommand]
    private async Task PlayGenreAsync() => await _nav.PlayItemAsync(Genre, PlayMode.Replace);

    [RelayCommand]
    private async Task ShufflePlayGenreAsync() => await _nav.ShufflePlayItemAsync(Genre);

    [RelayCommand]
    private async Task QueueGenreNextAsync() => await _nav.PlayItemAsync(Genre, PlayMode.Next);

    [RelayCommand]
    private async Task AddGenreToQueueAsync() => await _nav.PlayItemAsync(Genre, PlayMode.Add);

    [RelayCommand]
    private async Task StartGenreRadioAsync() => await _nav.PlayItemAsync(Genre, PlayMode.Replace, radioMode: true);

    [RelayCommand]
    private void ViewAllArtists() => _nav.Push(ArtistsViewModel.ForGenre(Genre, _allArtists, _service, _nav));

    [RelayCommand]
    private void ViewAllAlbums() => _nav.Push(AlbumsViewModel.ForGenre(Genre, _allAlbums, _service, _nav));

    [RelayCommand]
    private void ViewAllTracks() => _nav.Push(TracksViewModel.ForGenre(Genre, _allTracks, _service, _nav));
}
