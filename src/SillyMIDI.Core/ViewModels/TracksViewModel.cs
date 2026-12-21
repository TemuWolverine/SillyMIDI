using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class TracksViewModel : LibraryPageViewModelBase
{
    public TracksViewModel(IMusicAssistantService service, INavigationService nav)
        : base(service, nav, "Tracks")
    {
    }

    public BulkObservableCollection<TrackRowViewModel> Tracks { get; } = [];
    public BulkObservableCollection<TrackRowViewModel> SelectedTracks { get; } = [];

    public bool HasSelectedTracks => SelectedTracks.Count > 0;
    public string SelectedTracksSummary => SelectedTracks.Count == 1 ? "1 track selected" : $"{SelectedTracks.Count} tracks selected";

    public void UpdateSelectedTracks(IEnumerable<TrackRowViewModel> selected)
    {
        SelectedTracks.ReplaceAll(selected.ToList());
        OnPropertyChanged(nameof(HasSelectedTracks));
        OnPropertyChanged(nameof(SelectedTracksSummary));
    }

    [RelayCommand]
    private void ClearSelection()
    {
        SelectedTracks.Clear();
        OnPropertyChanged(nameof(HasSelectedTracks));
        OnPropertyChanged(nameof(SelectedTracksSummary));
    }

    [RelayCommand]
    private async Task QueueSelectedNextAsync()
    {
        var items = SelectedTracks.ToList();
        for (var i = items.Count - 1; i >= 0; i--)
        {
            await Navigation.PlayItemAsync(items[i].Item, PlayMode.Next);
        }
        ClearSelection();
    }

    [RelayCommand]
    private async Task AddSelectedToQueueAsync()
    {
        var items = SelectedTracks.ToList();
        foreach (var row in items)
        {
            await Navigation.PlayItemAsync(row.Item, PlayMode.Add);
        }
        ClearSelection();
    }

    protected override MediaType FilterMediaType => MediaType.Track;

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

    protected override async Task LoadMoreCoreAsync()
    {
        if (IsLoading || IsLoadingMore || !CanLoadMore) return;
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

    [RelayCommand]
    private async Task PlayTrackAsync(TrackRowViewModel? row)
    {
        if (row is not null) await Navigation.PlayItemAsync(row.Item, PlayMode.Play);
    }

    [RelayCommand]
    private async Task QueueNextAsync(TrackRowViewModel? row)
    {
        if (row is not null) await Navigation.PlayItemAsync(row.Item, PlayMode.Next);
    }

    [RelayCommand]
    private async Task AddToQueueAsync(TrackRowViewModel? row)
    {
        if (row is not null) await Navigation.PlayItemAsync(row.Item, PlayMode.Add);
    }

    [RelayCommand]
    private async Task ToggleFavoriteAsync(TrackRowViewModel? row)
    {
        if (row is null) return;
        await Navigation.ToggleFavoriteAsync(row.Item);
        row.IsFavorite = row.Item.Favorite ?? false;
    }

    [RelayCommand]
    private void OpenTrackArtist(TrackRowViewModel? row)
    {
        if (row?.PrimaryArtist is { } artist && row.CanOpenArtist)
        {
            Navigation.OpenArtist(artist);
        }
    }

    [RelayCommand]
    private void OpenTrackAlbum(TrackRowViewModel? row)
    {
        if (row?.AlbumItem is { } album && row.CanOpenAlbum)
        {
            Navigation.OpenAlbum(album);
        }
    }
}
