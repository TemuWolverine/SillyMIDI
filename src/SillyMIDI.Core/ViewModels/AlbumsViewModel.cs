using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class AlbumsViewModel : PageViewModelBase
{
    private const int PageSize = 50;
    private readonly IMusicAssistantService _service;
    private readonly INavigationService _nav;
    private bool _loaded;
    private int _loadVersion;

    public AlbumsViewModel(IMusicAssistantService service, INavigationService nav)
    {
        _service = service;
        _nav = nav;
        Title = "Albums";
    }

    public BulkObservableCollection<MediaCardViewModel> Albums { get; } = [];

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
            var (cards, count) = await Task.Run(async () =>
            {
                var items = await _service.GetAlbumsAsync(limit: PageSize, offset: 0, favoriteOnly: favoritesOnly).ConfigureAwait(false);
                var list = items.Select(a => new MediaCardViewModel(a, serverUrl, artworkSize: 256)).ToList();
                return (list, items.Count);
            });

            if (version != Volatile.Read(ref _loadVersion)) return;

            Albums.ReplaceAll(cards);
            CanLoadMore = count >= PageSize;
            IsEmpty = Albums.Count == 0;
            _loaded = true;
        }
        catch (Exception ex)
        {
            if (version == Volatile.Read(ref _loadVersion))
            {
                ErrorMessage = $"Failed to load albums: {ex.Message}";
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
        var offset = Albums.Count;
        var favoritesOnly = FavoritesOnly;
        var serverUrl = _service.CurrentServerUrl;
        IsLoadingMore = true;
        try
        {
            var (cards, count) = await Task.Run(async () =>
            {
                var items = await _service.GetAlbumsAsync(limit: PageSize, offset: offset, favoriteOnly: favoritesOnly).ConfigureAwait(false);
                var list = items.Select(a => new MediaCardViewModel(a, serverUrl, artworkSize: 256)).ToList();
                return (list, items.Count);
            });

            if (version != Volatile.Read(ref _loadVersion)) return;

            Albums.AddRange(cards);
            CanLoadMore = count >= PageSize;
        }
        catch (Exception ex)
        {
            if (version == Volatile.Read(ref _loadVersion))
            {
                ErrorMessage = $"Failed to load more albums: {ex.Message}";
            }
        }
        finally
        {
            IsLoadingMore = false;
        }
    }

    [RelayCommand]
    private void OpenAlbum(MediaCardViewModel? card)
    {
        if (card?.Item is Album album)
        {
            _nav.OpenAlbum(album);
        }
    }
}
