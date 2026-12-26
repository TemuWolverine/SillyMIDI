namespace SillyMIDI.ViewModels;

public sealed class PlayersPageViewModel : PageViewModelBase
{
    public PlayersPageViewModel(PlaybackBarViewModel playbackBar)
    {
        ArgumentNullException.ThrowIfNull(playbackBar);
        PlaybackBar = playbackBar;
        Title = "Players";
    }

    public PlaybackBarViewModel PlaybackBar { get; }
}
