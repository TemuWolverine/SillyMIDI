using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed record ArtistHeroSection(ArtistDetailViewModel ViewModel);

public sealed record ArtistAlbumsSection(ArtistDetailViewModel ViewModel);

public sealed record ArtistTracksHeaderSection;

public sealed partial class ArtistDetailViewModel : PageViewModelBase
{
    private readonly IMusicAssistantService _service;
    private readonly INavigationService _nav;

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

    public Artist Artist { get; }
    public string? ImageUrl { get; }
    public string? Description { get; }
    public bool HasDescription { get; }
    public bool CanExpandDescription { get; }

    [ObservableProperty]
    public partial bool IsDescriptionExpanded { get; set; }

    public int DescriptionMaxLines => IsDescriptionExpanded ? 0 : 3;
    public string DescriptionToggleText => IsDescriptionExpanded ? "Show less" : "Read more";

    partial void OnIsDescriptionExpandedChanged(bool value)
    {
        OnPropertyChanged(nameof(DescriptionMaxLines));
        OnPropertyChanged(nameof(DescriptionToggleText));
    }

    [RelayCommand]
    private void ToggleDescription() => IsDescriptionExpanded = !IsDescriptionExpanded;
    public BulkObservableCollection<MediaCardViewModel> Albums { get; } = [];
    public BulkObservableCollection<TrackRowViewModel> Tracks { get; } = [];
    public BulkObservableCollection<object> DisplayItems { get; } = [];

    public bool HasAlbums => Albums.Count > 0;
    public bool HasTracks => Tracks.Count > 0;

    public override async Task InitializeAsync()
    {
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var provider = Artist.GetProviderInstance() ?? "library";
            var id = Artist.ItemId ?? string.Empty;
            var serverUrl = _service.CurrentServerUrl;

            var (albumCards, trackRows) = await Task.Run(async () =>
            {
                var albumsTask = _service.GetArtistAlbumsAsync(id, provider);
                var tracksTask = _service.GetArtistTracksAsync(id, provider);
                await Task.WhenAll(albumsTask, tracksTask).ConfigureAwait(false);

                var albums = albumsTask.Result.Select(a => new MediaCardViewModel(a, serverUrl, artworkSize: 256)).ToList();
                var tracks = tracksTask.Result.Select((t, i) => new TrackRowViewModel(t, serverUrl, i + 1)).ToList();
                return (albums, tracks);
            });

            Albums.ReplaceAll(albumCards);
            Tracks.ReplaceAll(trackRows);

            var displayItems = new List<object>(2 + (trackRows.Count > 0 ? 1 + trackRows.Count : 0))
            {
                new ArtistHeroSection(this)
            };
            if (albumCards.Count > 0)
            {
                displayItems.Add(new ArtistAlbumsSection(this));
            }
            if (trackRows.Count > 0)
            {
                displayItems.Add(new ArtistTracksHeaderSection());
                displayItems.AddRange(trackRows);
            }
            DisplayItems.ReplaceAll(displayItems);

            OnPropertyChanged(nameof(HasAlbums));
            OnPropertyChanged(nameof(HasTracks));
            IsEmpty = Albums.Count == 0 && Tracks.Count == 0;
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
    private async Task PlayArtistAsync()
    {
        await _nav.PlayItemAsync(Artist, PlayMode.Replace);
    }

    [RelayCommand]
    private async Task ShufflePlayArtistAsync()
    {
        await _nav.ShufflePlayItemAsync(Artist);
    }

    [RelayCommand]
    private async Task QueueArtistNextAsync()
    {
        await _nav.PlayItemAsync(Artist, PlayMode.Next);
    }

    [RelayCommand]
    private async Task AddArtistToQueueAsync()
    {
        await _nav.PlayItemAsync(Artist, PlayMode.Add);
    }

    [RelayCommand]
    private async Task StartArtistRadioAsync()
    {
        await _nav.PlayItemAsync(Artist, PlayMode.Replace, radioMode: true);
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
}
