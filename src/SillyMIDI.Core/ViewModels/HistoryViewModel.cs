using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class HistoryViewModel : PageViewModelBase
{
    private readonly IMusicAssistantService _service;
    private readonly INavigationService _nav;

    public HistoryViewModel(IMusicAssistantService service, INavigationService nav)
    {
        _service = service;
        _nav = nav;
        Title = "Listening History";
    }

    public BulkObservableCollection<TrackRowViewModel> Tracks { get; } = [];

    public override async Task InitializeAsync()
    {
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task ReloadAsync()
    {
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var serverUrl = _service.CurrentServerUrl;
            var rows = await Task.Run(async () =>
            {
                var items = await _service.GetRecentlyPlayedAsync(limit: 100).ConfigureAwait(false);
                return items.Select((item, i) => new TrackRowViewModel(item, serverUrl, i + 1)).ToList();
            });

            Tracks.ReplaceAll(rows);
            IsEmpty = Tracks.Count == 0;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to load listening history: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task PlayTrackAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItemAsync(row.Item, PlayMode.Play);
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
        row.IsFavorite = row.Item.Favorite ?? false;
    }

    [RelayCommand]
    private void OpenTrackArtist(TrackRowViewModel? row)
    {
        if (row?.PrimaryArtist is { } artist && row.CanOpenArtist)
        {
            _nav.OpenArtist(artist);
        }
    }

    [RelayCommand]
    private void OpenTrackAlbum(TrackRowViewModel? row)
    {
        if (row?.AlbumItem is { } album && row.CanOpenAlbum)
        {
            _nav.OpenAlbum(album);
        }
    }
}
