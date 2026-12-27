using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Services;

public interface IDetailViewModelFactory
{
    ArtistDetailViewModel CreateArtistDetail(Artist artist, INavigationService navigation);
    AlbumDetailViewModel CreateAlbumDetail(Album album, INavigationService navigation);
    PlaylistDetailViewModel CreatePlaylistDetail(Playlist playlist, INavigationService navigation);
    GenreDetailViewModel CreateGenreDetail(Genre genre, INavigationService navigation);
    AudiobookDetailViewModel CreateAudiobookDetail(Audiobook audiobook, INavigationService navigation);
    PodcastDetailViewModel CreatePodcastDetail(Podcast podcast, INavigationService navigation);
}
