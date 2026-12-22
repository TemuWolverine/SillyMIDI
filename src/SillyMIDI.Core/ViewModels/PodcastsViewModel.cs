using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class PodcastsViewModel : LibraryPageViewModelBase, IMediaCardHost
{
    ICommand IMediaCardHost.OpenCardCommand => OpenPodcastCommand;

    public BulkObservableCollection<MediaCardViewModel> Podcasts { get; } = [];

    protected override MediaType FilterMediaType => MediaType.Podcast;

    public PodcastsViewModel(IMusicAssistantService service, INavigationService nav)
        : base(service, nav, "Podcasts")
    {
    }

    protected override async Task LoadMoreCoreAsync()
    {
        if (IsLoading || IsLoadingMore || !CanLoadMore) return;
        var version = CurrentLoadVersion();
        var offset = Podcasts.Count;
        var query = CaptureQuerySnapshot();
        var serverUrl = Service.CurrentServerUrl;
        IsLoadingMore = true;
        try
        {
            var (cards, count) = await Task.Run(async () =>
            {
                var items = await Service.GetPodcastsAsync(
                    limit: PageSize,
                    offset: offset,
                    favoriteOnly: query.FavoriteOnly,
                    order: query.OrderBy,
                    genreIds: query.GenreIds,
                    providers: query.Providers).ConfigureAwait(false);
                var list = items.Select(p => new MediaCardViewModel(p, serverUrl, artworkSize: 256)).ToList();
                return (list, items.Count);
            });

            if (!IsCurrentLoadVersion(version)) return;

            Podcasts.AddRange(cards);
            CanLoadMore = count >= PageSize;
        }
        catch (Exception ex)
        {
            if (IsCurrentLoadVersion(version))
            {
                ErrorMessage = $"Failed to load more podcasts: {ex.Message}";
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
                var items = await Service.GetPodcastsAsync(
                    limit: PageSize,
                    offset: 0,
                    favoriteOnly: query.FavoriteOnly,
                    order: query.OrderBy,
                    genreIds: query.GenreIds,
                    providers: query.Providers).ConfigureAwait(false);
                var list = items.Select(p => new MediaCardViewModel(p, serverUrl, artworkSize: 256)).ToList();
                return (list, items.Count);
            });

            if (!IsCurrentLoadVersion(version)) return;

            Podcasts.ReplaceAll(cards);
            CanLoadMore = count >= PageSize;
            IsEmpty = Podcasts.Count == 0;
            MarkLoaded();
        }
        catch (Exception ex)
        {
            if (IsCurrentLoadVersion(version))
            {
                ErrorMessage = $"Failed to load podcasts: {ex.Message}";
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
    private async Task OpenPodcastAsync(MediaCardViewModel? card)
    {
        if (card?.Item is Podcast podcast)
        {
            await Navigation.PlayItemAsync(podcast, PlayMode.Replace);
        }
    }
}
