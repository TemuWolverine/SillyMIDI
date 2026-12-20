using Avalonia;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SillyMIDI.Configuration;
using SillyMIDI.Logging;
using SillyMIDI.Platform;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class SettingsViewModel : PageViewModelBase
{
    private readonly IUpdateService _updateService;
    private readonly IAppConfigService _configService;
    private readonly IThemeService _themeService;
    private readonly FileLoggerSettings _fileLoggerSettings;
    private readonly ILogFileLauncher _logFileLauncher;
    private readonly ILogger<SettingsViewModel> _logger;

    private bool _isSyncing;

    public SettingsViewModel(
        IUpdateService updateService,
        IAppConfigService configService,
        IThemeService themeService,
        FileLoggerSettings fileLoggerSettings,
        ILogFileLauncher logFileLauncher,
        ILogger<SettingsViewModel>? logger = null)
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
        _logger = logger ?? NullLogger<SettingsViewModel>.Instance;

        Title = "Settings";
        _statusSummary = GetInitialStatusSummary();
    }

    public event Action? SignOutRequested;
    public event Action? UpdateStateChanged;

    public string CurrentVersion => _updateService.CurrentVersion;
    public string RepositoryUrl => _updateService.RepositoryUrl;
    public bool IsUpdateSupported => _updateService.IsSupported;
    public bool IsVelopackInstalled => _updateService.IsInstalled;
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
    private AppThemeMode _themeMode = AppThemeMode.System;

    public bool IsSystemTheme => ThemeMode == AppThemeMode.System;
    public bool IsLightTheme => ThemeMode == AppThemeMode.Light;
    public bool IsDarkTheme => ThemeMode == AppThemeMode.Dark;

    [ObservableProperty]
    private bool _dynamicColorEnabled = true;

    [ObservableProperty]
    private bool _autoCheckForUpdates = true;

    [ObservableProperty]
    private bool _loggingEnabled;

    [ObservableProperty]
    private LogLevel _fileLogLevel = LogLevel.Information;

    [ObservableProperty]
    private string? _logActionMessage;

    [ObservableProperty]
    private bool _isCheckingForUpdates;

    [ObservableProperty]
    private bool _isDownloadingUpdate;

    [ObservableProperty]
    private int _downloadProgress;

    [ObservableProperty]
    private UpdateCheckStatus? _updateStatus;

    [ObservableProperty]
    private string? _availableVersion;

    [ObservableProperty]
    private string? _releaseNotes;

    [ObservableProperty]
    private string? _updateErrorMessage;

    [ObservableProperty]
    private string? _lastCheckedText;

    [ObservableProperty]
    private string _statusSummary = string.Empty;

    [ObservableProperty]
    private string _serverUrlDisplay = "Not connected";

    [ObservableProperty]
    private string _userNameDisplay = string.Empty;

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

    public void SyncFromConfig(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        _isSyncing = true;
        try
        {
            ThemeMode = config.ThemeMode;
            DynamicColorEnabled = config.DynamicColorEnabled;
            AutoCheckForUpdates = config.AutoCheckForUpdates;
            LoggingEnabled = config.LoggingEnabled;
            FileLogLevel = config.FileLogLevel;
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

    private static void DispatchToUi(Action action)
    {
        if (Application.Current is null || Dispatcher.UIThread.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.UIThread.Post(action);
        }
    }
}
