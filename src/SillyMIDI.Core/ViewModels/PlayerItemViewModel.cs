using CommunityToolkit.Mvvm.ComponentModel;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;

namespace SillyMIDI.ViewModels;

public sealed partial class PlayerItemViewModel : ObservableObject
{
    private bool _suppressVolumeEvent;

    public PlayerItemViewModel(Player player)
    {
        PlayerId = player.PlayerId ?? string.Empty;
        UpdateFrom(player);
    }

    public string PlayerId { get; }

    public event Action<PlayerItemViewModel, int>? VolumeChangedByUser;

    [ObservableProperty]
    public partial string DisplayName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StateText { get; set; } = "Idle";

    [ObservableProperty]
    public partial string SubtitleText { get; set; } = "Idle";

    [ObservableProperty]
    public partial bool IsAvailable { get; set; }

    [ObservableProperty]
    public partial bool IsPowered { get; set; }

    [ObservableProperty]
    public partial bool IsPlaying { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial double VolumeLevel { get; set; }

    [ObservableProperty]
    public partial bool IsMuted { get; set; }

    [ObservableProperty]
    public partial bool IsGroupPlayer { get; set; }

    [ObservableProperty]
    public partial bool IsInCurrentGroup { get; set; }

    [ObservableProperty]
    public partial bool IsCurrentGroupLeader { get; set; }

    [ObservableProperty]
    public partial bool ShowGroupCheckbox { get; set; }

    [ObservableProperty]
    public partial bool CanToggleGroupMembership { get; set; }

    [ObservableProperty]
    public partial bool ShowIndividualVolume { get; set; }

    [ObservableProperty]
    public partial string GroupCheckboxTooltip { get; set; } = string.Empty;

    public string VolumePercentText => $"{(int)Math.Round(VolumeLevel)}%";
    public string GroupCheckboxAutomationName => $"Include {DisplayName} in current group";
    public string VolumeSliderAutomationName => $"{DisplayName} volume";
    public string MuteButtonAutomationName => $"Mute {DisplayName}";

    public Player Model { get; private set; } = null!;

    partial void OnDisplayNameChanged(string value)
    {
        OnPropertyChanged(nameof(GroupCheckboxAutomationName));
        OnPropertyChanged(nameof(VolumeSliderAutomationName));
        OnPropertyChanged(nameof(MuteButtonAutomationName));
    }

    partial void OnVolumeLevelChanged(double value)
    {
        OnPropertyChanged(nameof(VolumePercentText));

        if (!_suppressVolumeEvent)
        {
            VolumeChangedByUser?.Invoke(this, (int)Math.Round(Math.Clamp(value, 0, 100)));
        }
    }

    public void UpdateFrom(Player player)
    {
        var isInitial = Model is null;
        var previousStateText = StateText;

        Model = player;
        DisplayName = !string.IsNullOrWhiteSpace(player.DisplayName)
            ? player.DisplayName
            : !string.IsNullOrWhiteSpace(player.Name) ? player.Name : PlayerId;
        IsAvailable = player.Available;
        IsPowered = player.Powered;
        IsPlaying = player.PlaybackState == PlaybackState.Playing;
        IsGroupPlayer = player.Type == PlayerType.Group;
        IsMuted = player.VolumeMuted ?? false;

        _suppressVolumeEvent = true;
        try
        {
            VolumeLevel = player.VolumeLevel ?? 0;
        }
        finally
        {
            _suppressVolumeEvent = false;
        }

        StateText = !player.Available
            ? "Offline"
            : player.PlaybackState switch
            {
                PlaybackState.Playing => "Playing",
                PlaybackState.Paused => "Paused",
                PlaybackState.Stopped => "Stopped",
                _ => player.Powered ? "Idle" : "Standby"
            };

        if (isInitial || !string.Equals(previousStateText, StateText, StringComparison.Ordinal))
        {
            SubtitleText = StateText;
        }
    }

    public void ApplyGroupContext(
        bool isInCurrentGroup,
        bool isCurrentGroupLeader,
        bool showGroupCheckbox,
        bool canToggleGroupMembership,
        string checkboxTooltip,
        string? otherGroupLeaderName,
        int memberCount)
    {
        IsInCurrentGroup = isInCurrentGroup;
        IsCurrentGroupLeader = isCurrentGroupLeader;
        ShowGroupCheckbox = showGroupCheckbox;
        CanToggleGroupMembership = canToggleGroupMembership;
        GroupCheckboxTooltip = checkboxTooltip;
        ShowIndividualVolume = isInCurrentGroup && !IsGroupPlayer;

        if (IsGroupPlayer)
        {
            var countLabel = memberCount == 1 ? "1 speaker" : $"{memberCount} speakers";
            SubtitleText = $"{countLabel} · {StateText}";
        }
        else if (isCurrentGroupLeader && memberCount > 1)
        {
            SubtitleText = $"Group leader · {StateText}";
        }
        else if (isInCurrentGroup && memberCount > 1)
        {
            SubtitleText = $"In this group · {StateText}";
        }
        else if (!string.IsNullOrWhiteSpace(otherGroupLeaderName))
        {
            SubtitleText = $"Grouped with {otherGroupLeaderName}";
        }
        else
        {
            SubtitleText = StateText;
        }
    }
}
