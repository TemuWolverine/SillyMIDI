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
    private readonly Stack<PageViewModelBase> _forwardStack = new();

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
    public bool CanGoForward => _forwardStack.Count > 0;

    public event Action? StateChanged;
    public event Action<MediaItemBase>? FavoriteChanged;

    public void NavigateTo(PageViewModelBase page, bool initialize = true)
    {
        ArgumentNullException.ThrowIfNull(page);
        _backStack.Clear();
        _forwardStack.Clear();
        CurrentPage = page;
        StateChanged?.Invoke();
        if (initialize)
        {
            _ = RunInitializeAsync(page);
        }
    }

    public void Push(PageViewModelBase page, bool initialize = true)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (CurrentPage is not null)
        {
            _backStack.Push(CurrentPage);
        }

        _forwardStack.Clear();
        CurrentPage = page;
        StateChanged?.Invoke();
        if (initialize)
        {
            _ = RunInitializeAsync(page);
        }
    }

    private async Task RunInitializeAsync(PageViewModelBase page)
    {
        try
        {
            await page.InitializeAsync();
        }
        catch (OperationCanceledException)
        {
            // Navigation was cancelled; ignore.
        }
        catch (Exception ex)
        {
            if (string.IsNullOrWhiteSpace(page.ErrorMessage))
            {
                page.ErrorMessage = $"Failed to load page: {ex.Message}";
            }
            if (ReferenceEquals(CurrentPage, page))
            {
                _playbackBar.StatusError = ex.Message;
            }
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

    public void OpenArtist(Artist artist) => Push(_detailFactory.CreateArtistDetail(artist, this));

    public void OpenAlbum(Album album) => Push(_detailFactory.CreateAlbumDetail(album, this));

    public void OpenPlaylist(Playlist playlist) => Push(_detailFactory.CreatePlaylistDetail(playlist, this));

    public void OpenGenre(Genre genre) => Push(_detailFactory.CreateGenreDetail(genre, this));

    public void OpenAudiobook(Audiobook audiobook) => Push(_detailFactory.CreateAudiobookDetail(audiobook, this));

    public void OpenPodcast(Podcast podcast) => Push(_detailFactory.CreatePodcastDetail(podcast, this));

    public Task PlayItemAsync(MediaItemBase item, PlayMode mode, bool radioMode = false)
        => _playbackBar.PlayItemAsync(item, mode, radioMode);

    public Task ShufflePlayItemAsync(MediaItemBase item)
        => _playbackBar.ShufflePlayItemAsync(item);

    public async Task ToggleFavoriteAsync(MediaItemBase item)
    {
        try
        {
            await _service.ToggleFavoriteAsync(item);
            FavoriteChanged?.Invoke(item);
        }
        catch (Exception ex)
        {
            _playbackBar.StatusError = ex.Message;
        }
    }
}
