using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class PlaylistsViewModel : PageViewModelBase
{
    private const int PageSize = 50;
    private readonly IMusicAssistantService _service;
    private readonly LibraryNavigationCallbacks _nav;
    private bool _loaded;
    private int _loadVersion;

    public PlaylistsViewModel(IMusicAssistantService service, LibraryNavigationCallbacks nav)
    {
        _service = service;
        _nav = nav;
        Title = "Playlists";
    }

    public BulkObservableCollection<MediaCardViewModel> Playlists { get; } = [];

    [ObservableProperty]
    private bool _favoritesOnly;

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
        ErrorMessage = null;
        try
        {
            var favoritesOnly = FavoritesOnly;
            var serverUrl = _service.CurrentServerUrl;
            var cards = await Task.Run(async () =>
            {
                var items = await _service.GetPlaylistsAsync(limit: PageSize, offset: 0, favoriteOnly: favoritesOnly).ConfigureAwait(false);
                return items.Select(p => new MediaCardViewModel(p, serverUrl, artworkSize: 256)).ToList();
            });

            if (version != Volatile.Read(ref _loadVersion)) return;

            Playlists.ReplaceAll(cards);
            IsEmpty = Playlists.Count == 0;
            _loaded = true;
        }
        catch (Exception ex)
        {
            if (version == Volatile.Read(ref _loadVersion))
            {
                ErrorMessage = $"Failed to load playlists: {ex.Message}";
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
    private void OpenPlaylist(MediaCardViewModel? card)
    {
        if (card?.Item is Playlist playlist)
        {
            _nav.OpenPlaylist(playlist);
        }
    }
}
