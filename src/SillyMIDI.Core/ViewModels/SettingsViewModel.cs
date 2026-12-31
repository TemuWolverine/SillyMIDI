using Avalonia;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Sendspin.SDK.Client;
using SillyMIDI.Configuration;
using SillyMIDI.Extensions;
using SillyMIDI.Logging;
using SillyMIDI.Platform;
using SillyMIDI.Playback;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class SettingsViewModel : PageViewModelBase, IDisposable
{
    private readonly IUpdateService _updateService;
    private readonly IAppConfigService _configService;
    private readonly IThemeService _themeService;
    private readonly FileLoggerSettings _fileLoggerSettings;
    private readonly ILogFileLauncher _logFileLauncher;
    private readonly ISendspinPlaybackService? _sendspin;
    private readonly IMusicAssistantService? _musicAssistantService;
    private readonly BoundedDiskImageByteCache? _imageCache;
    private readonly ILogger<SettingsViewModel> _logger;

    private bool _isSyncing;

    public SettingsViewModel(
        IUpdateService updateService,
        IAppConfigService configService,
        IThemeService themeService,
        FileLoggerSettings fileLoggerSettings,
        ILogFileLauncher logFileLauncher,
        ILogger<SettingsViewModel>? logger = null,
        ISendspinPlaybackService? sendspin = null,
        IMusicAssistantService? musicAssistantService = null,
        BoundedDiskImageByteCache? imageCache = null)
    {
        ArgumentNullException.ThrowIfNull(updateService);
        ArgumentNullException.ThrowIfNull(configService);
        ArgumentNullException.ThrowIfNull(themeService);
        ArgumentNullException.ThrowIfNull(fileLoggerSettings);
        ArgumentNullException.ThrowIfNull(logFileLauncher);

        _updateService = updateService;
        _configService = configService;
        _themeService = themeService;
        _fileLoggerSettings = fileLoggerSettings;
        _logFileLauncher = logFileLauncher;
        _sendspin = sendspin;
        _musicAssistantService = musicAssistantService;
        _imageCache = imageCache;
        _logger = logger ?? NullLogger<SettingsViewModel>.Instance;

        Title = "Settings";
        StatusSummary = GetInitialStatusSummary();
        ArtworkCacheSizeText = _imageCache is not null ? "Calculating..." : "Unavailable";

        _sendspin?.StateChanged += OnSendspinStateChanged;

        RefreshSendspinState();
        RefreshOutputDevices();
        RefreshKeyboardShortcuts();
    }

    public event Action? SignOutRequested;
    public event Action? UpdateStateChanged;
    public event Action? SendspinStateChanged;

    public string CurrentVersion => _updateService.CurrentVersion;
    public string RepositoryUrl => _updateService.RepositoryUrl;
    public bool IsUpdateSupported => _updateService.IsSupported;
    public bool IsVelopackInstalled => _updateService.IsInstalled;
    public bool IsDesktopPlatform => !OperatingSystem.IsAndroid() && !OperatingSystem.IsIOS();
    public IReadOnlyList<LogLevel> AvailableLogLevels { get; } =
    [
        LogLevel.Trace,
        LogLevel.Debug,
        LogLevel.Information,
        LogLevel.Warning,
        LogLevel.Error,
        LogLevel.Critical
    ];
    public string LogFilePath => _fileLoggerSettings.LogFilePath;
    public bool CanShowLogFile => _logFileLauncher.IsSupported;

    [ObservableProperty]
    public partial AppThemeMode ThemeMode { get; set; } = AppThemeMode.System;

    public bool IsSystemTheme => ThemeMode == AppThemeMode.System;
    public bool IsLightTheme => ThemeMode == AppThemeMode.Light;
    public bool IsDarkTheme => ThemeMode == AppThemeMode.Dark;

    [ObservableProperty]
    public partial bool DynamicColorEnabled { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowSidebarArtists { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowSidebarAlbums { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowSidebarTracks { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowSidebarPlaylists { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowSidebarAudiobooks { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowSidebarPodcasts { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowSidebarRadio { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowSidebarGenres { get; set; } = true;

    [ObservableProperty]
    public partial bool MinimizeToTray { get; set; }

    [ObservableProperty]
    public partial bool CloseToTray { get; set; }

    [ObservableProperty]
    public partial bool AlwaysOnTop { get; set; }

    [ObservableProperty]
    public partial string ArtworkCacheSizeText { get; set; } = "Unavailable";

    private int _cacheScanInFlight;

    public override Task InitializeAsync()
    {
        RefreshCacheSizeText();
        return Task.CompletedTask;
    }

    [ObservableProperty]
    public partial string? CacheActionMessage { get; set; }

    public bool HasCacheActionMessage => !string.IsNullOrWhiteSpace(CacheActionMessage);

    partial void OnCacheActionMessageChanged(string? value) => OnPropertyChanged(nameof(HasCacheActionMessage));

    public bool CanManageArtworkCache => _imageCache is not null;

    [RelayCommand]
    private void RefreshCacheSizeText()
    {
        if (_imageCache is null)
        {
            ArtworkCacheSizeText = "Unavailable";
            return;
        }

        if (Interlocked.CompareExchange(ref _cacheScanInFlight, 1, 0) != 0)
        {
            return;
        }

        var cache = _imageCache;
        _ = Task.Run(() =>
        {
            try
            {
                var bytes = cache.GetDiskUsageBytes();
                var text = bytes switch
                {
                    < 1024 => $"{bytes} B",
                    < 1024 * 1024 => $"{bytes / 1024.0:F1} KB",
                    _ => $"{bytes / (1024.0 * 1024.0):F1} MB"
                };
                DispatchToUi(() => ArtworkCacheSizeText = text);
            }
            finally
            {
                Interlocked.Exchange(ref _cacheScanInFlight, 0);
            }
        });
    }

    [RelayCommand]
    private void ClearArtworkCache()
    {
        if (_imageCache is null)
        {
            return;
        }

        try
        {
            _imageCache.Clear();
            RefreshCacheSizeText();
            CacheActionMessage = "Artwork cache cleared.";
        }
        catch (Exception ex)
        {
            CacheActionMessage = $"Could not clear cache: {ex.Message}";
        }
    }

    [ObservableProperty]
    public partial bool AutoCheckForUpdates { get; set; } = true;

    [ObservableProperty]
    public partial bool LoggingEnabled { get; set; }

    [ObservableProperty]
    public partial LogLevel FileLogLevel { get; set; } = LogLevel.Information;

    [ObservableProperty]
    public partial string? LogActionMessage { get; set; }

    [ObservableProperty]
    public partial bool IsCheckingForUpdates { get; set; }

    [ObservableProperty]
    public partial bool IsDownloadingUpdate { get; set; }

    [ObservableProperty]
    public partial int DownloadProgress { get; set; }

    [ObservableProperty]
    public partial UpdateCheckStatus? UpdateStatus { get; set; }

    [ObservableProperty]
    public partial string? AvailableVersion { get; set; }

    [ObservableProperty]
    public partial string? ReleaseNotes { get; set; }

    [ObservableProperty]
    public partial string? UpdateErrorMessage { get; set; }

    [ObservableProperty]
    public partial string? LastCheckedText { get; set; }

    [ObservableProperty]
    public partial string StatusSummary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ServerUrlDisplay { get; set; } = "Not connected";

    [ObservableProperty]
    public partial string UserNameDisplay { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SendspinClientId { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SendspinStatusText { get; set; } = "Unavailable on this platform";

    [ObservableProperty]
    public partial string? SendspinErrorMessage { get; set; }

    [ObservableProperty]
    public partial string SendspinPairingToken { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsPairingSendspin { get; set; }

    [ObservableProperty]
    public partial string? SendspinActionMessage { get; set; }

    [ObservableProperty]
    public partial bool PairingTokenCopied { get; set; }

    public bool IsSendspinSupported => _sendspin?.IsSupported ?? false;
    public bool SupportsOutputDeviceSelection => _sendspin?.SupportsOutputDeviceSelection ?? false;
    public BulkObservableCollection<AudioDeviceOption> OutputDevices { get; } = [];

    [ObservableProperty]
    public partial AudioDeviceOption? SelectedOutputDevice { get; set; }

    private bool _suppressOutputDeviceSave;

    partial void OnSelectedOutputDeviceChanged(AudioDeviceOption? value)
    {
        if (_suppressOutputDeviceSave || _sendspin is null)
        {
            return;
        }

        var deviceId = value?.Id;
        _ = _configService.UpdateAsync(cfg => cfg.SendspinOutputDeviceId = deviceId);
        _ = _sendspin.SetOutputDeviceAsync(deviceId);
    }

    [RelayCommand]
    private void RefreshOutputDevices()
    {
        if (!SupportsOutputDeviceSelection || _sendspin is null)
        {
            OutputDevices.Clear();
            return;
        }

        var devices = _sendspin.GetOutputDevices();
        var options = new List<AudioDeviceOption>(devices.Count + 1)
        {
            new(null, "System default")
        };

        foreach (var device in devices)
        {
            options.Add(new AudioDeviceOption(device.Id, device.IsDefault ? $"{device.Name} (default)" : device.Name));
        }

        _suppressOutputDeviceSave = true;
        try
        {
            OutputDevices.ReplaceAll(options);
            var savedId = _configService.Current.SendspinOutputDeviceId;
            var match = !string.IsNullOrWhiteSpace(savedId)
                ? options.FirstOrDefault(o => string.Equals(o.Id, savedId, StringComparison.OrdinalIgnoreCase))
                : null;
            SelectedOutputDevice = match ?? options[0];

            // Apply saved device to Sendspin if still present; otherwise fall back to system default.
            var resolvedId = match?.Id;
            if (!string.Equals(_sendspin.SelectedOutputDeviceId, resolvedId, StringComparison.Ordinal))
            {
                _ = _sendspin.SetOutputDeviceAsync(resolvedId);
            }
        }
        finally
        {
            _suppressOutputDeviceSave = false;
        }
    }

    public sealed record AudioDeviceOption(string? Id, string DisplayName)
    {
        public override string ToString() => DisplayName;
    }

    public BulkObservableCollection<KeyboardShortcutItemViewModel> KeyboardShortcuts { get; } = [];
    private KeyboardShortcutService? _shortcutService;
    private KeyboardShortcutItemViewModel? _recordingShortcut;

    public bool IsRecordingShortcut => _recordingShortcut is not null;

    [ObservableProperty]
    public partial string? ShortcutErrorMessage { get; set; }

    public bool HasShortcutError => !string.IsNullOrWhiteSpace(ShortcutErrorMessage);

    partial void OnShortcutErrorMessageChanged(string? value)
        => OnPropertyChanged(nameof(HasShortcutError));

    private void RefreshKeyboardShortcuts()
    {
        _shortcutService ??= new KeyboardShortcutService(_configService);
        var items = new List<KeyboardShortcutItemViewModel>();
        foreach (var action in Enum.GetValues<KeyboardShortcutAction>())
        {
            items.Add(new KeyboardShortcutItemViewModel(
                action,
                FormatShortcutActionLabel(action),
                _shortcutService.GetBindingString(action)));
        }

        KeyboardShortcuts.ReplaceAll(items);
    }

    [RelayCommand]
    private void StartRecordingShortcut(KeyboardShortcutItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        ShortcutErrorMessage = null;
        if (_recordingShortcut is not null && !ReferenceEquals(_recordingShortcut, item))
        {
            _recordingShortcut.IsRecording = false;
        }

        if (item.IsRecording)
        {
            item.IsRecording = false;
            _recordingShortcut = null;
        }
        else
        {
            item.IsRecording = true;
            _recordingShortcut = item;
        }

        OnPropertyChanged(nameof(IsRecordingShortcut));
    }

    public void CancelRecordingShortcut()
    {
        if (_recordingShortcut is not null)
        {
            _recordingShortcut.IsRecording = false;
            _recordingShortcut = null;
            OnPropertyChanged(nameof(IsRecordingShortcut));
        }

        ShortcutErrorMessage = null;
    }

    public async Task CaptureShortcutKeyAsync(string gestureText)
    {
        var recording = _recordingShortcut;
        if (recording is null || string.IsNullOrWhiteSpace(gestureText))
        {
            return;
        }

        _shortcutService ??= new KeyboardShortcutService(_configService);
        var conflict = _shortcutService.FindConflict(recording.Action, gestureText);
        if (conflict is { } conflictingAction)
        {
            ShortcutErrorMessage = $"'{gestureText}' is already assigned to {FormatShortcutActionLabel(conflictingAction)}.";
            return;
        }

        await _shortcutService.SetBindingAsync(recording.Action, gestureText);
        recording.BindingText = gestureText;
        recording.IsRecording = false;
        _recordingShortcut = null;
        ShortcutErrorMessage = null;
        OnPropertyChanged(nameof(IsRecordingShortcut));
    }

    [RelayCommand]
    private async Task ResetShortcutsAsync()
    {
        CancelRecordingShortcut();
        _shortcutService ??= new KeyboardShortcutService(_configService);
        await _shortcutService.ResetToDefaultsAsync();
        RefreshKeyboardShortcuts();
    }

    private static string FormatShortcutActionLabel(KeyboardShortcutAction action) => action switch
    {
        KeyboardShortcutAction.PlayPause => "Play / Pause",
        KeyboardShortcutAction.SeekBack => "Seek backward 10s",
        KeyboardShortcutAction.SeekForward => "Seek forward 10s",
        KeyboardShortcutAction.VolumeUp => "Volume up 5%",
        KeyboardShortcutAction.VolumeDown => "Volume down 5%",
        KeyboardShortcutAction.ToggleMute => "Toggle mute",
        KeyboardShortcutAction.NextTrack => "Next track",
        KeyboardShortcutAction.PreviousTrack => "Previous track",
        KeyboardShortcutAction.FocusSearch => "Search",
        KeyboardShortcutAction.ToggleMiniPlayer => "Toggle mini player",
        KeyboardShortcutAction.GoBack => "Navigate back",
        _ => action.ToString()
    };

    public sealed partial class KeyboardShortcutItemViewModel : ObservableObject
    {
        public KeyboardShortcutItemViewModel(KeyboardShortcutAction action, string label, string bindingText)
        {
            Action = action;
            Label = label;
            BindingText = bindingText;
        }

        public KeyboardShortcutAction Action { get; }
        public string Label { get; }

        [ObservableProperty]
        public partial string BindingText { get; set; } = string.Empty;

        [ObservableProperty]
        public partial bool IsRecording { get; set; }

        public string ButtonText => IsRecording ? "Press keys… (Esc cancels)" : "Change";

        partial void OnIsRecordingChanged(bool value)
            => OnPropertyChanged(nameof(ButtonText));
    }
    public string SendspinBackendName => _sendspin?.BackendName ?? "None";
    public string SendspinClientName => _sendspin?.ClientName ?? string.Empty;
    public bool HasSendspinClientId => !string.IsNullOrWhiteSpace(SendspinClientId);
    public bool HasSendspinError => !string.IsNullOrWhiteSpace(SendspinErrorMessage);
    public bool HasSendspinPairingToken => !string.IsNullOrWhiteSpace(SendspinPairingToken);
    public bool HasSendspinActionMessage => !string.IsNullOrWhiteSpace(SendspinActionMessage);
    public bool CanPairSendspin => IsSendspinSupported && !IsPairingSendspin;
    public bool IsSendspinPaired => _sendspin is not null && _sendspin.IsConnected && _sendspin.TrustLevel == SendspinTrustLevel.Paired;
    public bool NeedsSendspinPairing => IsSendspinSupported && HasSendspinPairingToken && !IsSendspinPaired;
    public string CopyTokenButtonText => PairingTokenCopied ? "Copied" : "Copy";

    public bool HasUserName => !string.IsNullOrWhiteSpace(UserNameDisplay);
    public bool HasLogActionMessage => !string.IsNullOrWhiteSpace(LogActionMessage);
    public bool HasAvailableUpdate => UpdateStatus is UpdateCheckStatus.UpdateAvailable or UpdateCheckStatus.ReadyToRestart;
    public bool IsUpdateAvailable => UpdateStatus == UpdateCheckStatus.UpdateAvailable;
    public bool IsReadyToRestart => UpdateStatus == UpdateCheckStatus.ReadyToRestart;
    public bool HasUpdateError => !string.IsNullOrWhiteSpace(UpdateErrorMessage);
    public bool HasReleaseNotes => !string.IsNullOrWhiteSpace(ReleaseNotes);
    public bool HasLastCheckedText => !string.IsNullOrWhiteSpace(LastCheckedText);
    public bool CanCheckForUpdates => IsUpdateSupported && !IsCheckingForUpdates && !IsDownloadingUpdate;
    public bool CanDownloadUpdate => IsUpdateAvailable && !IsCheckingForUpdates && !IsDownloadingUpdate;
    public string DownloadProgressText => $"{DownloadProgress}%";

    partial void OnThemeModeChanged(AppThemeMode value)
    {
        OnPropertyChanged(nameof(IsSystemTheme));
        OnPropertyChanged(nameof(IsLightTheme));
        OnPropertyChanged(nameof(IsDarkTheme));

        if (!_isSyncing)
        {
            _themeService.ApplyTheme(value);
            _ = _configService.UpdateAsync(c => c.ThemeMode = value);
        }
    }

    partial void OnDynamicColorEnabledChanged(bool value)
    {
        if (!_isSyncing)
        {
            _ = _configService.UpdateAsync(c => c.DynamicColorEnabled = value);
        }
    }

    partial void OnShowSidebarArtistsChanged(bool value) => PersistSidebarVisibility(v => v.ShowArtists = value);
    partial void OnShowSidebarAlbumsChanged(bool value) => PersistSidebarVisibility(v => v.ShowAlbums = value);
    partial void OnShowSidebarTracksChanged(bool value) => PersistSidebarVisibility(v => v.ShowTracks = value);
    partial void OnShowSidebarPlaylistsChanged(bool value) => PersistSidebarVisibility(v => v.ShowPlaylists = value);
    partial void OnShowSidebarAudiobooksChanged(bool value) => PersistSidebarVisibility(v => v.ShowAudiobooks = value);
    partial void OnShowSidebarPodcastsChanged(bool value) => PersistSidebarVisibility(v => v.ShowPodcasts = value);
    partial void OnShowSidebarRadioChanged(bool value) => PersistSidebarVisibility(v => v.ShowRadio = value);
    partial void OnShowSidebarGenresChanged(bool value) => PersistSidebarVisibility(v => v.ShowGenres = value);

    private void PersistSidebarVisibility(Action<SidebarVisibilitySettings> mutate)
    {
        if (_isSyncing)
        {
            return;
        }

        _ = _configService.UpdateAsync(c =>
        {
            c.SidebarVisibility ??= new SidebarVisibilitySettings();
            mutate(c.SidebarVisibility);
        });
    }

    partial void OnMinimizeToTrayChanged(bool value)
    {
        if (!_isSyncing)
        {
            _ = _configService.UpdateAsync(c => c.MinimizeToTray = value);
        }
    }

    partial void OnCloseToTrayChanged(bool value)
    {
        if (!_isSyncing)
        {
            _ = _configService.UpdateAsync(c => c.CloseToTray = value);
        }
    }

    partial void OnAlwaysOnTopChanged(bool value)
    {
        if (!_isSyncing)
        {
            _ = _configService.UpdateAsync(c => c.AlwaysOnTop = value);
        }
    }

    partial void OnAutoCheckForUpdatesChanged(bool value)
    {
        if (!_isSyncing)
        {
            _ = _configService.UpdateAsync(c => c.AutoCheckForUpdates = value);
        }
    }

    partial void OnLoggingEnabledChanged(bool value)
    {
        if (_isSyncing)
        {
            return;
        }

        _fileLoggerSettings.IsEnabled = value;
        LogActionMessage = null;
        _ = _configService.UpdateAsync(c => c.LoggingEnabled = value);

        if (value)
        {
            _logger.LogInformation("File logging enabled (level: {LogLevel}).", FileLogLevel);
        }
    }

    partial void OnFileLogLevelChanged(LogLevel value)
    {
        if (_isSyncing)
        {
            return;
        }

        _fileLoggerSettings.MinimumLevel = value;
        _ = _configService.UpdateAsync(c => c.FileLogLevel = value);

        if (LoggingEnabled)
        {
            _logger.LogInformation("File log level changed to {LogLevel}.", value);
        }
    }

    partial void OnLogActionMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasLogActionMessage));
    }

    partial void OnIsCheckingForUpdatesChanged(bool value)
    {
        OnPropertyChanged(nameof(CanCheckForUpdates));
        OnPropertyChanged(nameof(CanDownloadUpdate));
    }

    partial void OnIsDownloadingUpdateChanged(bool value)
    {
        OnPropertyChanged(nameof(CanCheckForUpdates));
        OnPropertyChanged(nameof(CanDownloadUpdate));
    }

    partial void OnDownloadProgressChanged(int value)
    {
        OnPropertyChanged(nameof(DownloadProgressText));
    }

    partial void OnUpdateStatusChanged(UpdateCheckStatus? value)
    {
        OnPropertyChanged(nameof(HasAvailableUpdate));
        OnPropertyChanged(nameof(IsUpdateAvailable));
        OnPropertyChanged(nameof(IsReadyToRestart));
        OnPropertyChanged(nameof(CanDownloadUpdate));
    }

    partial void OnUpdateErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasUpdateError));
    }

    partial void OnReleaseNotesChanged(string? value)
    {
        OnPropertyChanged(nameof(HasReleaseNotes));
    }

    partial void OnLastCheckedTextChanged(string? value)
    {
        OnPropertyChanged(nameof(HasLastCheckedText));
    }

    partial void OnUserNameDisplayChanged(string value)
    {
        OnPropertyChanged(nameof(HasUserName));
    }

    partial void OnSendspinClientIdChanged(string value)
    {
        OnPropertyChanged(nameof(HasSendspinClientId));
    }

    partial void OnSendspinErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasSendspinError));
    }

    partial void OnSendspinPairingTokenChanged(string value)
    {
        OnPropertyChanged(nameof(HasSendspinPairingToken));
        OnPropertyChanged(nameof(NeedsSendspinPairing));
    }

    partial void OnPairingTokenCopiedChanged(bool value)
    {
        OnPropertyChanged(nameof(CopyTokenButtonText));
    }

    private CancellationTokenSource? _copiedResetCts;

    public void MarkPairingTokenCopied()
    {
        PairingTokenCopied = true;
        SendspinActionMessage = "Pairing token copied to clipboard. Paste it into Music Assistant to authorize this player.";

        var oldCts = Interlocked.Exchange(ref _copiedResetCts, new CancellationTokenSource());
        if (oldCts is not null)
        {
            try { oldCts.Cancel(); } catch (ObjectDisposedException) { }
            oldCts.Dispose();
        }

        var cts = _copiedResetCts;
        if (cts is not null)
        {
            _ = ResetCopiedIndicatorAsync(cts.Token);
        }
    }

    public Uri? GetMusicAssistantPlayersSettingsUri()
    {
        var serverUrl = _musicAssistantService?.CurrentServerUrl ?? _configService.Current.ServerUrl;
        if (string.IsNullOrWhiteSpace(serverUrl))
        {
            return null;
        }

        var trimmed = serverUrl.Trim().TrimEnd('/');
        var scheme = trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                     trimmed.StartsWith("wss://", StringComparison.OrdinalIgnoreCase)
            ? "https"
            : "http";

        var host = ImageUrlHelper.NormalizeHost(trimmed);
        if (string.IsNullOrWhiteSpace(host))
        {
            return null;
        }

        return Uri.TryCreate($"{scheme}://{host}/#/settings/players", UriKind.Absolute, out var uri)
            ? uri
            : null;
    }

    private async Task ResetCopiedIndicatorAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2.5), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        DispatchToUi(() => PairingTokenCopied = false);
    }

    partial void OnIsPairingSendspinChanged(bool value)
    {
        OnPropertyChanged(nameof(CanPairSendspin));
    }

    partial void OnSendspinActionMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasSendspinActionMessage));
    }

    private void OnSendspinStateChanged()
    {
        DispatchToUi(RefreshSendspinState);
    }

    public void RefreshSendspinState()
    {
        if (_sendspin is null || !_sendspin.IsSupported)
        {
            SendspinClientId = string.Empty;
            SendspinStatusText = "Unavailable on this platform";
            SendspinErrorMessage = null;
            SendspinPairingToken = string.Empty;
            return;
        }

        SendspinClientId = _sendspin.ClientId ?? string.Empty;
        SendspinStatusText = $"{_sendspin.ConnectionState} ({_sendspin.TrustLevel})";
        SendspinErrorMessage = _sendspin.LastError;

        OnPropertyChanged(nameof(IsSendspinPaired));
        OnPropertyChanged(nameof(NeedsSendspinPairing));
        SendspinStateChanged?.Invoke();

        _ = RefreshSendspinPairingTokenAsync();
    }

    private async Task RefreshSendspinPairingTokenAsync()
    {
        if (_sendspin is null || !_sendspin.IsSupported)
        {
            return;
        }

        try
        {
            var token = await _sendspin.GetPairingTokenAsync();
            DispatchToUi(() =>
            {
                if (!string.IsNullOrEmpty(token))
                {
                    SendspinPairingToken = token;
                }

                if (string.IsNullOrEmpty(SendspinClientId) && !string.IsNullOrEmpty(_sendspin.ClientId))
                {
                    SendspinClientId = _sendspin.ClientId;
                }

                OnPropertyChanged(nameof(IsSendspinPaired));
                OnPropertyChanged(nameof(NeedsSendspinPairing));
                SendspinStateChanged?.Invoke();
            });
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to refresh Sendspin pairing token.");
        }
    }

    [RelayCommand]
    private async Task PairSendspinAsync()
    {
        if (_sendspin is null || !_sendspin.IsSupported || IsPairingSendspin)
        {
            return;
        }

        var serverUrl = _musicAssistantService?.CurrentServerUrl ?? _configService.Current.ServerUrl;
        if (string.IsNullOrWhiteSpace(serverUrl))
        {
            SendspinActionMessage = "Sign in to a Music Assistant server before pairing.";
            return;
        }

        IsPairingSendspin = true;
        SendspinActionMessage = "Connecting and pairing local player...";
        try
        {
            if (_sendspin.IsConnected)
            {
                await _sendspin.DisconnectAsync();
            }

            await _sendspin.ConnectAsync(
                serverUrl,
                _musicAssistantService is not null
                    ? (token, ct) => _musicAssistantService.PairSendspinPlayerAsync(token, ct)
                    : null);

            RefreshSendspinState();
            SendspinActionMessage = _sendspin.IsConnected
                ? "Local Sendspin player connected and paired."
                : (_sendspin.LastError ?? "Pairing did not complete.");
        }
        catch (Exception ex)
        {
            RefreshSendspinState();
            SendspinActionMessage = $"Pairing failed: {ex.Message}";
        }
        finally
        {
            IsPairingSendspin = false;
        }
    }

    [RelayCommand]
    private async Task RotateSendspinTokenAsync()
    {
        if (_sendspin is null || !_sendspin.IsSupported)
        {
            return;
        }

        var token = await _sendspin.RotatePairingTokenAsync();
        if (!string.IsNullOrEmpty(token))
        {
            SendspinPairingToken = token;
            PairingTokenCopied = false;
            SendspinActionMessage = "Pairing token rotated. Copy the new token into Music Assistant.";
            SendspinStateChanged?.Invoke();
        }
        else
        {
            SendspinActionMessage = _sendspin.LastError ?? "Failed to rotate pairing token.";
        }
    }

    public void SyncFromConfig(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        _isSyncing = true;
        try
        {
            ThemeMode = config.ThemeMode;
            DynamicColorEnabled = config.DynamicColorEnabled;
            MinimizeToTray = config.MinimizeToTray;
            CloseToTray = config.CloseToTray;
            AlwaysOnTop = config.AlwaysOnTop;
            AutoCheckForUpdates = config.AutoCheckForUpdates;
            LoggingEnabled = config.LoggingEnabled;
            FileLogLevel = config.FileLogLevel;
            var sidebar = config.SidebarVisibility ?? new SidebarVisibilitySettings();
            ShowSidebarArtists = sidebar.ShowArtists;
            ShowSidebarAlbums = sidebar.ShowAlbums;
            ShowSidebarTracks = sidebar.ShowTracks;
            ShowSidebarPlaylists = sidebar.ShowPlaylists;
            ShowSidebarAudiobooks = sidebar.ShowAudiobooks;
            ShowSidebarPodcasts = sidebar.ShowPodcasts;
            ShowSidebarRadio = sidebar.ShowRadio;
            ShowSidebarGenres = sidebar.ShowGenres;
            _fileLoggerSettings.Apply(config);
        }
        finally
        {
            _isSyncing = false;
        }
    }

    public void UpdateConnectionInfo(string? serverUrl, string? userName)
    {
        ServerUrlDisplay = string.IsNullOrWhiteSpace(serverUrl) ? "Not connected" : serverUrl;
        UserNameDisplay = userName ?? string.Empty;
    }

    [RelayCommand]
    private void SelectSystemTheme() => ThemeMode = AppThemeMode.System;

    [RelayCommand]
    private void SelectLightTheme() => ThemeMode = AppThemeMode.Light;

    [RelayCommand]
    private void SelectDarkTheme() => ThemeMode = AppThemeMode.Dark;

    [RelayCommand]
    private Task CheckForUpdatesAsync() => RunCheckAsync(isSilent: false);

    public Task CheckForUpdatesSilentlyAsync()
    {
        if (!AutoCheckForUpdates || !IsUpdateSupported)
        {
            return Task.CompletedTask;
        }

        return RunCheckAsync(isSilent: true);
    }

    private async Task RunCheckAsync(bool isSilent)
    {
        if (IsCheckingForUpdates || IsDownloadingUpdate)
        {
            return;
        }

        if (!IsUpdateSupported)
        {
            if (!isSilent)
            {
                UpdateStatus = UpdateCheckStatus.Unsupported;
                UpdateErrorMessage = null;
                StatusSummary = "Automatic updates are not available on this platform.";
                UpdateStateChanged?.Invoke();
            }
            return;
        }

        IsCheckingForUpdates = true;
        if (!isSilent)
        {
            UpdateErrorMessage = null;
            StatusSummary = "Checking GitHub Releases for updates...";
        }

        try
        {
            var result = await _updateService.CheckForUpdatesAsync();
            UpdateStatus = result.Status;
            AvailableVersion = result.AvailableVersion;
            ReleaseNotes = result.ReleaseNotes;
            LastCheckedText = $"Last checked {DateTime.Now:t}";

            switch (result.Status)
            {
                case UpdateCheckStatus.UpToDate:
                    UpdateErrorMessage = null;
                    StatusSummary = $"You're up to date (v{CurrentVersion}).";
                    break;

                case UpdateCheckStatus.UpdateAvailable:
                    UpdateErrorMessage = null;
                    StatusSummary = string.IsNullOrWhiteSpace(result.AvailableVersion)
                        ? "A new update is available."
                        : $"Version {result.AvailableVersion} is available.";
                    break;

                case UpdateCheckStatus.ReadyToRestart:
                    UpdateErrorMessage = null;
                    StatusSummary = string.IsNullOrWhiteSpace(result.AvailableVersion)
                        ? "An update is ready to install. Restart to apply."
                        : $"Version {result.AvailableVersion} is downloaded and ready to install.";
                    break;

                case UpdateCheckStatus.NotInstalled:
                    UpdateErrorMessage = null;
                    StatusSummary = "Running an unpacked build — install via the Velopack setup to enable updates.";
                    break;

                case UpdateCheckStatus.Unsupported:
                    UpdateErrorMessage = null;
                    StatusSummary = "Automatic updates are not available on this platform.";
                    break;

                case UpdateCheckStatus.Error:
                    if (isSilent)
                    {
                        UpdateErrorMessage = null;
                        StatusSummary = "Unable to check for updates automatically right now.";
                    }
                    else
                    {
                        UpdateErrorMessage = string.IsNullOrWhiteSpace(result.ErrorMessage)
                            ? "Could not check for updates."
                            : result.ErrorMessage;
                        StatusSummary = "Update check failed.";
                    }
                    break;
            }

            UpdateStateChanged?.Invoke();
        }
        catch (Exception ex)
        {
            if (isSilent)
            {
                UpdateErrorMessage = null;
                StatusSummary = "Unable to check for updates automatically right now.";
            }
            else
            {
                UpdateStatus = UpdateCheckStatus.Error;
                UpdateErrorMessage = ex.Message;
                StatusSummary = "Update check failed.";
            }
            UpdateStateChanged?.Invoke();
        }
        finally
        {
            IsCheckingForUpdates = false;
        }
    }

    [RelayCommand]
    private async Task DownloadUpdateAsync()
    {
        if (!CanDownloadUpdate)
        {
            return;
        }

        IsDownloadingUpdate = true;
        DownloadProgress = 0;
        UpdateErrorMessage = null;
        StatusSummary = string.IsNullOrWhiteSpace(AvailableVersion)
            ? "Downloading update..."
            : $"Downloading version {AvailableVersion}...";

        try
        {
            var result = await _updateService.DownloadUpdateAsync(percent =>
            {
                DispatchToUi(() => DownloadProgress = Math.Clamp(percent, 0, 100));
            });

            UpdateStatus = result.Status;
            AvailableVersion = result.AvailableVersion ?? AvailableVersion;
            ReleaseNotes = result.ReleaseNotes ?? ReleaseNotes;

            switch (result.Status)
            {
                case UpdateCheckStatus.ReadyToRestart:
                    DownloadProgress = 100;
                    UpdateErrorMessage = null;
                    StatusSummary = string.IsNullOrWhiteSpace(AvailableVersion)
                        ? "Update downloaded and ready to install."
                        : $"Version {AvailableVersion} is downloaded and ready to install.";
                    break;

                case UpdateCheckStatus.UpToDate:
                    UpdateErrorMessage = null;
                    StatusSummary = $"You're up to date (v{CurrentVersion}).";
                    break;

                case UpdateCheckStatus.NotInstalled:
                    UpdateErrorMessage = null;
                    StatusSummary = "Running an unpacked build — install via the Velopack setup to enable updates.";
                    break;

                case UpdateCheckStatus.Error:
                    UpdateErrorMessage = string.IsNullOrWhiteSpace(result.ErrorMessage)
                        ? "Failed to download the update."
                        : result.ErrorMessage;
                    StatusSummary = "Update download failed.";
                    break;

                case UpdateCheckStatus.Unsupported:
                    UpdateErrorMessage = null;
                    StatusSummary = "Automatic updates are not available on this platform.";
                    break;
            }

            UpdateStateChanged?.Invoke();
        }
        catch (Exception ex)
        {
            UpdateStatus = UpdateCheckStatus.Error;
            UpdateErrorMessage = ex.Message;
            StatusSummary = "Update download failed.";
            UpdateStateChanged?.Invoke();
        }
        finally
        {
            IsDownloadingUpdate = false;
        }
    }

    [RelayCommand]
    private void RestartToApplyUpdate()
    {
        if (!IsReadyToRestart)
        {
            return;
        }

        _updateService.ApplyUpdatesAndRestart();
    }

    [RelayCommand]
    private void ShowLogFile()
    {
        if (_logFileLauncher.TryShowLogFile(LogFilePath, out var errorMessage))
        {
            LogActionMessage = null;
            return;
        }

        LogActionMessage = errorMessage ?? "Unable to open the log file.";
    }

    [RelayCommand]
    private void SignOut() => SignOutRequested?.Invoke();

    private string GetInitialStatusSummary()
    {
        if (!_updateService.IsSupported)
        {
            return "Automatic updates are not available on this platform.";
        }

        if (!_updateService.IsInstalled)
        {
            return "Running an unpacked build — install via the Velopack setup to enable updates.";
        }

        return $"Installed version {CurrentVersion}.";
    }

    private static void DispatchToUi(Action action) => UiThread.PostOrInvoke(action);

    public void Dispose()
    {
        var cts = Interlocked.Exchange(ref _copiedResetCts, null);
        if (cts is not null)
        {
            try { cts.Cancel(); } catch (ObjectDisposedException) { }
            cts.Dispose();
        }

        _sendspin?.StateChanged -= OnSendspinStateChanged;
    }
}
