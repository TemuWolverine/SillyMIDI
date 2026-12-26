using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Tests.Fakes;

internal sealed class FakeNavigationService : INavigationService
{
    private readonly Stack<PageViewModelBase> _backStack = new();
    private readonly Stack<PageViewModelBase> _forwardStack = new();

    public PageViewModelBase? CurrentPage { get; private set; }
    public bool CanGoBack => _backStack.Count > 0;
    public bool CanGoForward => _forwardStack.Count > 0;

    public event Action? StateChanged;
    public event Action<MediaItemBase>? FavoriteChanged;

    public void NavigateTo(PageViewModelBase page, bool initialize = true)
    {
        _backStack.Clear();
        _forwardStack.Clear();
        CurrentPage = page;
        StateChanged?.Invoke();
        if (initialize)
        {
            _ = page.InitializeAsync();
        }
    }

    public void Push(PageViewModelBase page, bool initialize = true)
    {
        if (CurrentPage is not null)
        {
            _backStack.Push(CurrentPage);
        }

        _forwardStack.Clear();
        CurrentPage = page;
        StateChanged?.Invoke();
        if (initialize)
        {
            _ = page.InitializeAsync();
        }
    }

    public void GoBack()
    {
        if (_backStack.Count == 0)
        {
            return;
        }

        if (CurrentPage is not null)
        {
            _forwardStack.Push(CurrentPage);
        }

        CurrentPage = _backStack.Pop();
        StateChanged?.Invoke();
    }

    public void GoForward()
    {
        if (_forwardStack.Count == 0)
        {
            return;
        }

        if (CurrentPage is not null)
        {
            _backStack.Push(CurrentPage);
        }

        CurrentPage = _forwardStack.Pop();
        StateChanged?.Invoke();
    }

    public void Clear()
    {
        _backStack.Clear();
        _forwardStack.Clear();
        CurrentPage = null;
        StateChanged?.Invoke();
    }

    public List<Artist> OpenedArtists { get; } = [];
    public List<Album> OpenedAlbums { get; } = [];
    public List<Playlist> OpenedPlaylists { get; } = [];
    public List<Genre> OpenedGenres { get; } = [];
    public List<(MediaItemBase Item, PlayMode Mode)> PlayedItems { get; } = [];
    public List<(MediaItemBase Item, PlayMode Mode, bool RadioMode)> PlayedItemsWithRadio { get; } = [];

    public void OpenArtist(Artist artist) => OpenedArtists.Add(artist);

    public void OpenAlbum(Album album) => OpenedAlbums.Add(album);

    public void OpenPlaylist(Playlist playlist) => OpenedPlaylists.Add(playlist);

    public void OpenGenre(Genre genre) => OpenedGenres.Add(genre);

    public Task PlayItemAsync(MediaItemBase item, PlayMode mode, bool radioMode = false)
    {
        PlayedItems.Add((item, mode));
        PlayedItemsWithRadio.Add((item, mode, radioMode));
        return Task.CompletedTask;
    }

    public Task ShufflePlayItemAsync(MediaItemBase item)
    {
        PlayedItems.Add((item, PlayMode.Replace));
        return Task.CompletedTask;
    }

    public Task ToggleFavoriteAsync(MediaItemBase item)
    {
        item.Favorite = !(item.Favorite ?? false);
        FavoriteChanged?.Invoke(item);
        return Task.CompletedTask;
    }
}
