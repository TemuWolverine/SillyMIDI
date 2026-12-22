using System.Windows.Input;

namespace SillyMIDI.ViewModels;

public interface ITrackRowHost
{
    ICommand PlayTrackCommand { get; }
    ICommand AddToQueueCommand { get; }
    ICommand ToggleTrackFavoriteCommand { get; }
    ICommand OpenTrackArtistCommand { get; }
    ICommand OpenTrackAlbumCommand { get; }
}
