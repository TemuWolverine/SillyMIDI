using Avalonia;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SillyMIDI.Configuration;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;
using System.Collections.ObjectModel;

namespace SillyMIDI.ViewModels;

public sealed partial class PlaybackBarViewModel : ObservableObject, IDisposable
{
    public static readonly TimeSpan DefaultWaveformRetryDelay = TimeSpan.FromSeconds(15);

    private readonly IMusicAssistantService _service;
    private readonly ArtworkBytesService _artworkBytes;
    private readonly IArtworkColorService _artworkColors;
    private readonly IDynamicColorService _dynamicColor;
    private readonly IAppConfigService _configService;
    private readonly ILogger<PlaybackBarViewModel> _logger;
    private DispatcherTimer? _progressTimer;
    private bool _lastDynamicColorEnabled;

    private string? _lastArtworkUrl;
    private string? _lastWaveformTrackKey;
    private CancellationTokenSource? _waveformCts;
    private CancellationTokenSource? _artworkColorCts;
    private bool _suppressVolumeSend;
    private bool _suppressProgressSync;
    private bool _isUserSeeking;
    private double _elapsedAtLastSync;
    private DateTimeOffset _lastSyncUtc;

    public PlaybackBarViewModel(
        IMusicAssistantService service,
        ArtworkBytesService artworkBytes,
        IDynamicColorService dynamicColor,
        IAppConfigService configService,
        ILogger<PlaybackBarViewModel>? logger = null,
        IArtworkColorService? artworkColors = null)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(artworkBytes);
        ArgumentNullException.ThrowIfNull(dynamicColor);
        ArgumentNullException.ThrowIfNull(configService);

        _service = service;
        _artworkBytes = artworkBytes;
        _artworkColors = artworkColors ?? new ArtworkColorService();
        _dynamicColor = dynamicColor;
        _configService = configService;
        _logger = logger ?? NullLogger<PlaybackBarViewModel>.Instance;
        _lastDynamicColorEnabled = configService.Current.DynamicColorEnabled;

