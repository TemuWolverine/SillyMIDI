using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class AlbumsViewModel : LibraryPageViewModelBase
{
    public AlbumsViewModel(IMusicAssistantService service, INavigationService nav)
        : base(service, nav, "Albums")
    {
    }

    public BulkObservableCollection<MediaCardViewModel> Albums { get; } = [];

    protected override MediaType FilterMediaType => MediaType.Album;

    public override bool SupportsAlbumTypeFilter => true;

    protected override async Task ReloadCoreAsync()
    {
        var version = NextLoadVersion();
        IsLoading = true;
        IsLoadingMore = false;
        CanLoadMore = false;
        ErrorMessage = null;
        try
        {
            var query = CaptureQuerySnapshot();
            var serverUrl = Service.CurrentServerUrl;
            var (cards, count) = await Task.Run(async () =>
            {
                var items = await Service.GetAlbumsAsync(
                    limit: PageSize,
                    offset: 0,
                    favoriteOnly: query.FavoriteOnly,
                    order: query.OrderBy,
                    genreIds: query.GenreIds,
                    albumTypes: query.AlbumTypes,
                    providers: query.Providers).ConfigureAwait(false);
                var list = items.Select(a => new MediaCardViewModel(a, serverUrl, artworkSize: 256)).ToList();
                return (list, items.Count);
            });

            if (!IsCurrentLoadVersion(version)) return;

            Albums.ReplaceAll(cards);
            CanLoadMore = count >= PageSize;
            IsEmpty = Albums.Count == 0;
            MarkLoaded();
        }
        catch (Exception ex)
        {
            if (IsCurrentLoadVersion(version))
            {
                ErrorMessage = $"Failed to load albums: {ex.Message}";
            }
        }
        finally
        {
            if (IsCurrentLoadVersion(version))
            {
                IsLoading = false;
            }
        }
    }

    protected override async Task LoadMoreCoreAsync()
    {
        if (IsLoading || IsLoadingMore || !CanLoadMore) return;
        var version = CurrentLoadVersion();
        var offset = Albums.Count;
        var query = CaptureQuerySnapshot();
        var serverUrl = Service.CurrentServerUrl;
        IsLoadingMore = true;
        try
        {
            var (cards, count) = await Task.Run(async () =>
            {
                var items = await Service.GetAlbumsAsync(
                    limit: PageSize,
                    offset: offset,
                    favoriteOnly: query.FavoriteOnly,
                    order: query.OrderBy,
                    genreIds: query.GenreIds,
                    albumTypes: query.AlbumTypes,
                    providers: query.Providers).ConfigureAwait(false);
                var list = items.Select(a => new MediaCardViewModel(a, serverUrl, artworkSize: 256)).ToList();
                return (list, items.Count);
            });

            if (!IsCurrentLoadVersion(version)) return;

            Albums.AddRange(cards);
            CanLoadMore = count >= PageSize;
        }
        catch (Exception ex)
        {
            if (IsCurrentLoadVersion(version))
            {
                ErrorMessage = $"Failed to load more albums: {ex.Message}";
            }
        }
        finally
        {
            if (IsCurrentLoadVersion(version))
            {
                IsLoadingMore = false;
            }
        }
    }

    [RelayCommand]
    private void OpenAlbum(MediaCardViewModel? card)
    {
        if (card?.Item is Album album)
        {
            Navigation.OpenAlbum(album);
        }
    }
}
