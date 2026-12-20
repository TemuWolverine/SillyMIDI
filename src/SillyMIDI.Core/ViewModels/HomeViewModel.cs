using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class HomeViewModel : PageViewModelBase
{
    private readonly IMusicAssistantService _service;
    private readonly INavigationService _nav;
    private bool _loaded;

    public HomeViewModel(IMusicAssistantService service, INavigationService nav)
    {
        _service = service;
        _nav = nav;
        Title = "Home";
    }

    public BulkObservableCollection<RecommendationSectionViewModel> Recommendations { get; } = [];
    public BulkObservableCollection<TrackRowViewModel> RecentlyPlayed { get; } = [];

    public bool HasRecommendations => Recommendations.Count > 0;
    public bool HasRecentlyPlayed => RecentlyPlayed.Count > 0;

    public override async Task InitializeAsync()
    {
        if (_loaded)
        {
            return;
        }

        await ReloadAsync();
    }

    [RelayCommand]
    private async Task ReloadAsync()
    {
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var serverUrl = _service.CurrentServerUrl;
            var (recSections, recentRows) = await Task.Run(async () =>
            {
                var recTask = _service.GetRecommendationsAsync();
                var recentTask = _service.GetRecentlyPlayedAsync(16);
                await Task.WhenAll(recTask, recentTask).ConfigureAwait(false);

                var sections = new List<RecommendationSectionViewModel>();
                if (recentTask.Result.Count > 0)
                {
                    var recentCards = recentTask.Result
                        .Select(i => new MediaCardViewModel(i, serverUrl, artworkSize: 256))
                        .ToList();
                    sections.Add(new RecommendationSectionViewModel("Recently played", null, recentCards, useWrapLayout: true));
                }

                foreach (var rec in recTask.Result)
                {
                    if (rec.Items is not { Count: > 0 })
                    {
                        continue;
                    }

                    var cards = rec.Items
                        .Take(12)
                        .Select(i => new MediaCardViewModel(i, serverUrl, artworkSize: 256))
                        .ToList();
                    var title = rec.Name ?? string.Empty;
                    var useWrapLayout = string.Equals(title.Trim(), "Recently played", StringComparison.OrdinalIgnoreCase);
                    sections.Add(new RecommendationSectionViewModel(title, rec.Subtitle, cards, useWrapLayout));
                }

                var rows = recentTask.Result
                    .Select((track, i) => new TrackRowViewModel(track, serverUrl, i + 1))
                    .ToList();

                return (sections, rows);
            });

            Recommendations.ReplaceAll(recSections);
            RecentlyPlayed.ReplaceAll(recentRows);

            _loaded = true;
            OnPropertyChanged(nameof(HasRecommendations));
            OnPropertyChanged(nameof(HasRecentlyPlayed));
            IsEmpty = Recommendations.Count == 0 && RecentlyPlayed.Count == 0;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to load home feed: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task OpenCardAsync(MediaCardViewModel? card)
    {
        if (card is null)
        {
            return;
        }

        switch (card.Item)
        {
            case Artist artist:
                _nav.OpenArtist(artist);
                break;
            case Album album:
                _nav.OpenAlbum(album);
                break;
            case Playlist playlist:
                _nav.OpenPlaylist(playlist);
                break;
            default:
                if (card.MediaType == MediaType.Artist && !string.IsNullOrEmpty(card.Item.ItemId))
                {
                    _nav.OpenArtist(ToArtist(card.Item));
                }
                else if (card.MediaType == MediaType.Album && !string.IsNullOrEmpty(card.Item.ItemId))
                {
                    _nav.OpenAlbum(ToAlbum(card.Item));
                }
                else if (card.MediaType == MediaType.Playlist && !string.IsNullOrEmpty(card.Item.ItemId))
                {
                    _nav.OpenPlaylist(ToPlaylist(card.Item));
                }
                else
                {
                    await _nav.PlayItemAsync(card.Item, PlayMode.Play);
                }
                break;
        }
    }

    [RelayCommand]
    private async Task PlayTrackAsync(TrackRowViewModel? row)
    {
        if (row is not null)
        {
            await _nav.PlayItemAsync(row.Item, PlayMode.Play);
        }
    }

    [RelayCommand]
    private async Task QueueNextAsync(TrackRowViewModel? row)
    {
        if (row is not null)
        {
            await _nav.PlayItemAsync(row.Item, PlayMode.Next);
        }
    }

    [RelayCommand]
    private async Task AddToQueueAsync(TrackRowViewModel? row)
    {
        if (row is not null)
        {
            await _nav.PlayItemAsync(row.Item, PlayMode.Add);
        }
    }

    internal static Artist ToArtist(MediaItemBase item) => new()
    {
        ItemId = item.ItemId,
        Provider = item.Provider,
        Name = item.Name,
        Uri = item.Uri,
        MediaType = MediaType.Artist,
        ProviderMappings = item.ProviderMappings,
        Image = item.Image,
        Metadata = item.Metadata,
        Favorite = item.Favorite
    };

    internal static Album ToAlbum(MediaItemBase item) => new()
    {
        ItemId = item.ItemId,
        Provider = item.Provider,
        Name = item.Name,
        Uri = item.Uri,
        MediaType = MediaType.Album,
        ProviderMappings = item.ProviderMappings,
        Image = item.Image,
        Metadata = item.Metadata,
        Favorite = item.Favorite,
        Year = item.Year,
        Artists = (item as Item)?.Artists
    };

    internal static Playlist ToPlaylist(MediaItemBase item) => new()
    {
        ItemId = item.ItemId,
        Provider = item.Provider,
        Name = item.Name,
        Uri = item.Uri,
        MediaType = MediaType.Playlist,
        ProviderMappings = item.ProviderMappings,
        Image = item.Image,
        Metadata = item.Metadata,
        Favorite = item.Favorite,
        Owner = (item as Item)?.Owner
    };
}
