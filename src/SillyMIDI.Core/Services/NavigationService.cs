using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Services;

public sealed class NavigationService : INavigationService
{
    private readonly IMusicAssistantService _service;
    private readonly PlaybackBarViewModel _playbackBar;
    private readonly IDetailViewModelFactory _detailFactory;
    private readonly Stack<PageViewModelBase> _backStack = new();

    public NavigationService(
        IMusicAssistantService service,
        PlaybackBarViewModel playbackBar,
        IDetailViewModelFactory detailFactory)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(playbackBar);
        ArgumentNullException.ThrowIfNull(detailFactory);
        _service = service;
        _playbackBar = playbackBar;
        _detailFactory = detailFactory;
    }

    public PageViewModelBase? CurrentPage { get; private set; }
    public bool CanGoBack => _backStack.Count > 0;

    public event Action? StateChanged;

    public void NavigateTo(PageViewModelBase page, bool initialize = true)
    {
        ArgumentNullException.ThrowIfNull(page);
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
        ArgumentNullException.ThrowIfNull(page);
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

    public void OpenArtist(Artist artist) => Push(_detailFactory.CreateArtistDetail(artist, this));

    public void OpenAlbum(Album album) => Push(_detailFactory.CreateAlbumDetail(album, this));

    public void OpenPlaylist(Playlist playlist) => Push(_detailFactory.CreatePlaylistDetail(playlist, this));

    public Task PlayItemAsync(MediaItemBase item, PlayMode mode) => _playbackBar.PlayItemAsync(item, mode);

    public async Task ToggleFavoriteAsync(MediaItemBase item)
    {
        try
        {
            await _service.ToggleFavoriteAsync(item);
        }
        catch (Exception ex)
        {
            _playbackBar.StatusError = ex.Message;
        }
    }
}
