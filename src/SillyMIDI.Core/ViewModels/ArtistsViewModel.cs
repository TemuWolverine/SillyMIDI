using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class ArtistsViewModel : LibraryPageViewModelBase, IMediaCardHost
{
    ICommand IMediaCardHost.OpenCardCommand => OpenArtistCommand;
    public ArtistsViewModel(IMusicAssistantService service, INavigationService nav)
        : base(service, nav, "Artists")
    {
    }

    public BulkObservableCollection<MediaCardViewModel> Artists { get; } = [];

    protected override MediaType FilterMediaType => MediaType.Artist;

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
                var items = await Service.GetArtistsAsync(
                    limit: PageSize,
                    offset: 0,
                    favoriteOnly: query.FavoriteOnly,
                    order: query.OrderBy,
                    genreIds: query.GenreIds,
                    providers: query.Providers).ConfigureAwait(false);
                var list = items.Select(a => new MediaCardViewModel(a, serverUrl, artworkSize: 256)).ToList();
                return (list, items.Count);
            });

            if (!IsCurrentLoadVersion(version)) return;

            Artists.ReplaceAll(cards);
            CanLoadMore = count >= PageSize;
            IsEmpty = Artists.Count == 0;
            MarkLoaded();
        }
        catch (Exception ex)
        {
            if (IsCurrentLoadVersion(version))
            {
                ErrorMessage = $"Failed to load artists: {ex.Message}";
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
        var offset = Artists.Count;
        var query = CaptureQuerySnapshot();
        var serverUrl = Service.CurrentServerUrl;
        IsLoadingMore = true;
        try
        {
            var (cards, count) = await Task.Run(async () =>
            {
                var items = await Service.GetArtistsAsync(
                    limit: PageSize,
                    offset: offset,
                    favoriteOnly: query.FavoriteOnly,
                    order: query.OrderBy,
                    genreIds: query.GenreIds,
                    providers: query.Providers).ConfigureAwait(false);
                var list = items.Select(a => new MediaCardViewModel(a, serverUrl, artworkSize: 256)).ToList();
                return (list, items.Count);
            });

            if (!IsCurrentLoadVersion(version)) return;

            Artists.AddRange(cards);
            CanLoadMore = count >= PageSize;
        }
        catch (Exception ex)
        {
            if (IsCurrentLoadVersion(version))
            {
                ErrorMessage = $"Failed to load more artists: {ex.Message}";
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
    private void OpenArtist(MediaCardViewModel? card)
    {
        if (card?.Item is Artist artist)
        {
            Navigation.OpenArtist(artist);
        }
    }
}
