using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Tests.Fakes;

internal sealed class FakeNavigationService : INavigationService
{
    private readonly Stack<PageViewModelBase> _backStack = new();

    public PageViewModelBase? CurrentPage { get; private set; }
    public bool CanGoBack => _backStack.Count > 0;

    public event Action? StateChanged;

    public void NavigateTo(PageViewModelBase page, bool initialize = true)
    {
        _backStack.Clear();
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

        CurrentPage = _backStack.Pop();
        StateChanged?.Invoke();
    }

    public void Clear()
    {
        _backStack.Clear();
        CurrentPage = null;
        StateChanged?.Invoke();
    }

    public void OpenArtist(Artist artist)
    {
    }

    public void OpenAlbum(Album album)
    {
    }

    public void OpenPlaylist(Playlist playlist)
    {
    }

    public Task PlayItemAsync(MediaItemBase item, PlayMode mode) => Task.CompletedTask;

    public Task ToggleFavoriteAsync(MediaItemBase item) => Task.CompletedTask;
}
