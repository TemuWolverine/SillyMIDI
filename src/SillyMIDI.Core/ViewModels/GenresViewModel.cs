using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class GenresViewModel : LibraryPageViewModelBase, IMediaCardHost
{
    ICommand IMediaCardHost.OpenCardCommand => OpenGenreCommand;

    public BulkObservableCollection<MediaCardViewModel> Genres { get; } = [];

    protected override MediaType FilterMediaType => MediaType.Genre;

    public GenresViewModel(IMusicAssistantService service, INavigationService nav)
        : base(service, nav, "Genres")
    {
    }

    protected override async Task LoadMoreCoreAsync()
    {
        if (IsLoading || IsLoadingMore || !CanLoadMore) return;
        var version = CurrentLoadVersion();
        var offset = Genres.Count;
        var query = CaptureQuerySnapshot();
        var serverUrl = Service.CurrentServerUrl;
        IsLoadingMore = true;
        try
        {
            var (cards, count) = await Task.Run(async () =>
            {
                var items = await Service.GetGenresPageAsync(
                    limit: PageSize,
                    offset: offset,
                    favoriteOnly: query.FavoriteOnly,
                    order: query.OrderBy,
                    providers: query.Providers).ConfigureAwait(false);
                var list = items.Select(g => new MediaCardViewModel(g, serverUrl, artworkSize: 256)).ToList();
                return (list, items.Count);
            });

            if (!IsCurrentLoadVersion(version)) return;

            Genres.AddRange(cards);
            CanLoadMore = count >= PageSize;
        }
        catch (Exception ex)
        {
            if (IsCurrentLoadVersion(version))
            {
                ErrorMessage = $"Failed to load more genres: {ex.Message}";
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
                var items = await Service.GetGenresPageAsync(
                    limit: PageSize,
                    offset: 0,
                    favoriteOnly: query.FavoriteOnly,
                    order: query.OrderBy,
                    providers: query.Providers).ConfigureAwait(false);
                var list = items.Select(g => new MediaCardViewModel(g, serverUrl, artworkSize: 256)).ToList();
                return (list, items.Count);
            });

            if (!IsCurrentLoadVersion(version)) return;

            Genres.ReplaceAll(cards);
            CanLoadMore = count >= PageSize;
            IsEmpty = Genres.Count == 0;
            MarkLoaded();
        }
        catch (Exception ex)
        {
            if (IsCurrentLoadVersion(version))
            {
                ErrorMessage = $"Failed to load genres: {ex.Message}";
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

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task OpenGenreAsync(MediaCardViewModel? card)
    {
        if (card?.Item is Genre genre)
        {
            await Navigation.PlayItemAsync(genre, PlayMode.Replace);
        }
    }
}
