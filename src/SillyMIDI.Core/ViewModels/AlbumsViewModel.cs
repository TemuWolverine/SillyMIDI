using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class AlbumsViewModel : LibraryPageViewModelBase, IMediaCardHost
{
    ICommand IMediaCardHost.OpenCardCommand => OpenAlbumCommand;
    private readonly IReadOnlyList<MediaCardViewModel>? _scopedAlbums;

    public BulkObservableCollection<MediaCardViewModel> Albums { get; } = [];

    public override bool ShowFilters => _scopedAlbums is null;

    public override bool SupportsAlbumTypeFilter => true;

    protected override MediaType FilterMediaType => MediaType.Album;

    public AlbumsViewModel(IMusicAssistantService service, INavigationService nav)
                        : base(service, nav, "Albums")
    {
    }

    private AlbumsViewModel(
        Artist artist,
        IReadOnlyList<MediaCardViewModel> albums,
        IMusicAssistantService service,
        INavigationService nav)
        : base(service, nav, $"{artist.Name} — Albums")
    {
        _scopedAlbums = albums;
    }

    public static AlbumsViewModel ForArtist(
        Artist artist,
        IReadOnlyList<MediaCardViewModel> albums,
        IMusicAssistantService service,
        INavigationService nav)
        => new(artist, albums, service, nav);

    private AlbumsViewModel(
        Genre genre,
        IReadOnlyList<MediaCardViewModel> albums,
        IMusicAssistantService service,
        INavigationService nav)
        : base(service, nav, $"{genre.Name} — Albums")
    {
        _scopedAlbums = albums;
    }

    public static AlbumsViewModel ForGenre(
        Genre genre,
        IReadOnlyList<MediaCardViewModel> albums,
        IMusicAssistantService service,
        INavigationService nav)
        => new(genre, albums, service, nav);

    protected override async Task LoadMoreCoreAsync()
    {
        if (_scopedAlbums is not null || IsLoading || IsLoadingMore || !CanLoadMore) return;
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

    protected override async Task ReloadCoreAsync()
    {
        if (_scopedAlbums is not null)
        {
            Albums.ReplaceAll(_scopedAlbums);
            TotalCount = _scopedAlbums.Count;
            CanLoadMore = false;
            IsEmpty = Albums.Count == 0;
            IsLoading = false;
            MarkLoaded();
            return;
        }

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

    [RelayCommand]
    private void OpenAlbum(MediaCardViewModel? card)
    {
        if (card?.Item is Album album)
        {
            Navigation.OpenAlbum(album);
        }
    }
}