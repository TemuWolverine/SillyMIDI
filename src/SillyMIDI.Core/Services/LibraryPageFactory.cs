using SillyMIDI.ViewModels;

namespace SillyMIDI.Services;

public sealed class LibraryPageFactory : ILibraryPageFactory
{
    private readonly Func<HomeViewModel> _homeFactory;
    private readonly Func<SearchViewModel> _searchFactory;
    private readonly Func<ArtistsViewModel> _artistsFactory;
    private readonly Func<AlbumsViewModel> _albumsFactory;
    private readonly Func<TracksViewModel> _tracksFactory;
    private readonly Func<PlaylistsViewModel> _playlistsFactory;

    public LibraryPageFactory(
        Func<HomeViewModel> homeFactory,
        Func<SearchViewModel> searchFactory,
        Func<ArtistsViewModel> artistsFactory,
        Func<AlbumsViewModel> albumsFactory,
        Func<TracksViewModel> tracksFactory,
        Func<PlaylistsViewModel> playlistsFactory)
    {
        _homeFactory = homeFactory;
        _searchFactory = searchFactory;
        _artistsFactory = artistsFactory;
        _albumsFactory = albumsFactory;
        _tracksFactory = tracksFactory;
        _playlistsFactory = playlistsFactory;
    }

    public HomeViewModel CreateHome() => _homeFactory();
    public SearchViewModel CreateSearch() => _searchFactory();
    public ArtistsViewModel CreateArtists() => _artistsFactory();
    public AlbumsViewModel CreateAlbums() => _albumsFactory();
    public TracksViewModel CreateTracks() => _tracksFactory();
    public PlaylistsViewModel CreatePlaylists() => _playlistsFactory();
}
