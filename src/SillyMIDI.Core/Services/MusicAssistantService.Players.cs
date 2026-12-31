using System.Text.Json;
using Microsoft.Extensions.Logging;
using SillyMIDI.MusicAssistant;
using SillyMIDI.MusicAssistant.Helpers;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.MusicAssistant.WsExtensions;

namespace SillyMIDI.Services;

public sealed partial class MusicAssistantService
{
    public async Task<IReadOnlyList<Player>> GetPlayersAsync()
    {
        var response = await RequireWs().PlayersAllAsync(returnUnavailable: false, returnDisabled: false).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<PlayerQueue?> GetActiveQueueAsync(string playerId)
    {
        var response = await RequireWs().PlayerQueuesGetActiveQueueAsync(playerId).ConfigureAwait(false);
        return response.Result;
    }

    public async Task<IReadOnlyList<QueuedItem>> GetQueueItemsAsync(string queueId, int limit = 200, int offset = 0)
    {
        var response = await RequireWs().PlayerQueuesItemsAsync(queueId, limit: limit, offset: offset).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task PlayQueueItemAsync(string queueId, string indexOrItemId)
    {
        await RequireWs().PlayerQueuesPlayIndexAsync(queueId, indexOrItemId).ConfigureAwait(false);
    }

    public async Task RemoveQueueItemAsync(string queueId, string itemIdOrIndex)
    {
        await RequireWs().PlayerQueuesDeleteItemAsync(queueId, itemIdOrIndex).ConfigureAwait(false);
    }

    public async Task ClearQueueAsync(string queueId)
    {
        await RequireWs().PlayerQueuesClearAsync(queueId).ConfigureAwait(false);
    }

    public async Task MoveQueueItemAsync(string queueId, string queueItemId, int posShift)
    {
        await RequireWs().PlayerQueuesMoveItemAsync(queueId, queueItemId, posShift).ConfigureAwait(false);
    }

    public async Task PlayMediaAsync(string queueId, MediaItemBase item, PlayMode mode = PlayMode.Play, bool radioMode = false)
    {
        await RequireWs().PlayAsync(queueId, item, mode, radioMode).ConfigureAwait(false);
    }

    public async Task PlayPauseAsync(string playerId)
    {
        await RequireWs().PlayersCmdPlayPauseAsync(playerId).ConfigureAwait(false);
    }

    public async Task StopAsync(string playerId)
    {
        await RequireWs().PlayersCmdStopAsync(playerId).ConfigureAwait(false);
    }

    public async Task NextAsync(string playerId)
    {
        await RequireWs().PlayersCmdNextAsync(playerId).ConfigureAwait(false);
    }

    public async Task PreviousAsync(string playerId)
    {
        await RequireWs().PlayersCmdPreviousAsync(playerId).ConfigureAwait(false);
    }

    public async Task SeekAsync(string queueId, int positionSeconds)
    {
        await RequireWs().PlayerQueuesSeekAsync(queueId, Math.Max(0, positionSeconds)).ConfigureAwait(false);
    }

    public async Task SetVolumeAsync(string playerId, int volumeLevel)
    {
        await RequireWs().PlayersCmdVolumeSetAsync(playerId, Math.Clamp(volumeLevel, 0, 100)).ConfigureAwait(false);
    }

    public async Task SetMuteAsync(string playerId, bool muted)
    {
        await RequireWs().PlayersCmdVolumeMuteAsync(playerId, muted).ConfigureAwait(false);
    }

    public async Task SetGroupVolumeAsync(string playerId, int volumeLevel)
    {
        await RequireWs().PlayersCmdGroupVolumeAsync(playerId, Math.Clamp(volumeLevel, 0, 100)).ConfigureAwait(false);
    }

    public async Task SetGroupMuteAsync(string playerId, bool muted)
    {
        await RequireWs().PlayersCmdGroupVolumeMuteAsync(playerId, muted).ConfigureAwait(false);
    }

    public async Task AddPlayerToGroupAsync(string targetPlayerId, string memberPlayerId)
    {
        // PlayersCmdGroupAsync takes (playerId: joining member, targetPlayer: leader/group).
        await RequireWs().PlayersCmdGroupAsync(memberPlayerId, targetPlayerId).ConfigureAwait(false);
        _logger.LogInformation("Added player {MemberPlayerId} to group {TargetPlayerId}.", memberPlayerId, targetPlayerId);
    }

    public async Task RemovePlayerFromGroupAsync(string targetPlayerId, string memberPlayerId)
    {
        await RequireWs().PlayersCmdSetMembersAsync(targetPlayerId, playerIdsToRemove: [memberPlayerId]).ConfigureAwait(false);
        _logger.LogInformation("Removed player {MemberPlayerId} from group {TargetPlayerId}.", memberPlayerId, targetPlayerId);
    }

    public async Task TransferQueueAsync(string sourceQueueId, string targetQueueId, bool? autoPlay = null, CancellationToken cancellationToken = default)
    {
        await RequireWs().PlayerQueuesTransferAsync(sourceQueueId, targetQueueId, autoPlay: autoPlay, cancellationToken: cancellationToken).ConfigureAwait(false);
        _logger.LogInformation("Transferred queue from {SourceQueueId} to {TargetQueueId} (autoPlay={AutoPlay}).", sourceQueueId, targetQueueId, autoPlay);
    }

    public async Task SetShuffleAsync(string queueId, bool shuffleEnabled)
    {
        await RequireWs().PlayerQueuesShuffleAsync(queueId, shuffleEnabled).ConfigureAwait(false);
    }

    public async Task SetRepeatAsync(string queueId, RepeatMode repeatMode)
    {
        await RequireWs().PlayerQueuesRepeatAsync(queueId, repeatMode).ConfigureAwait(false);
    }

    public async Task SetCrossfadeAsync(string queueId, bool enabled)
    {
        await RequireWs().PlayerQueuesCrossfadeAsync(queueId, enabled).ConfigureAwait(false);
    }

    public async Task SetAutoplayAsync(string queueId, bool enabled)
    {
        await RequireWs().PlayerQueuesAutoplayAsync(queueId, enabled).ConfigureAwait(false);
    }

    public async Task SetPlaybackSpeedAsync(string queueId, double speed)
    {
        await RequireWs().PlayerQueuesSetPlaybackSpeedAsync(queueId, Math.Clamp(speed, 0.5, 2.0)).ConfigureAwait(false);
    }

    public async Task SetPowerAsync(string playerId, bool powered)
    {
        await RequireWs().PlayersCmdPowerAsync(playerId, powered).ConfigureAwait(false);
    }

    public async Task<double?> SetSleepTimerAsync(string playerId, int? seconds = null, SleepTimerMode? mode = null, CancellationToken cancellationToken = default)
    {
        var response = await RequireWs().PlayersSleepTimerSetAsync(playerId, seconds: seconds, mode: mode, cancellationToken: cancellationToken).ConfigureAwait(false);
        return response?.Result;
    }

    public async Task<double?> GetSleepTimerAsync(string playerId, CancellationToken cancellationToken = default)
    {
        var response = await RequireWs().PlayersSleepTimerGetAsync(playerId, cancellationToken: cancellationToken).ConfigureAwait(false);
        return response?.Result;
    }

    public async Task ClearSleepTimerAsync(string playerId, CancellationToken cancellationToken = default)
    {
        await RequireWs().PlayersSleepTimerClearAsync(playerId, cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}
