using SillyMIDI.ViewModels;

namespace SillyMIDI.Services;

public interface ILibraryPageFactory
{
    HomeViewModel CreateHome();
    SearchViewModel CreateSearch();
    ArtistsViewModel CreateArtists();
    AlbumsViewModel CreateAlbums();
    TracksViewModel CreateTracks();
    PlaylistsViewModel CreatePlaylists();
}
