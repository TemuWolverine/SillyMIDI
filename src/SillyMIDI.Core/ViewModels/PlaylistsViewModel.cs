using CommunityToolkit.Mvvm.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class PlaylistsViewModel : LibraryPageViewModelBase, IMediaCardHost
{
    ICommand IMediaCardHost.OpenCardCommand => OpenPlaylistCommand;
    public PlaylistsViewModel(IMusicAssistantService service, INavigationService nav)
        : base(service, nav, "Playlists")
    {
    }

    public BulkObservableCollection<MediaCardViewModel> Playlists { get; } = [];

    [ObservableProperty]
    public partial string NewPlaylistName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsCreatingPlaylist { get; set; }

    [RelayCommand]
    private async Task CreatePlaylistAsync()
    {
        var name = NewPlaylistName.Trim();
        if (string.IsNullOrEmpty(name) || IsCreatingPlaylist)
        {
            return;
        }

        IsCreatingPlaylist = true;
        ErrorMessage = null;
        try
        {
            var created = await Service.CreatePlaylistAsync(name);
            NewPlaylistName = string.Empty;
            await ReloadCommand.ExecuteAsync(null);
            if (created is not null)
            {
                Navigation.OpenPlaylist(created);
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to create playlist: {ex.Message}";
        }
        finally
        {
            IsCreatingPlaylist = false;
        }
    }

    protected override MediaType FilterMediaType => MediaType.Playlist;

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
                var items = await Service.GetPlaylistsAsync(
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

            Playlists.ReplaceAll(cards);
            CanLoadMore = count >= PageSize;
            IsEmpty = Playlists.Count == 0;
            MarkLoaded();
        }
        catch (Exception ex)
        {
            if (IsCurrentLoadVersion(version))
            {
                ErrorMessage = $"Failed to load playlists: {ex.Message}";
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
        var offset = Playlists.Count;
        var query = CaptureQuerySnapshot();
        var serverUrl = Service.CurrentServerUrl;
        IsLoadingMore = true;
        try
        {
            var (cards, count) = await Task.Run(async () =>
            {
                var items = await Service.GetPlaylistsAsync(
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

            Playlists.AddRange(cards);
            CanLoadMore = count >= PageSize;
        }
        catch (Exception ex)
        {
            if (IsCurrentLoadVersion(version))
            {
                ErrorMessage = $"Failed to load more playlists: {ex.Message}";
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
    private void OpenPlaylist(MediaCardViewModel? card)
    {
        if (card?.Item is Playlist playlist)
        {
            Navigation.OpenPlaylist(playlist);
        }
    }
}
