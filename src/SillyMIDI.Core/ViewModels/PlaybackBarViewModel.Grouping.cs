using Avalonia;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using SillyMIDI.Extensions;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class PlaybackBarViewModel
{
    private PlayerItemViewModel? ResolveActiveGroupLeader()
    {
        if (SelectedPlayer is null)
        {
            return null;
        }

        if (!string.IsNullOrEmpty(SelectedPlayer.Model.ActiveGroup) &&
            _playersById.TryGetValue(SelectedPlayer.Model.ActiveGroup, out var groupLeader))
        {
            return groupLeader;
        }

        if (!string.IsNullOrEmpty(SelectedPlayer.Model.SyncedTo) &&
            _playersById.TryGetValue(SelectedPlayer.Model.SyncedTo, out var syncLeader))
        {
            return syncLeader;
        }

        return SelectedPlayer;
    }

    private static bool HasGroupRelevantChange(Player previous, Player current) =>
        !string.Equals(previous.DisplayName, current.DisplayName, StringComparison.Ordinal) ||
        !string.Equals(previous.Name, current.Name, StringComparison.Ordinal) ||
        previous.Type != current.Type ||
        previous.Available != current.Available ||
        previous.Powered != current.Powered ||
        previous.PlaybackState != current.PlaybackState ||
        !string.Equals(previous.ActiveGroup, current.ActiveGroup, StringComparison.Ordinal) ||
        !string.Equals(previous.SyncedTo, current.SyncedTo, StringComparison.Ordinal) ||
        !previous.GroupMembers.ElementsEqual(current.GroupMembers, StringComparer.Ordinal) ||
        !previous.StaticGroupMembers.ElementsEqual(current.StaticGroupMembers, StringComparer.Ordinal) ||
        !previous.CanGroupWith.ElementsEqual(current.CanGroupWith, StringComparer.Ordinal) ||
        !previous.SupportedFeatures.ElementsEqual(current.SupportedFeatures);

    private Dictionary<string, HashSet<string>> BuildGroupMembersMap()
    {
        var map = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        HashSet<string> GetOrCreate(string leaderId)
        {
            if (!map.TryGetValue(leaderId, out var set))
            {
                set = new HashSet<string>(StringComparer.Ordinal);
                map[leaderId] = set;
            }

            return set;
        }

        foreach (var player in Players)
        {
            if (string.IsNullOrEmpty(player.PlayerId))
            {
                continue;
            }

            if (player.Model.GroupMembers is { Count: > 0 } members)
            {
                var set = GetOrCreate(player.PlayerId);
                foreach (var id in members)
                {
                    if (!string.IsNullOrEmpty(id))
                    {
                        set.Add(id);
                    }
                }
            }

            if (!player.IsGroupPlayer)
            {
                GetOrCreate(player.PlayerId).Add(player.PlayerId);
            }

            if (!string.IsNullOrEmpty(player.Model.SyncedTo))
            {
                GetOrCreate(player.Model.SyncedTo).Add(player.PlayerId);
            }

            if (!string.IsNullOrEmpty(player.Model.ActiveGroup))
            {
                GetOrCreate(player.Model.ActiveGroup).Add(player.PlayerId);
            }
        }

        return map;
    }

    private static bool CanPlayerGroupWithLeader(Player leader, Player candidate, bool alreadyInGroup)
    {
        if (candidate.Type == PlayerType.Group)
        {
            return false;
        }

        if (alreadyInGroup)
        {
            return true;
        }

        var candidateId = candidate.PlayerId ?? string.Empty;
        var leaderId = leader.PlayerId ?? string.Empty;

        if (leader.CanGroupWith is not null)
        {
            return leader.CanGroupWith.Contains(candidateId) ||
                   (!string.IsNullOrEmpty(candidate.Provider) && leader.CanGroupWith.Contains(candidate.Provider));
        }

        if (candidate.CanGroupWith is not null)
        {
            return candidate.CanGroupWith.Contains(leaderId) ||
                   (!string.IsNullOrEmpty(leader.Provider) && candidate.CanGroupWith.Contains(leader.Provider));
        }

        if (leader.SupportedFeatures is not null)
        {
            return leader.SupportedFeatures.Contains(PlayerFeature.SetMembers);
        }

        return true;
    }

    private void RefreshGroupStates()
    {
        var membersByLeader = BuildGroupMembersMap();
        var activeLeader = ResolveActiveGroupLeader();
        if (activeLeader is null)
        {
            IsGroupActive = false;
            ActiveGroupMemberCount = 0;

            foreach (var item in Players)
            {
                var count = item.IsGroupPlayer && membersByLeader.TryGetValue(item.PlayerId, out var groupSet)
                    ? groupSet.Count
                    : 0;
                item.ApplyGroupContext(
                    isInCurrentGroup: false,
                    isCurrentGroupLeader: false,
                    showGroupCheckbox: false,
                    canToggleGroupMembership: false,
                    checkboxTooltip: string.Empty,
                    otherGroupLeaderName: null,
                    memberCount: count);
            }
            return;
        }

        var activeMembers = membersByLeader.TryGetValue(activeLeader.PlayerId, out var activeSet)
            ? activeSet
            : [];
        var activeGroup = activeLeader.IsGroupPlayer || activeMembers.Count > 1;
        IsGroupActive = activeGroup;
        ActiveGroupMemberCount = activeMembers.Count;

        if (SelectedPlayer is not null)
        {
            SelectedPlayerLabel = activeLeader.IsGroupPlayer
                ? activeLeader.DisplayName
                : activeMembers.Count > 1
                    ? $"{activeLeader.DisplayName} +{activeMembers.Count - 1}"
                    : activeLeader.DisplayName;
        }

        foreach (var candidate in Players)
        {
            var isLeader = candidate.PlayerId == activeLeader.PlayerId;
            var isInCurrentGroup = !candidate.IsGroupPlayer && activeMembers.Contains(candidate.PlayerId);
            var showCheckbox = !candidate.IsGroupPlayer;

            string? otherLeaderName = null;
            if (!isInCurrentGroup && !candidate.IsGroupPlayer)
            {
                var otherLeaderId = candidate.Model.ActiveGroup ?? candidate.Model.SyncedTo;
                if (!string.IsNullOrEmpty(otherLeaderId) &&
                    otherLeaderId != activeLeader.PlayerId &&
                    _playersById.TryGetValue(otherLeaderId, out var otherLeader))
                {
                    otherLeaderName = otherLeader.DisplayName;
                }
            }

            bool canToggle;
            string tooltip;
            if (!showCheckbox)
            {
                canToggle = false;
                tooltip = string.Empty;
            }
            else if (isLeader && !activeLeader.IsGroupPlayer)
            {
                canToggle = false;
                tooltip = "Active group leader";
            }
            else if (activeLeader.Model.StaticGroupMembers?.Contains(candidate.PlayerId) == true)
            {
                canToggle = false;
                tooltip = "Static member of this group";
            }
            else if (!CanPlayerGroupWithLeader(activeLeader.Model, candidate.Model, isInCurrentGroup))
            {
                canToggle = false;
                tooltip = "Cannot be grouped with the active player";
            }
            else
            {
                canToggle = true;
                tooltip = isInCurrentGroup ? "Remove from current group" : "Add to current group";
            }

            var memberCount = candidate.IsGroupPlayer
                ? (membersByLeader.TryGetValue(candidate.PlayerId, out var candidateMembers) ? candidateMembers.Count : 0)
                : isLeader ? activeMembers.Count : isInCurrentGroup ? activeMembers.Count : 1;

            candidate.ApplyGroupContext(
                isInCurrentGroup: isInCurrentGroup,
                isCurrentGroupLeader: isLeader,
                showGroupCheckbox: showCheckbox,
                canToggleGroupMembership: canToggle,
                checkboxTooltip: tooltip,
                otherGroupLeaderName: otherLeaderName,
                memberCount: memberCount);
        }
    }

    private void SyncVolumeFromActiveLeader(Player? fallbackPlayer = null)
    {
        var leader = ResolveActiveGroupLeader()?.Model ?? fallbackPlayer;
        if (leader is null)
        {
            return;
        }

        if (IsGroupActive)
        {
            IsMuted = leader.GroupVolumeMuted ?? leader.VolumeMuted ?? false;
        }
        else
        {
            IsMuted = leader.VolumeMuted ?? false;
        }

        _suppressVolumeSend = true;
        try
        {
            VolumeLevel = IsGroupActive
                ? leader.GroupVolume ?? leader.VolumeLevel ?? 0
                : leader.VolumeLevel ?? 0;
        }
        finally
        {
            _suppressVolumeSend = false;
        }
    }
}
