using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class HomeViewModel : PageViewModelBase, IMediaCardHost
{
    ICommand IMediaCardHost.OpenCardCommand => OpenCardCommand;
    public const string PeriodWeek = "week";
    public const string PeriodMonth = "month";
    public const string PeriodYear = "year";
    public const string PeriodAllTime = "all_time";

    private const int MaxRecommendationFetchConcurrency = 4;

    private readonly IMusicAssistantService _service;
    private readonly INavigationService _nav;
    private bool _loaded;
    private int _loadVersion;
    private int _topLoadVersion;

    private RecommendationSectionViewModel? _recentlyPlayedSection;
    private List<RecommendationSectionViewModel> _topSections = [];
    private List<RecommendationSectionViewModel> _recommendationSections = [];

    public HomeViewModel(IMusicAssistantService service, INavigationService nav)
    {
        _service = service;
        _nav = nav;
        Title = "Home";
    }

    public BulkObservableCollection<RecommendationSectionViewModel> Recommendations { get; } = [];

    public bool HasRecommendations => Recommendations.Count > 0;

    public string GreetingSubtitle => !string.IsNullOrWhiteSpace(_service.CurrentUserName)
        ? $"Welcome back, {_service.CurrentUserName}"
        : "Jump back in and discover";

    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(IsTopPeriodWeek),
        nameof(IsTopPeriodMonth),
        nameof(IsTopPeriodYear),
        nameof(IsTopPeriodAllTime))]
    public partial string SelectedTopPeriod { get; set; } = PeriodMonth;

    [ObservableProperty]
    public partial bool IsTopItemsLoading { get; set; }

    [ObservableProperty]
    public partial bool HasTopItems { get; set; }

    public bool IsTopPeriodWeek => string.Equals(SelectedTopPeriod, PeriodWeek, StringComparison.Ordinal);
    public bool IsTopPeriodMonth => string.Equals(SelectedTopPeriod, PeriodMonth, StringComparison.Ordinal);
    public bool IsTopPeriodYear => string.Equals(SelectedTopPeriod, PeriodYear, StringComparison.Ordinal);
    public bool IsTopPeriodAllTime => string.Equals(SelectedTopPeriod, PeriodAllTime, StringComparison.Ordinal);

    public override async Task InitializeAsync()
    {
        if (_loaded)
        {
            return;
        }

        await ReloadAsync();
    }

    [RelayCommand]
    private void OpenHistory() => _nav.Push(new HistoryViewModel(_service, _nav));

    [RelayCommand]
    private async Task ReloadAsync()
    {
        var version = Interlocked.Increment(ref _loadVersion);
        Interlocked.Increment(ref _topLoadVersion);
        IsTopItemsLoading = false;
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var serverUrl = _service.CurrentServerUrl;
            var period = SelectedTopPeriod;

            var (recentSection, topSections, recSections, errors) = await Task.Run(async () =>
            {
                var recentTask = TryInvokeAsync(() => _service.GetRecentlyPlayedAsync(16));
                var topTask = LoadTopSectionsAsync(period, serverUrl);
                var recListTask = TryInvokeAsync(() => _service.GetRecommendationsAsync());

                var errorList = new List<string>();

                var (recentlyPlayed, recentError) = await recentTask.ConfigureAwait(false);
                if (recentError is not null)
                {
                    errorList.Add(recentError);
                }

                RecommendationSectionViewModel? builtRecent = null;
                var hasRecentlyPlayedSection = false;
                if (recentlyPlayed is { Count: > 0 })
                {
                    var recentCards = recentlyPlayed
                        .Select(i => new MediaCardViewModel(i, serverUrl, artworkSize: 256))
                        .ToList();
                    builtRecent = new RecommendationSectionViewModel("Recently played", "Jump back in", recentCards, useWrapLayout: true);
                    hasRecentlyPlayedSection = true;
                }

                var (recommendations, recError) = await recListTask.ConfigureAwait(false);
                if (recError is not null)
                {
                    errorList.Add(recError);
                }

                var (builtTop, topErrors) = await topTask.ConfigureAwait(false);
                errorList.AddRange(topErrors);

                var builtRecs = await BuildRecommendationSectionsAsync(
                    recommendations ?? [],
                    hasRecentlyPlayedSection,
                    serverUrl).ConfigureAwait(false);

                return (builtRecent, builtTop, builtRecs, errorList);
            });

            if (version != Volatile.Read(ref _loadVersion))
            {
                return;
            }

            _recentlyPlayedSection = recentSection;
            _topSections = topSections;
            _recommendationSections = recSections;

            var allSections = ComposeSections();
            Recommendations.ReplaceAll(allSections);
            HasTopItems = _topSections.Count > 0;
            _loaded = true;
            OnPropertyChanged(nameof(HasRecommendations));
            OnPropertyChanged(nameof(GreetingSubtitle));
            IsEmpty = allSections.Count == 0;

            if (allSections.Count == 0 && errors.Count > 0)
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
    private async Task SelectTopPeriodAsync(string? period)
    {
        if (!IsValidPeriod(period) || string.Equals(period, SelectedTopPeriod, StringComparison.Ordinal))
        {
            return;
        }

        SelectedTopPeriod = period;
        if (!_loaded)
        {
            return;
        }

        var loadVersion = Volatile.Read(ref _loadVersion);
        var topVersion = Interlocked.Increment(ref _topLoadVersion);
        var serverUrl = _service.CurrentServerUrl;
        IsTopItemsLoading = true;
        try
        {
            var (topSections, _) = await Task.Run(() => LoadTopSectionsAsync(period, serverUrl));

            if (loadVersion != Volatile.Read(ref _loadVersion) || topVersion != Volatile.Read(ref _topLoadVersion))
            {
                return;
            }

            _topSections = topSections;
            var allSections = ComposeSections();
            Recommendations.ReplaceAll(allSections);
            HasTopItems = _topSections.Count > 0;
            OnPropertyChanged(nameof(HasRecommendations));
            IsEmpty = allSections.Count == 0;
        }
        finally
        {
            if (loadVersion == Volatile.Read(ref _loadVersion) && topVersion == Volatile.Read(ref _topLoadVersion))
            {
                IsTopItemsLoading = false;
            }
        }
    }

    private List<RecommendationSectionViewModel> ComposeSections()
    {
        var count = (_recentlyPlayedSection is not null ? 1 : 0) + _topSections.Count + _recommendationSections.Count;
        var all = new List<RecommendationSectionViewModel>(count);
        if (_recentlyPlayedSection is not null)
        {
            all.Add(_recentlyPlayedSection);
        }

        all.AddRange(_topSections);
        all.AddRange(_recommendationSections);
        return all;
    }

    private async Task<(List<RecommendationSectionViewModel> Sections, List<string> Errors)> LoadTopSectionsAsync(
        string period,
        string? serverUrl)
    {
        var artistsTask = TryInvokeAsync(() => _service.GetTopItemsAsync(MediaType.Artist, period, 12));
        var albumsTask = TryInvokeAsync(() => _service.GetTopItemsAsync(MediaType.Album, period, 12));
        var tracksTask = TryInvokeAsync(() => _service.GetTopItemsAsync(MediaType.Track, period, 12));

        var errors = new List<string>();
        var sections = new List<RecommendationSectionViewModel>(3);
        var subtitle = GetPeriodSubtitle(period);

        await AppendTopSectionAsync("Top artists", subtitle, MediaType.Artist, artistsTask, serverUrl, sections, errors).ConfigureAwait(false);
        await AppendTopSectionAsync("Top albums", subtitle, MediaType.Album, albumsTask, serverUrl, sections, errors).ConfigureAwait(false);
        await AppendTopSectionAsync("Top tracks", subtitle, MediaType.Track, tracksTask, serverUrl, sections, errors).ConfigureAwait(false);

        return (sections, errors);
    }

    private static async Task<(T? Value, string? Error)> TryInvokeAsync<T>(Func<Task<T>> call)
    {
        try
        {
            return (await call().ConfigureAwait(false), null);
        }
        catch (Exception ex)
        {
            return (default, ex.Message);
        }
    }

    private static async Task AppendTopSectionAsync(
        string title,
        string subtitle,
        MediaType fallbackMediaType,
        Task<(IReadOnlyList<TopItemResult>? Value, string? Error)> task,
        string? serverUrl,
        List<RecommendationSectionViewModel> sections,
        List<string> errors)
    {
        var (results, error) = await task.ConfigureAwait(false);
        if (error is not null)
        {
            errors.Add(error);
            return;
        }

        if (results is not { Count: > 0 })
        {
            return;
        }

        var cards = new List<MediaCardViewModel>(results.Count);
        foreach (var result in results)
        {
            if (result.Item is null || string.IsNullOrWhiteSpace(result.Item.Name))
            {
                continue;
            }

            var item = ToItem(result, fallbackMediaType);
            var cardSubtitle = FormatTopItemSubtitle(item, result.PlayCount);
            cards.Add(new MediaCardViewModel(item, serverUrl, subtitleOverride: cardSubtitle, artworkSize: 256));
        }

        if (cards.Count > 0)
        {
            sections.Add(new RecommendationSectionViewModel(title, subtitle, cards, useWrapLayout: false));
        }
    }

    private async Task<List<RecommendationSectionViewModel>> BuildRecommendationSectionsAsync(
        IReadOnlyList<Recommendation> recommendations,
        bool hasRecentlyPlayedSection,
        string? serverUrl)
    {
        if (recommendations.Count == 0)
        {
            return [];
        }

        var entries = new List<(Recommendation Rec, string Title, bool IsRecentlyPlayed)>(recommendations.Count);
        foreach (var rec in recommendations)
        {
            var title = rec.Name ?? string.Empty;
            var isRecentlyPlayed = string.Equals(title.Trim(), "Recently played", StringComparison.OrdinalIgnoreCase);
            if (hasRecentlyPlayedSection && isRecentlyPlayed)
            {
                continue;
            }

            entries.Add((rec, title, isRecentlyPlayed));
        }

        if (entries.Count == 0)
        {
            return [];
        }

        var resolvedItems = new IReadOnlyList<Item>?[entries.Count];
        var fetchIndices = new List<int>();
        for (var i = 0; i < entries.Count; i++)
        {
            var rec = entries[i].Rec;
            if (rec.Items is { Count: > 0 })
            {
                resolvedItems[i] = rec.Items;
            }
            else if (!string.IsNullOrWhiteSpace(rec.Provider) && !string.IsNullOrWhiteSpace(rec.ItemId))
            {
                fetchIndices.Add(i);
            }
        }

        if (fetchIndices.Count > 0)
        {
            using var gate = new SemaphoreSlim(MaxRecommendationFetchConcurrency);
            var fetchTasks = fetchIndices.Select(async index =>
            {
                await gate.WaitAsync().ConfigureAwait(false);
                try
                {
                    var rec = entries[index].Rec;
                    resolvedItems[index] = await _service.GetRecommendationItemsAsync(rec.Provider!, rec.ItemId!).ConfigureAwait(false);
                }
                catch
                {
                    resolvedItems[index] = null;
                }
                finally
                {
                    gate.Release();
                }
            });

            await Task.WhenAll(fetchTasks).ConfigureAwait(false);
        }

        var sections = new List<RecommendationSectionViewModel>(entries.Count);
        for (var i = 0; i < entries.Count; i++)
        {
            var items = resolvedItems[i];
            if (items is not { Count: > 0 })
            {
                continue;
            }

            var entry = entries[i];
            var cards = items
                .Take(12)
                .Select(item => new MediaCardViewModel(item, serverUrl, artworkSize: 256))
                .ToList();
            sections.Add(new RecommendationSectionViewModel(entry.Title, entry.Rec.Subtitle, cards, entry.IsRecentlyPlayed));
        }

        return sections;
    }

    internal static Item ToItem(TopItemResult result, MediaType fallbackMediaType)
    {
        var mapping = result.Item!;
        var mediaType = mapping.MediaType is { } mt && mt != MediaType.Unknown
            ? mt
            : fallbackMediaType;

        var uri = mapping.Uri;
        if (string.IsNullOrWhiteSpace(uri) &&
            !string.IsNullOrWhiteSpace(mapping.Provider) &&
            !string.IsNullOrWhiteSpace(mapping.ItemId))
        {
            var segment = MediaTypeToUriSegment(mediaType);
            if (segment is not null)
            {
                uri = $"{mapping.Provider}://{segment}/{mapping.ItemId}";
            }
        }

        var artists = ExtractArtists(mapping.AdditionalProperties);

        return new Item
        {
            ItemId = mapping.ItemId,
            Provider = mapping.Provider,
            Name = mapping.Name ?? string.Empty,
            Version = mapping.Version,
            SortName = mapping.SortName,
            Uri = uri,
            IsPlayable = mapping.IsPlayable ?? true,
            MediaType = mediaType,
            Available = mapping.Available,
            Image = mapping.Image,
            Year = mapping.Year is > 0 ? (int)mapping.Year.Value : null,
            Artists = artists
        };
    }

    private static List<Artist>? ExtractArtists(Dictionary<string, JsonElement>? additionalProperties)
    {
        if (additionalProperties is null ||
            !additionalProperties.TryGetValue("artists", out var artistsElement) ||
            artistsElement.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var list = new List<Artist>();
        foreach (var entry in artistsElement.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var name = ReadStringProperty(entry, "name");
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            list.Add(new Artist
            {
                ItemId = ReadStringProperty(entry, "item_id"),
                Provider = ReadStringProperty(entry, "provider"),
                Uri = ReadStringProperty(entry, "uri"),
                Name = name,
                MediaType = MediaType.Artist
            });
        }

        return list.Count > 0 ? list : null;
    }

    private static string? ReadStringProperty(JsonElement obj, string propertyName)
    {
        if (obj.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String)
        {
            return prop.GetString();
        }

        return null;
    }

    private static string? MediaTypeToUriSegment(MediaType mediaType) => mediaType switch
    {
        MediaType.Artist => "artist",
        MediaType.Album => "album",
        MediaType.Track => "track",
        MediaType.Playlist => "playlist",
        MediaType.Radio => "radio",
        MediaType.Podcast => "podcast",
        MediaType.Audiobook => "audiobook",
        _ => null
    };

    internal static string? FormatTopItemSubtitle(Item item, long? playCount)
    {
        var playsText = playCount switch
        {
            1 => "1 play",
            > 1 => $"{playCount} plays",
            _ => null
        };

        if (item.Artists is { Count: > 0 } artists)
        {
            var artistNames = string.Join(", ", artists.Select(a => a.Name).Where(n => !string.IsNullOrWhiteSpace(n)));
            if (!string.IsNullOrEmpty(artistNames))
            {
                return playsText is not null ? $"{artistNames} · {playsText}" : null;
            }
        }

        return playsText;
    }

    private static bool IsValidPeriod([NotNullWhen(true)] string? period) =>
        period is PeriodWeek or PeriodMonth or PeriodYear or PeriodAllTime;

    private static string GetPeriodSubtitle(string period) => period switch
    {
        PeriodWeek => "Most played this week",
        PeriodMonth => "Most played this month",
        PeriodYear => "Most played this year",
        PeriodAllTime => "Most played all time",
        _ => "Most played"
    };

    [RelayCommand(AllowConcurrentExecutions = true)]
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
