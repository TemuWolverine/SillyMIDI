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
    public static readonly TimeSpan DefaultVolumeThrottleInterval = TimeSpan.FromMilliseconds(75);

    private sealed class VolumeThrottleSlot
    {
        public int LastSentVolume = -1;
        public DateTimeOffset LastSentUtc = DateTimeOffset.MinValue;
        public int? PendingVolume;
        public CancellationTokenSource? PendingCts;
    }

    private readonly IMusicAssistantService _service;
    private readonly ArtworkBytesService _artworkBytes;
    private readonly IArtworkColorService _artworkColors;
    private readonly IDynamicColorService _dynamicColor;
    private readonly IAppConfigService _configService;
    private readonly ILogger<PlaybackBarViewModel> _logger;
    private readonly Dictionary<string, PlayerItemViewModel> _playersById = new(StringComparer.Ordinal);
    private readonly Lock _volumeThrottleLock = new();
    private readonly Dictionary<string, VolumeThrottleSlot> _volumeSlots = new(StringComparer.Ordinal);
    private DispatcherTimer? _progressTimer;
    private DispatcherTimer? _sleepTimer;
    private DateTimeOffset? _sleepDeadlineUtc;
    private bool _sleepAtEndOfTrack;
    private string? _sleepEndTrackKey;
    private bool _lastDynamicColorEnabled;
    private bool _isDisposed;

    private string? _lastArtworkUrl;
    private string? _lastWaveformTrackKey;
    private string? _preferredPlayerId;
    private CancellationTokenSource? _waveformCts;
    private CancellationTokenSource? _artworkColorCts;
    private bool _suppressVolumeSend;
    private bool _suppressProgressSync;
    private bool _isUserSeeking;
    private int _playerSelectionVersion;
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
        ShowRemainingTime = configService.Current.ShowRemainingTime;

        _service.PlayerUpdated += OnPlayerUpdated;
        _service.PlayerRemoved += OnPlayerRemoved;
        _service.QueueUpdated += OnQueueUpdated;
        _service.QueueTimeUpdated += OnQueueTimeUpdated;
        _configService.ConfigChanged += OnConfigChanged;
    }

    public event Action? NowPlayingRequested;
    public event Action? QueueDrawerToggleRequested;
    public event Action? MiniPlayerRequested;

    [RelayCommand]
    private void OpenNowPlaying() => NowPlayingRequested?.Invoke();

    [RelayCommand]
    private void ToggleQueueDrawer() => QueueDrawerToggleRequested?.Invoke();

    [RelayCommand]
    private void OpenMiniPlayer() => MiniPlayerRequested?.Invoke();

    public IArtworkColorService ArtworkColors => _artworkColors;

    public TimeSpan WaveformRetryDelay { get; set; } = DefaultWaveformRetryDelay;
    public TimeSpan VolumeThrottleInterval { get; set; } = DefaultVolumeThrottleInterval;

    public BulkObservableCollection<PlayerItemViewModel> Players { get; } = [];

    [ObservableProperty]
    public partial PlayerItemViewModel? SelectedPlayer { get; set; }

    [ObservableProperty]
    public partial PlayerQueue? ActiveQueue { get; set; }

    [ObservableProperty]
    public partial string TrackTitle { get; set; } = "Nothing playing";

    [ObservableProperty]
    public partial string TrackSubtitle { get; set; } = "Select a player to control playback";

    [ObservableProperty]
    public partial string? CurrentTrackName { get; set; }

    [ObservableProperty]
    public partial string? CurrentArtistName { get; set; }

    [ObservableProperty]
    public partial string? ArtworkUrl { get; set; }

    [ObservableProperty]
    public partial bool IsPlaying { get; set; }

    [ObservableProperty]
    public partial bool IsMuted { get; set; }

    [ObservableProperty]
    public partial bool ShuffleEnabled { get; set; }

    [ObservableProperty]
    public partial RepeatMode RepeatMode { get; set; } = RepeatMode.Off;

    [ObservableProperty]
    public partial bool CrossfadeEnabled { get; set; }

    [ObservableProperty]
    public partial bool CrossfadeAvailable { get; set; }

    [ObservableProperty]
    public partial bool AutoplayEnabled { get; set; }

    [ObservableProperty]
    public partial double PlaybackSpeed { get; set; } = 1.0;

    [ObservableProperty]
    public partial bool IsSleepTimerActive { get; set; }

    [ObservableProperty]
    public partial string SleepTimerText { get; set; } = string.Empty;

    public string PlaybackSpeedText => $"{PlaybackSpeed:0.##}×";

    partial void OnPlaybackSpeedChanged(double value) => OnPropertyChanged(nameof(PlaybackSpeedText));

    [ObservableProperty]
    public partial double VolumeLevel { get; set; } = 50;

    [ObservableProperty]
    public partial double DurationSeconds { get; set; }

    [ObservableProperty]
    public partial double ElapsedSeconds { get; set; }

    [ObservableProperty]
    public partial double ProgressPercent { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<double>? WaveformPeaks { get; set; }

    [ObservableProperty]
    public partial string ElapsedText { get; set; } = "0:00";

    [ObservableProperty]
    public partial string DurationText { get; set; } = "0:00";

    [ObservableProperty]
    public partial bool ShowRemainingTime { get; set; }

    [ObservableProperty]
    public partial string DurationDisplayText { get; set; } = "0:00";

    [ObservableProperty]
    public partial bool IsCurrentTrackFavorite { get; set; }

    [ObservableProperty]
    public partial bool CanToggleCurrentFavorite { get; set; }

    [ObservableProperty]
    public partial string SelectedPlayerLabel { get; set; } = "No player";

    [ObservableProperty]
    public partial bool HasSelectedPlayer { get; set; }

    [ObservableProperty]
    public partial bool IsGroupActive { get; set; }

    [ObservableProperty]
    public partial int ActiveGroupMemberCount { get; set; }

    [ObservableProperty]
    public partial string? StatusError { get; set; }

    public bool HasStatusError => !string.IsNullOrWhiteSpace(StatusError);

    partial void OnStatusErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasStatusError));
    }

    [RelayCommand]
    private void DismissStatusError() => StatusError = null;

    public string ActiveGroupMembersLabel => ActiveGroupMemberCount == 1 ? "1 speaker" : $"{ActiveGroupMemberCount} speakers";
    public string VolumePercentText => $"{(int)Math.Round(VolumeLevel)}%";
    public bool IsRepeatActive => RepeatMode is RepeatMode.One or RepeatMode.All;
    public bool IsRepeatOne => RepeatMode == RepeatMode.One;
    public string? ActiveQueueId => ActiveQueue?.QueueId ?? SelectedPlayer?.PlayerId;
    public bool CanControlPlayback =>
        HasSelectedPlayer &&
        (ActiveQueue is { Items: > 0 } ||
         ActiveQueue?.CurrentItem is not null ||
         SelectedPlayer?.Model.CurrentMedia is not null);
    public bool CanAdjustPlaybackSpeed =>
        ActiveQueue?.CurrentItem?.MediaItem?.MediaType is MediaType.Podcast or MediaType.PodcastEpisode or MediaType.Audiobook;

    partial void OnHasSelectedPlayerChanged(bool value) => OnPropertyChanged(nameof(CanControlPlayback));
    partial void OnActiveQueueChanged(PlayerQueue? value)
    {
        OnPropertyChanged(nameof(CanControlPlayback));
        OnPropertyChanged(nameof(CanAdjustPlaybackSpeed));
    }
    partial void OnCurrentTrackNameChanged(string? value) => OnPropertyChanged(nameof(CanControlPlayback));

    partial void OnActiveGroupMemberCountChanged(int value)
    {
        OnPropertyChanged(nameof(ActiveGroupMembersLabel));
    }

    partial void OnElapsedSecondsChanged(double value)
    {
        ElapsedText = TrackRowViewModel.FormatTime(value);
        UpdateDurationDisplayText();
        if (!_isUserSeeking)
        {
            SyncProgressPercent();
        }
    }

    partial void OnDurationSecondsChanged(double value)
    {
        DurationText = TrackRowViewModel.FormatTime(value);
        UpdateDurationDisplayText();
        if (!_isUserSeeking)
        {
            SyncProgressPercent();
        }
    }

    partial void OnShowRemainingTimeChanged(bool value)
    {
        UpdateDurationDisplayText();
    }

    private void UpdateDurationDisplayText()
    {
        if (ShowRemainingTime && DurationSeconds > 0)
        {
            var remaining = Math.Max(0.0, DurationSeconds - Math.Max(0.0, ElapsedSeconds));
            DurationDisplayText = $"-{TrackRowViewModel.FormatTime(remaining)}";
        }
        else
        {
            DurationDisplayText = DurationText;
        }
    }

    [RelayCommand]
    private void ToggleRemainingTime()
    {
        ShowRemainingTime = !ShowRemainingTime;
        var show = ShowRemainingTime;
        _ = _configService.UpdateAsync(c => c.ShowRemainingTime = show);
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
            ScheduleVolumeSend(leader.PlayerId, level, isGroup: true);
        }
        else
        {
            ScheduleVolumeSend(SelectedPlayer.PlayerId, level, isGroup: false);
        }
    }

    [RelayCommand]
    public void BeginSeek()
    {
        _isUserSeeking = true;
    }

    [RelayCommand]
    public void CancelSeek()
    {
        _isUserSeeking = false;
        ElapsedSeconds = _elapsedAtLastSync;
        SyncProgressPercent();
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
        if (!string.IsNullOrWhiteSpace(preferredPlayerId))
        {
            _preferredPlayerId = preferredPlayerId;
        }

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

            CancelAllVolumeThrottles();
            DetachAllPlayerHandlers();
            _playersById.Clear();
            foreach (var vm in playerVms)
            {
                vm.VolumeChangedByUser += OnMemberVolumeChangedByUser;
                _playersById[vm.PlayerId] = vm;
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
                IsPlaying = false;
                ActiveQueue = null;
                CurrentTrackName = null;
                CurrentArtistName = null;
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
        if (config.ShowRemainingTime != ShowRemainingTime)
        {
            ShowRemainingTime = config.ShowRemainingTime;
        }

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

        var selectionVersion = Interlocked.Increment(ref _playerSelectionVersion);
        foreach (var item in Players)
        {
            item.IsSelected = item.PlayerId == player.PlayerId;
        }

        var isDifferentPlayer = SelectedPlayer?.PlayerId != player.PlayerId;
        if (isDifferentPlayer)
        {
            ActiveQueue = null;
        }

        SelectedPlayer = player;
        HasSelectedPlayer = true;
        _preferredPlayerId = player.PlayerId;
        if (_configService.Current.LastSelectedPlayerId != player.PlayerId)
        {
            var selectedId = player.PlayerId;
            _ = _configService.UpdateAsync(c => c.LastSelectedPlayerId = selectedId);
        }

        RefreshGroupStates();
        var leaderModel = ResolveActiveGroupLeader()?.Model;
        var statePlayer = leaderModel is not null &&
                          leaderModel.PlayerId != player.PlayerId &&
                          (leaderModel.PlaybackState == PlaybackState.Playing || leaderModel.CurrentMedia is not null) &&
                          player.Model.PlaybackState != PlaybackState.Playing &&
                          player.Model.CurrentMedia is null
            ? leaderModel
            : player.Model;
        ApplyPlayerState(statePlayer);

        try
        {
            var queue = await _service.GetActiveQueueAsync(player.PlayerId);
            if (selectionVersion != Volatile.Read(ref _playerSelectionVersion) ||
                SelectedPlayer?.PlayerId != player.PlayerId)
            {
                return;
            }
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
        if (SelectedPlayer is null || !CanControlPlayback)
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
    public async Task StopAsync()
    {
        if (SelectedPlayer is null || !CanControlPlayback)
        {
            return;
        }

        try
        {
            await _service.StopAsync(SelectedPlayer.PlayerId);
        }
        catch (Exception ex)
        {
            StatusError = ex.Message;
        }
    }

    [RelayCommand]
    public Task SkipBack10Async()
    {
        if (ActiveQueueId is null || !CanControlPlayback)
        {
            return Task.CompletedTask;
        }

        var target = Math.Max(0.0, ElapsedSeconds - 10.0);
        return CommitSeekAsync(target);
    }

    [RelayCommand]
    public Task SkipForward10Async()
    {
        if (ActiveQueueId is null || !CanControlPlayback)
        {
            return Task.CompletedTask;
        }

        var max = DurationSeconds > 0 ? DurationSeconds : ElapsedSeconds + 10.0;
        var target = Math.Min(max, ElapsedSeconds + 10.0);
        return CommitSeekAsync(target);
    }

    [RelayCommand]
    private async Task ToggleCurrentFavoriteAsync()
    {
        var item = ActiveQueue?.CurrentItem?.MediaItem;
        if (item is null)
        {
            return;
        }

        try
        {
            await _service.ToggleFavoriteAsync(item);
            IsCurrentTrackFavorite = item.Favorite ?? false;
        }
        catch (Exception ex)
        {
            StatusError = ex.Message;
        }
    }

    public void SyncCurrentFavoriteFromItem(MediaItemBase item)
    {
        var current = ActiveQueue?.CurrentItem?.MediaItem;
        if (current is null)
        {
            return;
        }

        if (ReferenceEquals(current, item) ||
            (!string.IsNullOrEmpty(current.ItemId) &&
             string.Equals(current.ItemId, item.ItemId, StringComparison.Ordinal) &&
             string.Equals(current.Provider, item.Provider, StringComparison.Ordinal)))
        {
            current.Favorite = item.Favorite;
            IsCurrentTrackFavorite = item.Favorite ?? false;
        }
    }

    [RelayCommand]
    public async Task StartCurrentTrackRadioAsync()
    {
        var item = ActiveQueue?.CurrentItem?.MediaItem;
        if (item is null)
        {
            return;
        }

        await PlayItemAsync(item, PlayMode.Replace, radioMode: true);
    }

    [RelayCommand]
    public async Task ToggleCrossfadeAsync()
    {
        var queueId = ActiveQueueId;
        if (string.IsNullOrEmpty(queueId))
        {
            return;
        }

        try
        {
            var next = !CrossfadeEnabled;
            await _service.SetCrossfadeAsync(queueId, next);
            CrossfadeEnabled = next;
        }
        catch (Exception ex)
        {
            StatusError = ex.Message;
        }
    }

    [RelayCommand]
    public async Task ToggleAutoplayAsync()
    {
        var queueId = ActiveQueueId;
        if (string.IsNullOrEmpty(queueId))
        {
            return;
        }

        try
        {
            var next = !AutoplayEnabled;
            await _service.SetAutoplayAsync(queueId, next);
            AutoplayEnabled = next;
        }
        catch (Exception ex)
        {
            StatusError = ex.Message;
        }
    }

    [RelayCommand]
    public async Task SetPlaybackSpeedAsync(double speed)
    {
        var queueId = ActiveQueueId;
        if (string.IsNullOrEmpty(queueId) || !CanAdjustPlaybackSpeed)
        {
            return;
        }

        var clamped = Math.Clamp(speed, 0.5, 2.0);
        try
        {
            await _service.SetPlaybackSpeedAsync(queueId, clamped);
            PlaybackSpeed = clamped;
        }
        catch (Exception ex)
        {
            StatusError = ex.Message;
        }
    }

    [RelayCommand]
    public void SetSleepTimerMinutes(int minutes)
    {
        if (minutes <= 0)
        {
            CancelSleepTimer();
            return;
        }

        _sleepAtEndOfTrack = false;
        _sleepEndTrackKey = null;
        _sleepDeadlineUtc = DateTimeOffset.UtcNow.AddMinutes(minutes);
        IsSleepTimerActive = true;
        UpdateSleepTimerText();
        EnsureSleepTimerRunning();
    }

    [RelayCommand]
    public void SetSleepTimerEndOfTrack()
    {
        _sleepDeadlineUtc = null;
        _sleepAtEndOfTrack = true;
        _sleepEndTrackKey = ActiveQueue?.CurrentItem?.QueueItemId ?? CurrentTrackName;
        IsSleepTimerActive = true;
        SleepTimerText = "End of track";
        _sleepTimer?.Stop();
    }

    [RelayCommand]
    public void CancelSleepTimer()
    {
        _sleepTimer?.Stop();
        _sleepDeadlineUtc = null;
        _sleepAtEndOfTrack = false;
        _sleepEndTrackKey = null;
        IsSleepTimerActive = false;
        SleepTimerText = string.Empty;
    }

    private void EnsureSleepTimerRunning()
    {
        if (Application.Current is null)
        {
            return;
        }

        if (_sleepTimer is null)
        {
            _sleepTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _sleepTimer.Tick += OnSleepTimerTick;
        }

        _sleepTimer.Start();
    }

    private void OnSleepTimerTick(object? sender, EventArgs e)
    {
        if (_sleepDeadlineUtc is not { } deadline)
        {
            _sleepTimer?.Stop();
            return;
        }

        var remaining = deadline - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            CancelSleepTimer();
            if (IsPlaying)
            {
                _ = StopAsync();
            }
            return;
        }

        UpdateSleepTimerText();
    }

    private void UpdateSleepTimerText()
    {
        if (_sleepDeadlineUtc is not { } deadline)
        {
            SleepTimerText = _sleepAtEndOfTrack ? "End of track" : string.Empty;
            return;
        }

        var remaining = deadline - DateTimeOffset.UtcNow;
        SleepTimerText = remaining > TimeSpan.Zero
            ? TrackRowViewModel.FormatTime(remaining.TotalSeconds)
            : "0:00";
    }

    [RelayCommand]
    private async Task NextAsync()
    {
        if (SelectedPlayer is null || !CanControlPlayback)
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
        if (SelectedPlayer is null || !CanControlPlayback)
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

    public async Task PlayItemAsync(MediaItemBase item, PlayMode mode = PlayMode.Play, bool radioMode = false)
    {
        var queueId = ActiveQueueId;
        if (string.IsNullOrEmpty(queueId))
        {
            StatusError = "Select a player before starting playback.";
            return;
        }

        try
        {
            await _service.PlayMediaAsync(queueId, item, mode, radioMode);
        }
        catch (Exception ex)
        {
            StatusError = ex.Message;
        }
    }

    public async Task ShufflePlayItemAsync(MediaItemBase item)
    {
        var queueId = ActiveQueueId;
        if (string.IsNullOrEmpty(queueId))
        {
            StatusError = "Select a player before starting playback.";
            return;
        }

        try
        {
            await _service.SetShuffleAsync(queueId, true);
            ShuffleEnabled = true;
            await _service.PlayMediaAsync(queueId, item, PlayMode.Replace, radioMode: false);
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
            _logger.LogDebug(
                "Removing player {PlayerId} from active list (Available={Available}, HideInUi={HideInUi}).",
                player.PlayerId,
                player.Available,
                player.HideInUi);
            OnPlayerRemoved(player.PlayerId);
            return;
        }

        bool needsGroupRefresh;
        if (!_playersById.TryGetValue(player.PlayerId, out var vm))
        {
            vm = new PlayerItemViewModel(player);
            vm.VolumeChangedByUser += OnMemberVolumeChangedByUser;
            _playersById[vm.PlayerId] = vm;
            var insertIndex = 0;
            while (insertIndex < Players.Count &&
                   string.Compare(Players[insertIndex].DisplayName, vm.DisplayName, StringComparison.OrdinalIgnoreCase) <= 0)
            {
                insertIndex++;
            }
            Players.Insert(insertIndex, vm);
            needsGroupRefresh = true;
        }
        else
        {
            var previousModel = vm.Model;
            vm.UpdateFrom(player);
            needsGroupRefresh = HasGroupRelevantChange(previousModel, player);
        }

        if (needsGroupRefresh)
        {
            RefreshGroupStates();
        }

        if (SelectedPlayer is null)
        {
            var preferredId = !string.IsNullOrWhiteSpace(_preferredPlayerId)
                ? _preferredPlayerId
                : _configService.Current.LastSelectedPlayerId;
            if (!string.IsNullOrWhiteSpace(preferredId) &&
                string.Equals(player.PlayerId, preferredId, StringComparison.OrdinalIgnoreCase))
            {
                _ = SelectPlayerAsync(vm);
                return;
            }
        }

        if (SelectedPlayer?.PlayerId == player.PlayerId)
        {
            ApplyPlayerState(player);
        }
        else if (ResolveActiveGroupLeader()?.PlayerId == player.PlayerId)
        {
            ApplyPlayerState(player);
        }
    }

    private void OnPlayerRemoved(string playerId)
    {
        if (_playersById.Remove(playerId, out var existing))
        {
            existing.VolumeChangedByUser -= OnMemberVolumeChangedByUser;
            Players.Remove(existing);
        }

        if (SelectedPlayer?.PlayerId == playerId)
        {
            SelectedPlayer = null;
            HasSelectedPlayer = false;
            IsPlaying = false;
            ActiveQueue = null;
            CurrentTrackName = null;
            CurrentArtistName = null;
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

        if (queue.QueueId == ActiveQueue?.QueueId ||
            queue.QueueId == SelectedPlayer.PlayerId ||
            queue.QueueId == ResolveActiveGroupLeader()?.PlayerId)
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

        if (e.QueueId == ActiveQueue?.QueueId ||
            e.QueueId == SelectedPlayer.PlayerId ||
            e.QueueId == ResolveActiveGroupLeader()?.PlayerId)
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
            CurrentTrackName = string.IsNullOrWhiteSpace(media.Title) ? null : media.Title.Trim();
            CurrentArtistName = string.IsNullOrWhiteSpace(media.Artist) ? null : media.Artist.Trim();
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
            CurrentTrackName = null;
            CurrentArtistName = null;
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
        CrossfadeEnabled = queue.CrossfadeEnabled;
        CrossfadeAvailable = queue.CrossfadeAvailable;
        AutoplayEnabled = queue.AutoplayEnabled;
        PlaybackSpeed = queue.PlaybackSpeed is > 0 ? queue.PlaybackSpeed.Value : 1.0;

        if (_sleepAtEndOfTrack)
        {
            var currentKey = queue.CurrentItem?.QueueItemId ?? CurrentTrackName;
            if (!string.IsNullOrEmpty(_sleepEndTrackKey) && !string.Equals(_sleepEndTrackKey, currentKey, StringComparison.Ordinal))
            {
                CancelSleepTimer();
                if (IsPlaying)
                {
                    _ = StopAsync();
                }
            }
        }

        if (queue.CurrentItem is { } current)
        {
            if (current.MediaItem is { } mi)
            {
                CanToggleCurrentFavorite = true;
                IsCurrentTrackFavorite = mi.Favorite ?? false;

                var queueTrackName = !string.IsNullOrWhiteSpace(mi.Name)
                    ? mi.Name.Trim()
                    : (!string.IsNullOrWhiteSpace(current.Name) ? current.Name.Trim() : null);
                var queueArtist = mi.Artists is { Count: > 0 }
                    ? string.Join(", ", mi.Artists.Select(a => a.Name).Where(n => !string.IsNullOrWhiteSpace(n)))
                    : null;
                if (string.IsNullOrWhiteSpace(queueArtist))
                {
                    queueArtist = SelectedPlayer?.Model.CurrentMedia?.Artist?.Trim();
                }

                CurrentTrackName = queueTrackName;
                CurrentArtistName = string.IsNullOrWhiteSpace(queueArtist) ? null : queueArtist;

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
                CurrentTrackName = current.Name.Trim();
                var fallbackArtist = SelectedPlayer?.Model.CurrentMedia?.Artist?.Trim();
                CurrentArtistName = string.IsNullOrWhiteSpace(fallbackArtist) ? null : fallbackArtist;
                TrackTitle = current.Name;
            }

            if (current.Duration is > 0)
            {
                DurationSeconds = current.Duration.Value;
            }
        }
        else if ((ResolveActiveGroupLeader()?.Model.CurrentMedia ?? SelectedPlayer?.Model.CurrentMedia) is null)
        {
            CanToggleCurrentFavorite = false;
            IsCurrentTrackFavorite = false;
            CurrentTrackName = null;
            CurrentArtistName = null;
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
        !StringListsEqual(previous.GroupMembers, current.GroupMembers) ||
        !StringListsEqual(previous.StaticGroupMembers, current.StaticGroupMembers) ||
        !StringListsEqual(previous.CanGroupWith, current.CanGroupWith) ||
        !FeatureListsEqual(previous.SupportedFeatures, current.SupportedFeatures);

    private static bool StringListsEqual(IReadOnlyList<string>? a, IReadOnlyList<string>? b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        var countA = a?.Count ?? 0;
        var countB = b?.Count ?? 0;
        if (countA != countB)
        {
            return false;
        }

        for (var i = 0; i < countA; i++)
        {
            if (!string.Equals(a![i], b![i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool FeatureListsEqual(IReadOnlyList<PlayerFeature>? a, IReadOnlyList<PlayerFeature>? b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        var countA = a?.Count ?? 0;
        var countB = b?.Count ?? 0;
        if (countA != countB)
        {
            return false;
        }

        for (var i = 0; i < countA; i++)
        {
            if (a![i] != b![i])
            {
                return false;
            }
        }

        return true;
    }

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

    private void OnMemberVolumeChangedByUser(PlayerItemViewModel player, int volume)
    {
        ScheduleVolumeSend(player.PlayerId, volume, isGroup: false);
    }

    private void ScheduleVolumeSend(string playerId, int level, bool isGroup)
    {
        if (string.IsNullOrEmpty(playerId))
        {
            return;
        }

        var key = isGroup ? $"g:{playerId}" : $"p:{playerId}";
        bool sendNow = false;
        CancellationTokenSource? delayedCts = null;
        VolumeThrottleSlot? targetSlot = null;
        TimeSpan delay = TimeSpan.Zero;

        lock (_volumeThrottleLock)
        {
            if (_isDisposed)
            {
                return;
            }

            if (!_volumeSlots.TryGetValue(key, out var slot))
            {
                slot = new VolumeThrottleSlot();
                _volumeSlots[key] = slot;
            }

            var now = DateTimeOffset.UtcNow;
            var interval = VolumeThrottleInterval;
            if (interval <= TimeSpan.Zero || (now - slot.LastSentUtc) >= interval)
            {
                if (slot.PendingCts is not null)
                {
                    slot.PendingCts.Cancel();
                    slot.PendingCts.Dispose();
                    slot.PendingCts = null;
                }

                slot.PendingVolume = null;
                slot.LastSentVolume = level;
                slot.LastSentUtc = now;
                sendNow = true;
            }
            else
            {
                if (slot.PendingVolume is null && slot.LastSentVolume == level)
                {
                    return;
                }

                slot.PendingVolume = level;
                if (slot.PendingCts is null)
                {
                    delayedCts = new CancellationTokenSource();
                    slot.PendingCts = delayedCts;
                    targetSlot = slot;
                    delay = interval - (now - slot.LastSentUtc);
                    if (delay < TimeSpan.FromMilliseconds(1))
                    {
                        delay = TimeSpan.FromMilliseconds(1);
                    }
                }
            }
        }

        if (sendNow)
        {
            _ = isGroup ? SendGroupVolumeSafeAsync(playerId, level) : SendVolumeSafeAsync(playerId, level);
        }
        else if (delayedCts is not null && targetSlot is not null)
        {
            _ = FlushPendingVolumeAfterDelayAsync(playerId, isGroup, targetSlot, delay, delayedCts);
        }
    }

    private async Task FlushPendingVolumeAfterDelayAsync(
        string playerId,
        bool isGroup,
        VolumeThrottleSlot slot,
        TimeSpan delay,
        CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(delay, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        int pending;
        lock (_volumeThrottleLock)
        {
            if (!ReferenceEquals(slot.PendingCts, cts))
            {
                return;
            }

            slot.PendingCts = null;
            cts.Dispose();

            if (_isDisposed || slot.PendingVolume is not { } value || value == slot.LastSentVolume)
            {
                slot.PendingVolume = null;
                return;
            }

            pending = value;
            slot.PendingVolume = null;
            slot.LastSentVolume = pending;
            slot.LastSentUtc = DateTimeOffset.UtcNow;
        }

        await (isGroup ? SendGroupVolumeSafeAsync(playerId, pending) : SendVolumeSafeAsync(playerId, pending)).ConfigureAwait(false);
    }

    private void CancelAllVolumeThrottles()
    {
        lock (_volumeThrottleLock)
        {
            foreach (var slot in _volumeSlots.Values)
            {
                if (slot.PendingCts is not null)
                {
                    slot.PendingCts.Cancel();
                    slot.PendingCts.Dispose();
                    slot.PendingCts = null;
                }

                slot.PendingVolume = null;
            }

            _volumeSlots.Clear();
        }
    }

    private void DetachAllPlayerHandlers()
    {
        foreach (var player in Players)
        {
            player.VolumeChangedByUser -= OnMemberVolumeChangedByUser;
        }
    }

    private void SetStatusErrorOnUi(string message)
    {
        if (Application.Current is null || Dispatcher.UIThread.CheckAccess())
        {
            StatusError = message;
        }
        else
        {
            Dispatcher.UIThread.Post(() => StatusError = message);
        }
    }

    public void ResetForSignOut()
    {
        Interlocked.Increment(ref _playerSelectionVersion);
        _progressTimer?.Stop();
        CancelSleepTimer();
        CancelAllVolumeThrottles();
        DetachAllPlayerHandlers();
        _playersById.Clear();
        Players.Clear();

        _artworkColorCts?.Cancel();
        _artworkColorCts?.Dispose();
        _artworkColorCts = null;
        _lastArtworkUrl = null;
        _preferredPlayerId = null;
        _isUserSeeking = false;
        _elapsedAtLastSync = 0;

        SelectedPlayer = null;
        HasSelectedPlayer = false;
        ActiveQueue = null;
        IsPlaying = false;
        IsGroupActive = false;
        ActiveGroupMemberCount = 0;
        CurrentTrackName = null;
        CurrentArtistName = null;
        TrackTitle = "Nothing playing";
        TrackSubtitle = "Select a player to control playback";
        SelectedPlayerLabel = "No player";
        ArtworkUrl = null;
        CanToggleCurrentFavorite = false;
        IsCurrentTrackFavorite = false;
        DurationSeconds = 0;
        ElapsedSeconds = 0;
        StatusError = null;
        ClearWaveform();
    }

    private async Task SendVolumeSafeAsync(string playerId, int volume)
    {
        try
        {
            await _service.SetVolumeAsync(playerId, volume);
        }
        catch (Exception ex)
        {
            SetStatusErrorOnUi(ex.Message);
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
            SetStatusErrorOnUi(ex.Message);
        }
    }

    public void Dispose()
    {
        _isDisposed = true;
        CancelAllVolumeThrottles();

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

        if (_sleepTimer is not null)
        {
            _sleepTimer.Stop();
            _sleepTimer.Tick -= OnSleepTimerTick;
        }

        DetachAllPlayerHandlers();
        _service.PlayerUpdated -= OnPlayerUpdated;
        _service.PlayerRemoved -= OnPlayerRemoved;
        _service.QueueUpdated -= OnQueueUpdated;
        _service.QueueTimeUpdated -= OnQueueTimeUpdated;
        _configService.ConfigChanged -= OnConfigChanged;
    }
}
