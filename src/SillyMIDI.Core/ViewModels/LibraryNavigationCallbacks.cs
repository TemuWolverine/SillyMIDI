using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;

namespace SillyMIDI.ViewModels;

public sealed class LibraryNavigationCallbacks
{
    public required Action<Artist> OpenArtist { get; init; }
    public required Action<Album> OpenAlbum { get; init; }
    public required Action<Playlist> OpenPlaylist { get; init; }
    public required Func<MediaItemBase, PlayMode, Task> PlayItem { get; init; }
    public required Func<MediaItemBase, Task> ToggleFavorite { get; init; }
}
