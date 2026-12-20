using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Services;

public interface INavigationService
{
    PageViewModelBase? CurrentPage { get; }
    bool CanGoBack { get; }
    event Action? StateChanged;

    void NavigateTo(PageViewModelBase page, bool initialize = true);
    void Push(PageViewModelBase page, bool initialize = true);
    void GoBack();
    void Clear();

    void OpenArtist(Artist artist);
    void OpenAlbum(Album album);
    void OpenPlaylist(Playlist playlist);
    Task PlayItemAsync(MediaItemBase item, PlayMode mode);
    Task ToggleFavoriteAsync(MediaItemBase item);
}
