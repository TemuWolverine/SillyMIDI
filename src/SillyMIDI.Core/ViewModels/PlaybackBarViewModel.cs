using Avalonia;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SillyMIDI.Configuration;
using SillyMIDI.Extensions;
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
    private SleepTimerMode? _sleepTimerMode;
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

    [RelayCommand(AllowConcurrentExecutions = true)]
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

    [RelayCommand(AllowConcurrentExecutions = true)]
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

    [RelayCommand(AllowConcurrentExecutions = true)]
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
    public async Task SetSleepTimerMinutesAsync(int minutes)
    {
        if (minutes <= 0)
        {
            await CancelSleepTimerAsync();
            return;
        }

        if (SelectedPlayer is null)
        {
            return;
        }

        var playerId = SelectedPlayer.PlayerId;
        try
        {
            var expiresAt = await _service.SetSleepTimerAsync(playerId, seconds: minutes * 60, mode: SleepTimerMode.Duration);
            ApplyServerSleepTimer(expiresAt ?? (DateTimeOffset.UtcNow.AddMinutes(minutes).ToUnixTimeMilliseconds() / 1000.0), SleepTimerMode.Duration);
        }
        catch (Exception ex)
        {
            SetStatusErrorOnUi($"Failed to set sleep timer: {ex.Message}");
        }
    }

    [RelayCommand]
    public async Task SetSleepTimerEndOfTrackAsync()
    {
        if (SelectedPlayer is null)
        {
            return;
        }

        var playerId = SelectedPlayer.PlayerId;
        try
        {
            var expiresAt = await _service.SetSleepTimerAsync(playerId, mode: SleepTimerMode.EndOfItem);
            ApplyServerSleepTimer(expiresAt, SleepTimerMode.EndOfItem);
        }
        catch (Exception ex)
        {
            SetStatusErrorOnUi($"Failed to set sleep timer: {ex.Message}");
        }
    }

    [RelayCommand]
    public async Task CancelSleepTimerAsync()
    {
        if (SelectedPlayer is null)
        {
            ClearLocalSleepTimerState();
            return;
        }

        var playerId = SelectedPlayer.PlayerId;
        try
        {
            await _service.ClearSleepTimerAsync(playerId);
            ClearLocalSleepTimerState();
        }
        catch (Exception ex)
        {
            SetStatusErrorOnUi($"Failed to cancel sleep timer: {ex.Message}");
        }
    }

    private void ApplyServerSleepTimer(double? expiresAtUnixSeconds, SleepTimerMode? mode)
    {
        var hasExpiry = expiresAtUnixSeconds is > 0;
        var hasActiveMode = mode is SleepTimerMode.Duration or SleepTimerMode.EndOfItem or SleepTimerMode.EndOfChapter;

        if (!hasExpiry && !hasActiveMode)
        {
            ClearLocalSleepTimerState();
            return;
        }

        DateTimeOffset? deadline = null;
        if (hasExpiry)
        {
            var candidate = DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Round(expiresAtUnixSeconds!.Value * 1000.0));
            if (candidate > DateTimeOffset.UtcNow || mode is SleepTimerMode.EndOfItem or SleepTimerMode.EndOfChapter)
            {
                deadline = candidate;
            }
            else
            {
                ClearLocalSleepTimerState();
                return;
            }
        }

        _sleepTimerMode = mode ?? (deadline.HasValue ? SleepTimerMode.Duration : null);
        _sleepDeadlineUtc = deadline;
        IsSleepTimerActive = true;
        UpdateSleepTimerText();

        if (_sleepDeadlineUtc.HasValue)
        {
            EnsureSleepTimerRunning();
        }
        else
        {
            _sleepTimer?.Stop();
        }
    }

    private void ClearLocalSleepTimerState()
    {
        _sleepTimer?.Stop();
        _sleepDeadlineUtc = null;
        _sleepTimerMode = null;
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
            // Music Assistant executes the actual stop on the server; just clear the local countdown display.
            if (_sleepTimerMode is SleepTimerMode.EndOfItem or SleepTimerMode.EndOfChapter)
            {
                _sleepTimer?.Stop();
                UpdateSleepTimerText();
            }
            else
            {
                ClearLocalSleepTimerState();
            }
            return;
        }

        UpdateSleepTimerText();
    }

    private void UpdateSleepTimerText()
    {
        if (_sleepTimerMode == SleepTimerMode.EndOfItem)
        {
            SleepTimerText = "End of track";
            return;
        }

        if (_sleepTimerMode == SleepTimerMode.EndOfChapter)
        {
            SleepTimerText = "End of chapter";
            return;
        }

        if (_sleepDeadlineUtc is not { } deadline)
        {
            SleepTimerText = string.Empty;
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
        ApplyServerSleepTimer(player.SleepTimerExpiresAt, player.SleepTimerMode);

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

            var queueItem = ActiveQueue?.CurrentItem;
            var queueArt = queueItem is not null
                ? (ImageUrlHelper.ResolveMediaImageUrl(queueItem.MediaItem, _service.CurrentServerUrl, 256)
                   ?? ImageUrlHelper.ResolveImage(queueItem.Image, _service.CurrentServerUrl, 256))
                : null;
            var resolvedArt = queueArt ?? ImageUrlHelper.ResolveCurrentMediaImageUrl(media, _service.CurrentServerUrl, 256);
            if (!string.IsNullOrWhiteSpace(resolvedArt) || queueItem is null)
            {
                UpdateArtworkUrl(resolvedArt);
            }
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
                if (!string.IsNullOrWhiteSpace(resolved))
                {
                    UpdateArtworkUrl(resolved);
                }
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

    private void OnProgressTick(object? sender, EventArgs e)
    {
        if (!IsPlaying || _isUserSeeking || DurationSeconds <= 0)
        {
            return;
        }

        var elapsed = _elapsedAtLastSync + (DateTimeOffset.UtcNow - _lastSyncUtc).TotalSeconds;
        ElapsedSeconds = Math.Clamp(elapsed, 0, DurationSeconds);
    }

    private void SetStatusErrorOnUi(string message) => UiThread.PostOrInvoke(() => StatusError = message);

    public void ResetForSignOut()
    {
        Interlocked.Increment(ref _playerSelectionVersion);
        _progressTimer?.Stop();
        ClearLocalSleepTimerState();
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
