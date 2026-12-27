using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Services;

public interface INavigationService
{
    PageViewModelBase? CurrentPage { get; }
    bool CanGoBack { get; }
    bool CanGoForward { get; }
    event Action? StateChanged;
    event Action<MediaItemBase>? FavoriteChanged;

    void NavigateTo(PageViewModelBase page, bool initialize = true);
    void Push(PageViewModelBase page, bool initialize = true);
    void GoBack();
    void GoForward();
    void Clear();

    void OpenArtist(Artist artist);
    void OpenAlbum(Album album);
    void OpenPlaylist(Playlist playlist);
    void OpenGenre(Genre genre);
    void OpenAudiobook(Audiobook audiobook) { }
    void OpenPodcast(Podcast podcast) { }
    Task PlayItemAsync(MediaItemBase item, PlayMode mode, bool radioMode = false);
    Task ShufflePlayItemAsync(MediaItemBase item);
    Task ToggleFavoriteAsync(MediaItemBase item);
}
