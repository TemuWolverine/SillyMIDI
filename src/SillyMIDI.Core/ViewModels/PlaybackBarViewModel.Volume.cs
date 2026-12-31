namespace SillyMIDI.ViewModels;

public sealed partial class PlaybackBarViewModel
{
    private void OnMemberVolumeChangedByUser(PlayerItemViewModel player, int volume)
    {
        _volumeThrottle.Schedule(player.PlayerId, volume, isGroup: false);
    }

    private void ScheduleVolumeSend(string playerId, int level, bool isGroup)
    {
        _volumeThrottle.Schedule(playerId, level, isGroup);
    }

    private void CancelAllVolumeThrottles()
    {
        _volumeThrottle.CancelAll();
    }

    private void DetachAllPlayerHandlers()
    {
        foreach (var player in Players)
        {
            player.VolumeChangedByUser -= OnMemberVolumeChangedByUser;
        }
    }
}
