using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class ArtistDetailViewModel : PageViewModelBase, IMediaCardHost, ITrackRowHost
{
    ICommand IMediaCardHost.OpenCardCommand => OpenCardCommand;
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

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ToggleTrackFavoriteAsync(TrackRowViewModel? row)
    {
        if (row is null) return;
        await _nav.ToggleFavoriteAsync(row.Item);
        row.IsFavorite = row.Item.Favorite ?? false;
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
    public const int MaxDisplayedAlbums = 5;
    public const int MaxDisplayedTracks = 10;

    private readonly INavigationService _nav;
    private readonly IMusicAssistantService _service;
    private List<MediaCardViewModel> _allAlbums = [];
    private List<TrackRowViewModel> _allTracks = [];

    public BulkObservableCollection<MediaCardViewModel> Albums { get; } = [];

    public IReadOnlyList<MediaCardViewModel> AllAlbums => _allAlbums;

    public IReadOnlyList<TrackRowViewModel> AllTracks => _allTracks;

    public Artist Artist { get; }

    public bool CanExpandDescription { get; }

    public string? Description { get; }

    public int DescriptionMaxLines => IsDescriptionExpanded ? 0 : 3;

    public string DescriptionToggleText => IsDescriptionExpanded ? "Show less" : "Read more";

    public BulkObservableCollection<object> DisplayItems { get; } = [];

    public bool HasAlbums => Albums.Count > 0;

    public bool HasDescription { get; }

    public bool HasMoreAlbums => _allAlbums.Count > MaxDisplayedAlbums;

    public bool HasMoreTracks => _allTracks.Count > MaxDisplayedTracks;

    public bool HasSimilarArtists => SimilarArtists.Count > 0;

    public bool HasTracks => Tracks.Count > 0;

    public string? ImageUrl { get; }

    [ObservableProperty]
    public partial bool IsDescriptionExpanded { get; set; }

    public BulkObservableCollection<MediaCardViewModel> SimilarArtists { get; } = [];

    public BulkObservableCollection<TrackRowViewModel> Tracks { get; } = [];

    public ArtistDetailViewModel(Artist artist, IMusicAssistantService service, INavigationService nav)
    {
        Artist = artist;
        _service = service;
        _nav = nav;
        Title = artist.Name;
        ImageUrl = ImageUrlHelper.ResolveMediaImageUrl(artist, service.CurrentServerUrl, 512);
        Description = artist.Metadata?.Description;
        HasDescription = !string.IsNullOrWhiteSpace(Description);
        CanExpandDescription = (Description?.Length ?? 0) > 180;
        DisplayItems.ReplaceAll([new ArtistHeroSection(this)]);
    }

    public override async Task InitializeAsync()
    {
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var provider = Artist.GetProviderInstance() ?? "library";
            var id = Artist.ItemId ?? string.Empty;
            var serverUrl = _service.CurrentServerUrl;

            var (allAlbums, allTracks, similarArtists) = await Task.Run(async () =>
            {
                var albumsTask = _service.GetArtistAlbumsAsync(id, provider);
                var tracksTask = _service.GetArtistTracksAsync(id, provider);
                var similarTask = LoadSimilarArtistsSafeAsync(id, provider);
                await Task.WhenAll(albumsTask, tracksTask, similarTask).ConfigureAwait(false);

                var albums = albumsTask.Result.Select(a => new MediaCardViewModel(a, serverUrl, artworkSize: 256)).ToList();
                var tracks = tracksTask.Result.Select((t, i) => new TrackRowViewModel(t, serverUrl, i + 1)).ToList();
                var similar = similarTask.Result.Select(a => new MediaCardViewModel(a, serverUrl, artworkSize: 240)).ToList();
                return (albums, tracks, similar);
            });

            _allAlbums = allAlbums;
            _allTracks = allTracks;

            var visibleAlbums = allAlbums.Count > MaxDisplayedAlbums ? allAlbums.Take(MaxDisplayedAlbums).ToList() : allAlbums;
            var visibleTracks = allTracks.Count > MaxDisplayedTracks ? allTracks.Take(MaxDisplayedTracks).ToList() : allTracks;

            Albums.ReplaceAll(visibleAlbums);
            Tracks.ReplaceAll(visibleTracks);
            SimilarArtists.ReplaceAll(similarArtists);

            var displayItems = new List<object>(3 + (visibleTracks.Count > 0 ? 1 + visibleTracks.Count : 0))
            {
                new ArtistHeroSection(this)
            };
            if (visibleAlbums.Count > 0)
            {
                displayItems.Add(new ArtistAlbumsSection(this));
            }
            if (visibleTracks.Count > 0)
            {
                displayItems.Add(new ArtistTracksHeaderSection(this));
                displayItems.AddRange(visibleTracks);
            }
            if (similarArtists.Count > 0)
            {
                displayItems.Add(new ArtistSimilarArtistsSection(this));
            }
            DisplayItems.ReplaceAll(displayItems);

            OnPropertyChanged(nameof(HasAlbums));
            OnPropertyChanged(nameof(HasTracks));
            OnPropertyChanged(nameof(HasMoreAlbums));
            OnPropertyChanged(nameof(HasMoreTracks));
            OnPropertyChanged(nameof(HasSimilarArtists));
            IsEmpty = _allAlbums.Count == 0 && _allTracks.Count == 0 && SimilarArtists.Count == 0;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to load artist details: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task AddArtistToQueueAsync()
    {
        await _nav.PlayItemAsync(Artist, PlayMode.Add);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task AddToQueueAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItemAsync(row.Item, PlayMode.Add);
    }

    private async Task<IReadOnlyList<Artist>> LoadSimilarArtistsSafeAsync(string artistId, string provider)
    {
        try
        {
            return await _service.GetSimilarArtistsAsync(artistId, provider).ConfigureAwait(false);
        }
        catch
        {
            return [];
        }
    }

    partial void OnIsDescriptionExpandedChanged(bool value)
    {
        OnPropertyChanged(nameof(DescriptionMaxLines));
        OnPropertyChanged(nameof(DescriptionToggleText));
    }

    [RelayCommand]
    private void OpenAlbum(MediaCardViewModel? card)
    {
        if (card?.Item is Album album)
        {
            _nav.OpenAlbum(album);
        }
    }

    [RelayCommand]
    private void OpenArtist(MediaCardViewModel? card)
    {
        if (card?.Item is Artist artist)
        {
            _nav.OpenArtist(artist);
        }
    }

    [RelayCommand]
    private async Task PlayArtistAsync()
    {
        await _nav.PlayItemAsync(Artist, PlayMode.Replace);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task PlayTrackAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItemAsync(row.Item, PlayMode.Play);
    }

    [RelayCommand]
    private async Task QueueArtistNextAsync()
    {
        await _nav.PlayItemAsync(Artist, PlayMode.Next);
    }

    [RelayCommand]
    private async Task QueueNextAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItemAsync(row.Item, PlayMode.Next);
    }

    [RelayCommand]
    private async Task ShufflePlayArtistAsync()
    {
        await _nav.ShufflePlayItemAsync(Artist);
    }

    [RelayCommand]
    private async Task StartArtistRadioAsync()
    {
        await _nav.PlayItemAsync(Artist, PlayMode.Replace, radioMode: true);
    }

    [RelayCommand]
    private void ToggleDescription() => IsDescriptionExpanded = !IsDescriptionExpanded;

    [RelayCommand]
    private void ViewAllAlbums()
    {
        _nav.Push(AlbumsViewModel.ForArtist(Artist, _allAlbums, _service, _nav));
    }

    [RelayCommand]
    private void ViewAllTracks()
    {
        _nav.Push(TracksViewModel.ForArtist(Artist, _allTracks, _service, _nav));
    }
}