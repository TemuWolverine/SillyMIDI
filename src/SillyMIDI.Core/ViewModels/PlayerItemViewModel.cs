using CommunityToolkit.Mvvm.ComponentModel;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;

namespace SillyMIDI.ViewModels;

public sealed partial class PlayerItemViewModel : ObservableObject
{
    public PlayerItemViewModel(Player player)
    {
        PlayerId = player.PlayerId ?? string.Empty;
        UpdateFrom(player);
    }

    public string PlayerId { get; }

    [ObservableProperty]
    private string _displayName = string.Empty;

    [ObservableProperty]
    private string _stateText = "Idle";

    [ObservableProperty]
    private bool _isAvailable;

    [ObservableProperty]
    private bool _isPowered;

    [ObservableProperty]
    private bool _isPlaying;

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private int _volumeLevel;

    [ObservableProperty]
    private bool _isMuted;

    public Player Model { get; private set; } = null!;

    public void UpdateFrom(Player player)
    {
        Model = player;
        DisplayName = !string.IsNullOrWhiteSpace(player.DisplayName)
            ? player.DisplayName
            : !string.IsNullOrWhiteSpace(player.Name) ? player.Name : PlayerId;
        IsAvailable = player.Available;
        IsPowered = player.Powered;
        IsPlaying = player.PlaybackState == PlaybackState.Playing;
        VolumeLevel = player.VolumeLevel ?? 0;
        IsMuted = player.VolumeMuted ?? false;
        StateText = !player.Available
            ? "Offline"
            : player.PlaybackState switch
            {
                PlaybackState.Playing => "Playing",
                PlaybackState.Paused => "Paused",
                PlaybackState.Stopped => "Stopped",
                _ => player.Powered ? "Idle" : "Standby"
            };
    }
}
