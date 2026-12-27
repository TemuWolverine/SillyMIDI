using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Services;

public sealed class DetailViewModelFactory : IDetailViewModelFactory
{
    private readonly IMusicAssistantService _service;

    public DetailViewModelFactory(IMusicAssistantService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        _service = service;
    }

    public ArtistDetailViewModel CreateArtistDetail(Artist artist, INavigationService navigation)
        => new(artist, _service, navigation);

    public AlbumDetailViewModel CreateAlbumDetail(Album album, INavigationService navigation)
        => new(album, _service, navigation);

    public PlaylistDetailViewModel CreatePlaylistDetail(Playlist playlist, INavigationService navigation)
        => new(playlist, _service, navigation);

    public GenreDetailViewModel CreateGenreDetail(Genre genre, INavigationService navigation)
        => new(genre, _service, navigation);

    public AudiobookDetailViewModel CreateAudiobookDetail(Audiobook audiobook, INavigationService navigation)
        => new(audiobook, _service, navigation);

    public PodcastDetailViewModel CreatePodcastDetail(Podcast podcast, INavigationService navigation)
        => new(podcast, _service, navigation);
}