        _service.PlayerUpdated += OnPlayerUpdated;
        _service.PlayerRemoved += OnPlayerRemoved;
        _service.QueueUpdated += OnQueueUpdated;
        _service.QueueTimeUpdated += OnQueueTimeUpdated;
        _configService.ConfigChanged += OnConfigChanged;
    }

    public event Action? NowPlayingRequested;

    [RelayCommand]
    private void OpenNowPlaying() => NowPlayingRequested?.Invoke();

    public IArtworkColorService ArtworkColors => _artworkColors;

    public TimeSpan WaveformRetryDelay { get; set; } = DefaultWaveformRetryDelay;

    public BulkObservableCollection<PlayerItemViewModel> Players { get; } = [];

    [ObservableProperty]
    private PlayerItemViewModel? _selectedPlayer;

    [ObservableProperty]
    private PlayerQueue? _activeQueue;

    [ObservableProperty]
    private string _trackTitle = "Nothing playing";

    [ObservableProperty]
    private string _trackSubtitle = "Select a player to control playback";

    [ObservableProperty]
    private string? _artworkUrl;

    [ObservableProperty]
    private bool _isPlaying;

    [ObservableProperty]
    private bool _isMuted;

    [ObservableProperty]
    private bool _shuffleEnabled;

    [ObservableProperty]
    private RepeatMode _repeatMode = RepeatMode.Off;

    [ObservableProperty]
    private double _volumeLevel = 50;

    [ObservableProperty]
    private double _durationSeconds;

    [ObservableProperty]
    private double _elapsedSeconds;

    [ObservableProperty]
    private double _progressPercent;

    [ObservableProperty]
    private IReadOnlyList<double>? _waveformPeaks;

    [ObservableProperty]
    private string _elapsedText = "0:00";

    [ObservableProperty]
    private string _durationText = "0:00";

    [ObservableProperty]
    private string _selectedPlayerLabel = "No player";

    [ObservableProperty]
    private bool _hasSelectedPlayer;

    [ObservableProperty]
    private bool _isGroupActive;

    [ObservableProperty]
    private int _activeGroupMemberCount;

    [ObservableProperty]
    private string? _statusError;

    public string ActiveGroupMembersLabel => ActiveGroupMemberCount == 1 ? "1 speaker" : $"{ActiveGroupMemberCount} speakers";
    public string VolumePercentText => $"{(int)Math.Round(VolumeLevel)}%";
    public bool IsRepeatActive => RepeatMode is RepeatMode.One or RepeatMode.All;
    public bool IsRepeatOne => RepeatMode == RepeatMode.One;
    public string? ActiveQueueId => ActiveQueue?.QueueId ?? SelectedPlayer?.PlayerId;

    partial void OnActiveGroupMemberCountChanged(int value)
    {
        OnPropertyChanged(nameof(ActiveGroupMembersLabel));
    }

    partial void OnElapsedSecondsChanged(double value)
    {
        ElapsedText = TrackRowViewModel.FormatTime(value);
        if (!_isUserSeeking)
        {
            SyncProgressPercent();
        }
    }

    partial void OnDurationSecondsChanged(double value)
    {
        DurationText = TrackRowViewModel.FormatTime(value);
        if (!_isUserSeeking)
        {
            SyncProgressPercent();
        }
    }

    partial void OnProgressPercentChanged(double value)
    {
        if (_suppressProgressSync || !_isUserSeeking)
        {
            return;
        }

        var previewSeconds = (Math.Clamp(value, 0.0, 100.0) / 100.0) * Math.Max(0.0, DurationSeconds);
        ElapsedText = TrackRowViewModel.FormatTime(previewSeconds);
    }

    private void SyncProgressPercent()
    {
        var pct = DurationSeconds > 0
            ? Math.Clamp((ElapsedSeconds / DurationSeconds) * 100.0, 0.0, 100.0)
            : 0.0;

        _suppressProgressSync = true;
        try
        {
            ProgressPercent = pct;
        }
        finally
        {
            _suppressProgressSync = false;
        }
    }

    partial void OnRepeatModeChanged(RepeatMode value)
    {
        OnPropertyChanged(nameof(IsRepeatActive));
        OnPropertyChanged(nameof(IsRepeatOne));
    }

    partial void OnIsPlayingChanged(bool value)
    {
        if (value)
        {
            if (Application.Current is null)
            {
                return;
            }

            if (_progressTimer is null)
            {
                _progressTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromSeconds(1)
                };
                _progressTimer.Tick += OnProgressTick;
            }

            _progressTimer.Start();
        }
        else
        {
            _progressTimer?.Stop();
        }
    }

    partial void OnVolumeLevelChanged(double value)
    {
        OnPropertyChanged(nameof(VolumePercentText));

        if (_suppressVolumeSend || SelectedPlayer is null)
        {
            return;
        }

        var leader = ResolveActiveGroupLeader() ?? SelectedPlayer;
        var level = (int)Math.Round(Math.Clamp(value, 0, 100));
        if (IsGroupActive)
        {
            _ = SendGroupVolumeSafeAsync(leader.PlayerId, level);
        }
        else
        {
            _ = SendVolumeSafeAsync(SelectedPlayer.PlayerId, level);
        }
    }

    [RelayCommand]
    public void BeginSeek()
    {
        _isUserSeeking = true;
    }

    [RelayCommand]
    private Task CommitSeekPercentAsync(double progressPercent)
    {
        var positionSeconds = DurationSeconds > 0
            ? (Math.Clamp(progressPercent, 0.0, 100.0) / 100.0) * DurationSeconds
            : 0.0;

        return CommitSeekAsync(positionSeconds);
    }

    public async Task CommitSeekAsync(double positionSeconds)
    {
        _isUserSeeking = false;
        ElapsedSeconds = positionSeconds;
        _elapsedAtLastSync = positionSeconds;
        _lastSyncUtc = DateTimeOffset.UtcNow;

        var queueId = ActiveQueueId;
        if (string.IsNullOrEmpty(queueId))
        {
            return;
        }

        try
        {
            await _service.SeekAsync(queueId, (int)Math.Round(positionSeconds));
        }
        catch (Exception ex)
        {
            StatusError = ex.Message;
        }
    }

    private static bool IsOnlineAndAvailable(Player player)
        => player.Available && !player.HideInUi;

    public async Task LoadPlayersAsync(string? preferredPlayerId = null)
    {
        try
        {
            var playerVms = await Task.Run(async () =>
            {
                var players = await _service.GetPlayersAsync().ConfigureAwait(false);
                return players
                    .Where(IsOnlineAndAvailable)
                    .OrderBy(p => p.DisplayName ?? p.Name)
                    .Select(p => new PlayerItemViewModel(p))
                    .ToList();
            });

            DetachAllPlayerHandlers();
            foreach (var vm in playerVms)
            {
                vm.VolumeChangedByUser += OnMemberVolumeChangedByUser;
            }
            Players.ReplaceAll(playerVms);

            PlayerItemViewModel? pick = null;
            if (!string.IsNullOrEmpty(preferredPlayerId))
            {
                pick = Players.FirstOrDefault(p => p.PlayerId == preferredPlayerId);
            }

            pick ??= Players.FirstOrDefault(p => p.IsPlaying && p.IsAvailable)
                     ?? Players.FirstOrDefault(p => p.IsAvailable)
                     ?? Players.FirstOrDefault();

            if (pick is not null)
            {
                await SelectPlayerAsync(pick);
            }
            else
            {
                SelectedPlayer = null;
                HasSelectedPlayer = false;
                SelectedPlayerLabel = "No players found";
                RefreshGroupStates();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not load players from Music Assistant.");
            StatusError = $"Could not load players: {ex.Message}";
        }
    }

    public async Task RefreshDynamicColorAsync()
    {
        if (!_configService.Current.DynamicColorEnabled)
        {
            _dynamicColor.Clear();
            return;
        }

        if (_artworkColors.HasColors)
        {
            _dynamicColor.ApplyFromColorSet(_artworkColors.ActiveColorSet);
            return;
        }

        await ApplyArtworkDynamicColorAsync(ArtworkUrl);
    }

    private void OnConfigChanged(AppConfig config)
    {
        if (config.DynamicColorEnabled == _lastDynamicColorEnabled)
        {
            return;
        }

        _lastDynamicColorEnabled = config.DynamicColorEnabled;
        _ = RefreshDynamicColorAsync();
    }

    [RelayCommand]
    private async Task SelectPlayerAsync(PlayerItemViewModel? player)
    {
        if (player is null)
        {
            return;
        }

        foreach (var item in Players)
        {
            item.IsSelected = item.PlayerId == player.PlayerId;
        }

        SelectedPlayer = player;
        HasSelectedPlayer = true;
        if (_configService.Current.LastSelectedPlayerId != player.PlayerId)
        {
            var selectedId = player.PlayerId;
            _ = _configService.UpdateAsync(c => c.LastSelectedPlayerId = selectedId);
        }

        RefreshGroupStates();
        ApplyPlayerState(player.Model);

        try
        {
            var queue = await _service.GetActiveQueueAsync(player.PlayerId);
            ApplyQueueState(queue);
        }
        catch
        {
            // Keep player state even if queue query isn't active yet.
        }
    }

    [RelayCommand]
    private async Task RefreshPlayersAsync()
    {
        await LoadPlayersAsync(SelectedPlayer?.PlayerId);
    }

    [RelayCommand]
    private async Task TogglePlayerPowerAsync(PlayerItemViewModel? player)
    {
        if (player is null)
        {
            return;
        }

        try
        {
            await _service.SetPowerAsync(player.PlayerId, !player.IsPowered);
        }
        catch (Exception ex)
        {
            StatusError = ex.Message;
        }
    }

    [RelayCommand]
    private async Task TogglePlayerMuteAsync(PlayerItemViewModel? player)
    {
        if (player is null)
        {
            return;
        }

        try
        {
            await _service.SetMuteAsync(player.PlayerId, !player.IsMuted);
        }
        catch (Exception ex)
        {
            StatusError = ex.Message;
        }
    }

    [RelayCommand]
    private async Task TogglePlayerGroupMembershipAsync(PlayerItemViewModel? player)
    {
        var activeLeader = ResolveActiveGroupLeader();
        if (player is null || activeLeader is null || !player.CanToggleGroupMembership)
        {
            return;
        }

        try
        {
            if (player.IsInCurrentGroup)
            {
                await _service.RemovePlayerFromGroupAsync(activeLeader.PlayerId, player.PlayerId);
            }
            else
            {
                await _service.AddPlayerToGroupAsync(activeLeader.PlayerId, player.PlayerId);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not update group membership for player {PlayerId}.", player.PlayerId);
            StatusError = ex.Message;
            RefreshGroupStates();
        }
    }

    [RelayCommand]
    private async Task PlayPauseAsync()
    {
        if (SelectedPlayer is null)
        {
            return;
        }

        try
        {
            await _service.PlayPauseAsync(SelectedPlayer.PlayerId);
        }
        catch (Exception ex)
        {
            StatusError = ex.Message;
        }
    }

    [RelayCommand]
    private async Task NextAsync()
    {
        if (SelectedPlayer is null)
        {
            return;
        }

        try
        {
            await _service.NextAsync(SelectedPlayer.PlayerId);
        }
        catch (Exception ex)
        {
            StatusError = ex.Message;
        }
    }

    [RelayCommand]
    private async Task PreviousAsync()
    {
        if (SelectedPlayer is null)
        {
            return;
        }

        try
        {
            await _service.PreviousAsync(SelectedPlayer.PlayerId);
        }
        catch (Exception ex)
        {
            StatusError = ex.Message;
        }
    }

    [RelayCommand]
    private async Task ToggleMuteAsync()
    {
        if (SelectedPlayer is null)
        {
            return;
        }

        var leader = ResolveActiveGroupLeader() ?? SelectedPlayer;
        try
        {
            if (IsGroupActive)
            {
                await _service.SetGroupMuteAsync(leader.PlayerId, !IsMuted);
            }
            else
            {
                await _service.SetMuteAsync(SelectedPlayer.PlayerId, !IsMuted);
            }
        }
        catch (Exception ex)
        {
            StatusError = ex.Message;
        }
    }

    [RelayCommand]
    private async Task ToggleShuffleAsync()
    {
        var queueId = ActiveQueueId;
        if (string.IsNullOrEmpty(queueId))
        {
            return;
        }

        try
        {
            await _service.SetShuffleAsync(queueId, !ShuffleEnabled);
        }
        catch (Exception ex)
        {
            StatusError = ex.Message;
        }
    }

    [RelayCommand]
    private async Task CycleRepeatAsync()
    {
        var queueId = ActiveQueueId;
        if (string.IsNullOrEmpty(queueId))
        {
            return;
        }

        var next = RepeatMode switch
        {
            RepeatMode.Off => RepeatMode.All,
            RepeatMode.All => RepeatMode.One,
            _ => RepeatMode.Off
        };

        try
        {
            await _service.SetRepeatAsync(queueId, next);
        }
        catch (Exception ex)
        {
            StatusError = ex.Message;
        }
    }

    public async Task PlayItemAsync(MediaItemBase item, PlayMode mode = PlayMode.Play)
    {
        var queueId = ActiveQueueId;
        if (string.IsNullOrEmpty(queueId))
        {
            StatusError = "Select a player before starting playback.";
            return;
        }

        try
        {
            await _service.PlayMediaAsync(queueId, item, mode);
        }
        catch (Exception ex)
        {
            StatusError = ex.Message;
        }
    }

    private void OnPlayerUpdated(Player player)
    {
        if (string.IsNullOrEmpty(player.PlayerId))
        {
            return;
        }

        if (!IsOnlineAndAvailable(player))
        {
            OnPlayerRemoved(player.PlayerId);
            return;
        }

        var vm = Players.FirstOrDefault(p => p.PlayerId == player.PlayerId);
        if (vm is null)
        {
            vm = new PlayerItemViewModel(player);
            vm.VolumeChangedByUser += OnMemberVolumeChangedByUser;
            var insertIndex = 0;
            while (insertIndex < Players.Count &&
                   string.Compare(Players[insertIndex].DisplayName, vm.DisplayName, StringComparison.OrdinalIgnoreCase) <= 0)
            {
                insertIndex++;
            }
            Players.Insert(insertIndex, vm);
        }
        else
        {
            vm.UpdateFrom(player);
        }

        RefreshGroupStates();

        if (SelectedPlayer?.PlayerId == player.PlayerId)
        {
            ApplyPlayerState(player);
        }
        else if (ResolveActiveGroupLeader()?.PlayerId == player.PlayerId)
        {
            SyncVolumeFromActiveLeader();
        }
    }

    private void OnPlayerRemoved(string playerId)
    {
        var existing = Players.FirstOrDefault(p => p.PlayerId == playerId);
        if (existing is not null)
        {
            existing.VolumeChangedByUser -= OnMemberVolumeChangedByUser;
            Players.Remove(existing);
        }

        if (SelectedPlayer?.PlayerId == playerId)
        {
            SelectedPlayer = null;
            HasSelectedPlayer = false;
            SelectedPlayerLabel = "No player";
            ClearWaveform();
        }

        RefreshGroupStates();
    }

    private void OnQueueUpdated(PlayerQueue queue)
    {
        if (SelectedPlayer is null)
        {
            return;
        }

        if (queue.QueueId == ActiveQueue?.QueueId || queue.QueueId == SelectedPlayer.PlayerId)
        {
            ApplyQueueState(queue);
        }
    }

    private void OnQueueTimeUpdated(QueueTimeUpdatedEvent e)
    {
        if (_isUserSeeking || SelectedPlayer is null)
        {
            return;
        }

        if (e.QueueId == ActiveQueue?.QueueId || e.QueueId == SelectedPlayer.PlayerId)
        {
            _elapsedAtLastSync = e.ElapsedTime;
            _lastSyncUtc = DateTimeOffset.UtcNow;
            ElapsedSeconds = e.ElapsedTime;
        }
    }

    private void ApplyPlayerState(Player player)
    {
        IsPlaying = player.PlaybackState == PlaybackState.Playing;
        SyncVolumeFromActiveLeader(fallbackPlayer: player);

        if (player.CurrentMedia is { } media)
        {
            TrackTitle = string.IsNullOrWhiteSpace(media.Title) ? "Unknown track" : media.Title;
            var parts = new[] { media.Artist, media.Album }.Where(s => !string.IsNullOrWhiteSpace(s));
            TrackSubtitle = string.Join(" · ", parts);
            if (string.IsNullOrWhiteSpace(TrackSubtitle))
            {
                TrackSubtitle = player.DisplayName ?? player.Name ?? string.Empty;
            }

            if (media.Duration is > 0)
            {
                DurationSeconds = media.Duration.Value;
            }

            if (!_isUserSeeking && media.ElapsedTime is >= 0)
            {
                _elapsedAtLastSync = media.ElapsedTime.Value;
                _lastSyncUtc = DateTimeOffset.UtcNow;
                ElapsedSeconds = media.ElapsedTime.Value;
            }

            var resolvedArt = ImageUrlHelper.ResolveCurrentMediaImageUrl(media, _service.CurrentServerUrl, 256);
            UpdateArtworkUrl(resolvedArt);
        }
        else if (ActiveQueue?.CurrentItem is null)
        {
            TrackTitle = "Nothing playing";
            TrackSubtitle = player.DisplayName ?? player.Name ?? "Ready";
            DurationSeconds = 0;
            ElapsedSeconds = 0;
            UpdateArtworkUrl(null);
            ClearWaveform();
        }
    }

    private void ApplyQueueState(PlayerQueue? queue)
    {
        ActiveQueue = queue;
        if (queue is null)
        {
            return;
        }

        ShuffleEnabled = queue.ShuffleEnabled;
        RepeatMode = queue.RepeatMode ?? RepeatMode.Off;

        if (queue.CurrentItem is { } current)
        {
            if (current.MediaItem is { } mi)
            {
                TrackTitle = string.IsNullOrWhiteSpace(mi.Name) ? (current.Name ?? "Unknown track") : mi.Name;
                var artist = mi.Artists is { Count: > 0 } ? string.Join(", ", mi.Artists.Select(a => a.Name)) : null;
                var album = mi.Album?.Name;
                var parts = new[] { artist, album }.Where(s => !string.IsNullOrWhiteSpace(s));
                TrackSubtitle = string.Join(" · ", parts);
                var resolved = ImageUrlHelper.ResolveMediaImageUrl(mi, _service.CurrentServerUrl, 256)
                               ?? ImageUrlHelper.ResolveImage(current.Image, _service.CurrentServerUrl, 256);
                UpdateArtworkUrl(resolved);
            }
            else if (!string.IsNullOrWhiteSpace(current.Name))
            {
                TrackTitle = current.Name;
            }

            if (current.Duration is > 0)
            {
                DurationSeconds = current.Duration.Value;
            }
        }

        if (!_isUserSeeking && queue.ElapsedTime is >= 0)
        {
            _elapsedAtLastSync = queue.ElapsedTime.Value;
            _lastSyncUtc = DateTimeOffset.UtcNow;
            ElapsedSeconds = queue.ElapsedTime.Value;
        }

        _ = RequestWaveformForQueueItemAsync(queue.CurrentItem);
    }

    private static List<(string ItemId, string Provider)> BuildWaveformCandidates(QueuedItem? currentItem)
    {
        var candidates = new List<(string ItemId, string Provider)>();
        if (currentItem is null)
        {
            return candidates;
        }

        void AddCandidate(string? itemId, string? provider)
        {
            if (string.IsNullOrWhiteSpace(itemId) || string.IsNullOrWhiteSpace(provider))
            {
                return;
            }

            var pair = (itemId.Trim(), provider.Trim());
            if (!candidates.Contains(pair))
            {
                candidates.Add(pair);
            }
        }

        AddCandidate(currentItem.StreamDetails?.ItemId, currentItem.StreamDetails?.Provider);

        var firstMapping = currentItem.MediaItem?.ProviderMappings?.FirstOrDefault();
        if (firstMapping is not null)
        {
            AddCandidate(firstMapping.ItemId, firstMapping.ProviderInstance);
            AddCandidate(firstMapping.ItemId, firstMapping.ProviderDomain);
        }

        AddCandidate(currentItem.MediaItem?.ItemId, currentItem.MediaItem?.Provider);
        return candidates;
    }

    private void ClearWaveform()
    {
        _waveformCts?.Cancel();
        _waveformCts?.Dispose();
        _waveformCts = null;

        _artworkColorCts?.Cancel();
        _artworkColorCts?.Dispose();
        _artworkColorCts = null;
        _lastWaveformTrackKey = null;
        WaveformPeaks = null;
    }

    private async Task RequestWaveformForQueueItemAsync(QueuedItem? currentItem)
    {
        var candidates = BuildWaveformCandidates(currentItem);
        if (candidates.Count == 0)
        {
            ClearWaveform();
            return;
        }

        var key = $"{candidates[0].Provider}::{candidates[0].ItemId}";
        if (string.Equals(_lastWaveformTrackKey, key, StringComparison.Ordinal))
        {
            return;
        }

        _waveformCts?.Cancel();
        _waveformCts?.Dispose();
        var cts = new CancellationTokenSource();
        var token = cts.Token;
        _waveformCts = cts;
        _lastWaveformTrackKey = key;
        WaveformPeaks = null;

        IReadOnlyList<double>? peaks;
        try
        {
            peaks = await FetchWaveformCandidatesAsync(candidates, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (token.IsCancellationRequested || !string.Equals(_lastWaveformTrackKey, key, StringComparison.Ordinal))
        {
            return;
        }

        if (peaks is { Count: > 0 })
        {
            _logger.LogDebug("Loaded {PeakCount} waveform peaks for {TrackKey}.", peaks.Count, key);
            ApplyWaveformPeaks(peaks, key, token);
            return;
        }

        // Music Assistant only generates waveforms after a track starts playing for the first time.
        var retryDelay = WaveformRetryDelay;
        if (retryDelay <= TimeSpan.Zero)
        {
            return;
        }

        _logger.LogDebug("No waveform data yet for {TrackKey}; retrying in {DelaySeconds}s.", key, retryDelay.TotalSeconds);

        try
        {
            await Task.Delay(retryDelay, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (token.IsCancellationRequested || !string.Equals(_lastWaveformTrackKey, key, StringComparison.Ordinal))
        {
            return;
        }

        IReadOnlyList<double>? retryPeaks;
        try
        {
            retryPeaks = await FetchWaveformCandidatesAsync(candidates, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (retryPeaks is { Count: > 0 } && !token.IsCancellationRequested && string.Equals(_lastWaveformTrackKey, key, StringComparison.Ordinal))
        {
            _logger.LogDebug("Loaded {PeakCount} waveform peaks for {TrackKey} on retry.", retryPeaks.Count, key);
            ApplyWaveformPeaks(retryPeaks, key, token);
        }
        else if (!token.IsCancellationRequested)
        {
            _logger.LogDebug("No waveform data available for {TrackKey} after retry.", key);
        }
    }

    private async Task<IReadOnlyList<double>?> FetchWaveformCandidatesAsync(
        List<(string ItemId, string Provider)> candidates,
        CancellationToken cancellationToken)
    {
        try
        {
            foreach (var (itemId, provider) in candidates)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return null;
                }

                var result = await _service.GetWaveformAsync(itemId, provider, cancellationToken).ConfigureAwait(false);
                if (result is { Count: > 0 })
                {
                    return result;
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Waveform fetch failed for candidate track.");
            return null;
        }

        return null;
    }

    private void ApplyWaveformPeaks(IReadOnlyList<double>? peaks, string key, CancellationToken token)
    {
        if (Application.Current is null)
        {
            if (!token.IsCancellationRequested && string.Equals(_lastWaveformTrackKey, key, StringComparison.Ordinal))
            {
                WaveformPeaks = peaks;
            }
        }
        else
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (!token.IsCancellationRequested && string.Equals(_lastWaveformTrackKey, key, StringComparison.Ordinal))
                {
                    WaveformPeaks = peaks;
                }
            });
        }
    }

    private void UpdateArtworkUrl(string? url)
    {
        if (string.Equals(_lastArtworkUrl, url, StringComparison.Ordinal))
        {
            return;
        }

        _lastArtworkUrl = url;
        ArtworkUrl = url;
        _ = ApplyArtworkDynamicColorAsync(url);
    }

    private async Task ApplyArtworkDynamicColorAsync(string? url)
    {
        _artworkColorCts?.Cancel();
        _artworkColorCts?.Dispose();
        _artworkColorCts = null;

        if (string.IsNullOrWhiteSpace(url))
        {
            _artworkColors.Clear();
            _dynamicColor.Clear();
            return;
        }

        var cts = new CancellationTokenSource();
        var token = cts.Token;
        _artworkColorCts = cts;

        byte[]? imageBytes;
        try
        {
            imageBytes = await _artworkBytes.GetImageBytesAsync(url, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (imageBytes is null || token.IsCancellationRequested || !string.Equals(_lastArtworkUrl, url, StringComparison.Ordinal))
        {
            return;
        }

        var applyDynamicTheme = _configService.Current.DynamicColorEnabled;
        (ArtworkColorSet? colorSet, DynamicPalette? palette) extractedPair;
        try
        {
            extractedPair = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                var extracted = _artworkColors.ExtractColors(imageBytes);
                if (!applyDynamicTheme)
                {
                    return (extracted, (DynamicPalette?)null);
                }

                var seed = DynamicColorService.SelectVibrantSeed(extracted);
                return (extracted, seed is null ? null : DynamicColorService.GeneratePalette(seed.Value));
            }, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (token.IsCancellationRequested || !string.Equals(_lastArtworkUrl, url, StringComparison.Ordinal))
        {
            return;
        }

        var (colorSet, palette) = extractedPair;

        void ApplyOnUi()
        {
            if (token.IsCancellationRequested || !string.Equals(_lastArtworkUrl, url, StringComparison.Ordinal))
            {
                return;
            }

            if (colorSet is null || colorSet.IsEmpty)
            {
                _artworkColors.Clear();
            }
            else
            {
                _artworkColors.ApplyColorSet(colorSet);
            }

            if (!_configService.Current.DynamicColorEnabled || palette is null)
            {
                _dynamicColor.Clear();
            }
            else
            {
                _dynamicColor.ApplyPalette(palette);
            }
        }

        if (Application.Current is null)
        {
            ApplyOnUi();
        }
        else
        {
            Dispatcher.UIThread.Post(ApplyOnUi);
        }
    }

    private void OnProgressTick(object? sender, EventArgs e)
    {
        if (!IsPlaying || _isUserSeeking || DurationSeconds <= 0)
        {
            return;
        }

        var elapsed = _elapsedAtLastSync + (DateTimeOffset.UtcNow - _lastSyncUtc).TotalSeconds;
        ElapsedSeconds = Math.Clamp(elapsed, 0, DurationSeconds);
    }

    private PlayerItemViewModel? ResolveActiveGroupLeader()
    {
        if (SelectedPlayer is null)
        {
            return null;
        }

        if (!string.IsNullOrEmpty(SelectedPlayer.Model.ActiveGroup))
        {
            var groupLeader = Players.FirstOrDefault(p => p.PlayerId == SelectedPlayer.Model.ActiveGroup);
            if (groupLeader is not null)
            {
                return groupLeader;
            }
        }

        if (!string.IsNullOrEmpty(SelectedPlayer.Model.SyncedTo))
        {
            var syncLeader = Players.FirstOrDefault(p => p.PlayerId == SelectedPlayer.Model.SyncedTo);
            if (syncLeader is not null)
            {
                return syncLeader;
            }
        }

        return SelectedPlayer;
    }

    private HashSet<string> GetGroupMemberIds(PlayerItemViewModel leader)
    {
        var memberIds = new HashSet<string>(StringComparer.Ordinal);
        if (leader.Model.GroupMembers is { Count: > 0 } members)
        {
            foreach (var id in members)
            {
                if (!string.IsNullOrEmpty(id))
                {
                    memberIds.Add(id);
                }
            }
        }

        foreach (var candidate in Players)
        {
            if (candidate.Model.SyncedTo == leader.PlayerId ||
                candidate.Model.ActiveGroup == leader.PlayerId)
            {
                memberIds.Add(candidate.PlayerId);
            }
        }

        if (!leader.IsGroupPlayer && !string.IsNullOrEmpty(leader.PlayerId))
        {
            memberIds.Add(leader.PlayerId);
        }

        return memberIds;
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
        var activeLeader = ResolveActiveGroupLeader();
        if (activeLeader is null)
        {
            IsGroupActive = false;
            ActiveGroupMemberCount = 0;

            foreach (var item in Players)
            {
                var count = item.IsGroupPlayer ? GetGroupMemberIds(item).Count : 0;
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

        var activeMembers = GetGroupMemberIds(activeLeader);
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
                if (!string.IsNullOrEmpty(otherLeaderId) && otherLeaderId != activeLeader.PlayerId)
                {
                    otherLeaderName = Players.FirstOrDefault(p => p.PlayerId == otherLeaderId)?.DisplayName;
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
                ? GetGroupMemberIds(candidate).Count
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

    private void OnMemberVolumeChangedByUser(PlayerItemViewModel player, int volume)
    {
        _ = SendVolumeSafeAsync(player.PlayerId, volume);
    }

    private void DetachAllPlayerHandlers()
    {
        foreach (var player in Players)
        {
            player.VolumeChangedByUser -= OnMemberVolumeChangedByUser;
        }
    }

    private async Task SendVolumeSafeAsync(string playerId, int volume)
    {
        try
        {
            await _service.SetVolumeAsync(playerId, volume);
        }
        catch (Exception ex)
        {
            StatusError = ex.Message;
        }
    }

    private async Task SendGroupVolumeSafeAsync(string playerId, int volume)
    {
        try
        {
            await _service.SetGroupVolumeAsync(playerId, volume);
        }
        catch (Exception ex)
        {
            StatusError = ex.Message;
        }
    }

    public void Dispose()
    {
        _waveformCts?.Cancel();
        _waveformCts?.Dispose();
        _waveformCts = null;

        _artworkColorCts?.Cancel();
        _artworkColorCts?.Dispose();
        _artworkColorCts = null;

        if (_progressTimer is not null)
        {
            _progressTimer.Stop();
            _progressTimer.Tick -= OnProgressTick;
        }

        DetachAllPlayerHandlers();
        _service.PlayerUpdated -= OnPlayerUpdated;
        _service.PlayerRemoved -= OnPlayerRemoved;
        _service.QueueUpdated -= OnQueueUpdated;
        _service.QueueTimeUpdated -= OnQueueTimeUpdated;
        _configService.ConfigChanged -= OnConfigChanged;
    }
}
