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
    private int _loadVersion;

    public HomeViewModel(IMusicAssistantService service, INavigationService nav)
    {
        _service = service;
        _nav = nav;
        Title = "Home";
    }

    public BulkObservableCollection<RecommendationSectionViewModel> Recommendations { get; } = [];

    public bool HasRecommendations => Recommendations.Count > 0;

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
        var version = Interlocked.Increment(ref _loadVersion);
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var serverUrl = _service.CurrentServerUrl;
            var (recSections, errors) = await Task.Run(async () =>
            {
                var recTask = _service.GetRecommendationsAsync();
                var recentTask = _service.GetRecentlyPlayedAsync(16);

                var errorList = new List<string>();
                IReadOnlyList<Recommendation> recommendations = [];
                IReadOnlyList<Item> recentlyPlayed = [];

                try
                {
                    recommendations = await recTask.ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    errorList.Add(ex.Message);
                }

                try
                {
                    recentlyPlayed = await recentTask.ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    errorList.Add(ex.Message);
                }

                var sections = new List<RecommendationSectionViewModel>();
                var hasRecentlyPlayedSection = false;
                if (recentlyPlayed.Count > 0)
                {
                    var recentCards = recentlyPlayed
                        .Select(i => new MediaCardViewModel(i, serverUrl, artworkSize: 256))
                        .ToList();
                    sections.Add(new RecommendationSectionViewModel("Recently played", null, recentCards, useWrapLayout: true));
                    hasRecentlyPlayedSection = true;
                }

                foreach (var rec in recommendations)
                {
                    if (rec.Items is not { Count: > 0 })
                    {
                        continue;
                    }

                    var title = rec.Name ?? string.Empty;
                    var isRecentlyPlayed = string.Equals(title.Trim(), "Recently played", StringComparison.OrdinalIgnoreCase);
                    if (hasRecentlyPlayedSection && isRecentlyPlayed)
                    {
                        continue;
                    }

                    var cards = rec.Items
                        .Take(12)
                        .Select(i => new MediaCardViewModel(i, serverUrl, artworkSize: 256))
                        .ToList();
                    sections.Add(new RecommendationSectionViewModel(title, rec.Subtitle, cards, isRecentlyPlayed));
                }

                return (sections, errorList);
            });

            if (version != Volatile.Read(ref _loadVersion))
            {
                return;
            }

            if (recSections.Count == 0 && errors.Count >= 2)
            {
                ErrorMessage = $"Failed to load home feed: {errors[0]}";
                IsEmpty = true;
                return;
            }

            Recommendations.ReplaceAll(recSections);

            _loaded = true;
            OnPropertyChanged(nameof(HasRecommendations));
            IsEmpty = Recommendations.Count == 0;
            if (errors.Count > 0 && recSections.Count == 0)
            {
                ErrorMessage = $"Failed to load home feed: {errors[0]}";
            }
        }
        catch (Exception ex)
        {
            if (version == Volatile.Read(ref _loadVersion))
            {
                ErrorMessage = $"Failed to load home feed: {ex.Message}";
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
