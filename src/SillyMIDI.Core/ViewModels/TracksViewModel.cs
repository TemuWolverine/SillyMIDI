using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class TracksViewModel : PageViewModelBase
{
    private const int PageSize = 50;
    private readonly IMusicAssistantService _service;
    private readonly INavigationService _nav;
    private bool _loaded;
    private int _loadVersion;

    public TracksViewModel(IMusicAssistantService service, INavigationService nav)
    {
        _service = service;
        _nav = nav;
        Title = "Tracks";
    }

    public BulkObservableCollection<TrackRowViewModel> Tracks { get; } = [];

    [ObservableProperty]
    private bool _favoritesOnly;

    [ObservableProperty]
    private bool _canLoadMore;

    [ObservableProperty]
    private bool _isLoadingMore;

    partial void OnFavoritesOnlyChanged(bool value)
    {
        _ = ReloadAsync();
    }

    public override async Task InitializeAsync()
    {
        if (_loaded) return;
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task ReloadAsync()
    {
        var version = Interlocked.Increment(ref _loadVersion);
        IsLoading = true;
        CanLoadMore = false;
        ErrorMessage = null;
        try
        {
            var favoritesOnly = FavoritesOnly;
            var serverUrl = _service.CurrentServerUrl;
            var (rows, count) = await Task.Run(async () =>
            {
                var items = await _service.GetTracksAsync(limit: PageSize, offset: 0, favoriteOnly: favoritesOnly).ConfigureAwait(false);
                var list = items.Select((t, i) => new TrackRowViewModel(t, serverUrl, i + 1)).ToList();
                return (list, items.Count);
            });

            if (version != Volatile.Read(ref _loadVersion)) return;

            Tracks.ReplaceAll(rows);
            CanLoadMore = count >= PageSize;
            IsEmpty = Tracks.Count == 0;
            _loaded = true;
        }
        catch (Exception ex)
        {
            if (version == Volatile.Read(ref _loadVersion))
            {
                ErrorMessage = $"Failed to load tracks: {ex.Message}";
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
    private async Task LoadMoreAsync()
    {
        if (IsLoading || IsLoadingMore || !CanLoadMore) return;
        var version = Volatile.Read(ref _loadVersion);
        var offset = Tracks.Count;
        var favoritesOnly = FavoritesOnly;
        var serverUrl = _service.CurrentServerUrl;
        IsLoadingMore = true;
        try
        {
            var (rows, count) = await Task.Run(async () =>
            {
                var items = await _service.GetTracksAsync(limit: PageSize, offset: offset, favoriteOnly: favoritesOnly).ConfigureAwait(false);
                var list = items.Select((t, i) => new TrackRowViewModel(t, serverUrl, offset + i + 1)).ToList();
                return (list, items.Count);
            });

            if (version != Volatile.Read(ref _loadVersion)) return;

            Tracks.AddRange(rows);
            CanLoadMore = count >= PageSize;
        }
        catch (Exception ex)
        {
            if (version == Volatile.Read(ref _loadVersion))
            {
                ErrorMessage = $"Failed to load more tracks: {ex.Message}";
            }
        }
        finally
        {
            IsLoadingMore = false;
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

    [RelayCommand]
    private async Task ToggleFavoriteAsync(TrackRowViewModel? row)
    {
        if (row is null) return;
        await _nav.ToggleFavoriteAsync(row.Item);
        row.IsFavorite = row.Item.Favorite  ?? false;
    }
}
