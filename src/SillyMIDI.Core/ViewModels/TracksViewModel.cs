using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class TracksViewModel : LibraryPageViewModelBase, ITrackRowHost
{
    ICommand ITrackRowHost.PlayTrackCommand => PlayTrackCommand;
    ICommand ITrackRowHost.AddToQueueCommand => AddToQueueCommand;
    ICommand ITrackRowHost.ToggleTrackFavoriteCommand => ToggleFavoriteCommand;
    ICommand ITrackRowHost.OpenTrackArtistCommand => OpenTrackArtistCommand;
    ICommand ITrackRowHost.OpenTrackAlbumCommand => OpenTrackAlbumCommand;

    [RelayCommand]
    private void OpenTrackArtist(TrackRowViewModel? row)
    {
        if (row is { CanOpenArtist: true, PrimaryArtist: { } artist }) Navigation.OpenArtist(artist);
    }

    [RelayCommand]
    private void OpenTrackAlbum(TrackRowViewModel? row)
    {
        if (row is { CanOpenAlbum: true, AlbumItem: { } album }) Navigation.OpenAlbum(album);
    }
    private readonly IReadOnlyList<TrackRowViewModel>? _scopedTracks;

    public TrackSelectionState Selection { get; }

    public override bool ShowFilters => _scopedTracks is null;

    public BulkObservableCollection<TrackRowViewModel> Tracks { get; } = [];

    protected override MediaType FilterMediaType => MediaType.Track;

    public TracksViewModel(IMusicAssistantService service, INavigationService nav)
                        : base(service, nav, "Tracks")
    {
        Selection = new TrackSelectionState(nav);
    }

    private TracksViewModel(
        Artist artist,
        IReadOnlyList<TrackRowViewModel> tracks,
        IMusicAssistantService service,
        INavigationService nav)
        : base(service, nav, $"{artist.Name} — Tracks")
    {
        _scopedTracks = tracks;
        Selection = new TrackSelectionState(nav);
    }

    public static TracksViewModel ForArtist(
        Artist artist,
        IReadOnlyList<TrackRowViewModel> tracks,
        IMusicAssistantService service,
        INavigationService nav)
        => new(artist, tracks, service, nav);

    private TracksViewModel(
        Genre genre,
        IReadOnlyList<TrackRowViewModel> tracks,
        IMusicAssistantService service,
        INavigationService nav)
        : base(service, nav, $"{genre.Name} — Tracks")
    {
        _scopedTracks = tracks;
        Selection = new TrackSelectionState(nav);
    }

    public static TracksViewModel ForGenre(
        Genre genre,
        IReadOnlyList<TrackRowViewModel> tracks,
        IMusicAssistantService service,
        INavigationService nav)
        => new(genre, tracks, service, nav);

    protected override async Task LoadMoreCoreAsync()
    {
        if (_scopedTracks is not null || IsLoading || IsLoadingMore || !CanLoadMore) return;
        var version = CurrentLoadVersion();
        var offset = Tracks.Count;
        var query = CaptureQuerySnapshot();
        var serverUrl = Service.CurrentServerUrl;
        IsLoadingMore = true;
        try
        {
            var (rows, count) = await Task.Run(async () =>
            {
                var items = await Service.GetTracksAsync(
                    limit: PageSize,
                    offset: offset,
                    favoriteOnly: query.FavoriteOnly,
                    order: query.OrderBy,
                    genreIds: query.GenreIds,
                    providers: query.Providers).ConfigureAwait(false);
                var list = items.Select((t, i) => new TrackRowViewModel(t, serverUrl, offset + i + 1)).ToList();
                return (list, items.Count);
            });

            if (!IsCurrentLoadVersion(version)) return;

            Tracks.AddRange(rows);
            CanLoadMore = count >= PageSize;
        }
        catch (Exception ex)
        {
            if (IsCurrentLoadVersion(version))
            {
                ErrorMessage = $"Failed to load more tracks: {ex.Message}";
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
        if (_scopedTracks is not null)
        {
            Tracks.ReplaceAll(_scopedTracks);
            TotalCount = _scopedTracks.Count;
            CanLoadMore = false;
            IsEmpty = Tracks.Count == 0;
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
            var (rows, count) = await Task.Run(async () =>
            {
                var items = await Service.GetTracksAsync(
                    limit: PageSize,
                    offset: 0,
                    favoriteOnly: query.FavoriteOnly,
                    order: query.OrderBy,
                    genreIds: query.GenreIds,
                    providers: query.Providers).ConfigureAwait(false);
                var list = items.Select((t, i) => new TrackRowViewModel(t, serverUrl, i + 1)).ToList();
                return (list, items.Count);
            });

            if (!IsCurrentLoadVersion(version)) return;

            Tracks.ReplaceAll(rows);
            CanLoadMore = count >= PageSize;
            IsEmpty = Tracks.Count == 0;
            MarkLoaded();
        }
        catch (Exception ex)
        {
            if (IsCurrentLoadVersion(version))
            {
                ErrorMessage = $"Failed to load tracks: {ex.Message}";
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
    private async Task AddToQueueAsync(TrackRowViewModel? row)
    {
        if (row is not null) await Navigation.PlayItemAsync(row.Item, PlayMode.Add);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task PlayTrackAsync(TrackRowViewModel? row)
    {
        if (row is not null) await Navigation.PlayItemAsync(row.Item, PlayMode.Play);
    }

    [RelayCommand]
    private async Task QueueNextAsync(TrackRowViewModel? row)
    {
        if (row is not null) await Navigation.PlayItemAsync(row.Item, PlayMode.Next);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ToggleFavoriteAsync(TrackRowViewModel? row)
    {
        if (row is null) return;
        await Navigation.ToggleFavoriteAsync(row.Item);
        row.IsFavorite = row.Item.Favorite ?? false;
    }
}