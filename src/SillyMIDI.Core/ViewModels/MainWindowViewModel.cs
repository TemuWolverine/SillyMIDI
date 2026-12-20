using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.Configuration;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Platform;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly AppConfigStore _configStore;
    private readonly IMusicAssistantService _service;
    private readonly ArtworkBytesService _artworkBytes;
    private readonly ThemeService _themeService;
    private readonly DynamicColorService _dynamicColor;
    private readonly IUpdateService _updateService;
    private readonly Stack<PageViewModelBase> _backStack = new();

    private AppConfig _config = new();
    private bool _updateBannerDismissed;
    private LibraryNavigationCallbacks? _navCallbacks;
    private HomeViewModel? _homeVm;
    private SearchViewModel? _searchVm;
    private ArtistsViewModel? _artistsVm;
    private AlbumsViewModel? _albumsVm;
    private TracksViewModel? _tracksVm;
    private PlaylistsViewModel? _playlistsVm;

    public MainWindowViewModel(
        AppConfigStore configStore,
        IMusicAssistantService service,
        ArtworkBytesService artworkBytes,
        ThemeService themeService,
        DynamicColorService dynamicColor,
        IUpdateService? updateService = null)
    {
        _configStore = configStore;
        _service = service;
        _artworkBytes = artworkBytes;
        _themeService = themeService;
        _dynamicColor = dynamicColor;
        _updateService = updateService ?? NullUpdateService.Instance;

        PlaybackBar = new PlaybackBarViewModel(
            service,
            artworkBytes,
            dynamicColor,
            () => DynamicColorEnabled,
            OnPlayerSelected);

        Login = new LoginViewModel(service, OnAuthenticated);

        Settings = new SettingsViewModel(
            _updateService,
            onThemeModeChanged: OnThemeModeChangedFromSettings,
            onDynamicColorChanged: OnDynamicColorChangedFromSettings,
            onAutoCheckForUpdatesChanged: OnAutoCheckForUpdatesChangedFromSettings,
            onSignOutRequested: SignOutAsync,
            onUpdateStateChanged: OnUpdateStateChanged);
    }

    public LoginViewModel Login { get; }
    public PlaybackBarViewModel PlaybackBar { get; }
    public SettingsViewModel Settings { get; }

    [ObservableProperty]
    private bool _isInitializing = true;

    [ObservableProperty]
    private bool _isAuthenticated;

    [ObservableProperty]
    private int _selectedNavIndex;

    [ObservableProperty]
    private bool _isSettingsSelected;

    [ObservableProperty]
    private PageViewModelBase? _currentPage;

    [ObservableProperty]
    private bool _canGoBack;

    [ObservableProperty]
    private AppThemeMode _themeMode = AppThemeMode.System;

    [ObservableProperty]
    private bool _dynamicColorEnabled = true;

    [ObservableProperty]
    private bool _hasAvailableUpdate;

    [ObservableProperty]
    private bool _isUpdateReadyToRestart;

    [ObservableProperty]
    private bool _showUpdateBanner;

    [ObservableProperty]
    private string _updateBannerText = string.Empty;

    partial void OnSelectedNavIndexChanged(int value)
    {
        if (!IsAuthenticated || value < 0)
        {
            return;
        }

        NavigateToIndex(value);
    }

    public async Task InitializeAsync()
    {
        IsInitializing = true;
        try
        {
            _config = await _configStore.LoadAsync();
            ThemeMode = _config.ThemeMode;
            DynamicColorEnabled = _config.DynamicColorEnabled;
            Settings.SyncFromConfig(_config);
            _themeService.ApplyTheme(ThemeMode);
            Login.ServerUrl = _config.ServerUrl ?? string.Empty;

            if (_config.AutoCheckForUpdates && _updateService.IsSupported)
            {
                _ = Settings.CheckForUpdatesSilentlyAsync();
            }

            if (!string.IsNullOrWhiteSpace(_config.ServerUrl) && !string.IsNullOrWhiteSpace(_config.AuthToken))
            {
                var auth = await _service.ConnectWithTokenAsync(_config.ServerUrl, _config.AuthToken);
                if (auth.Success)
                {
                    await EnterAuthenticatedShellAsync();
                    return;
                }

                Login.ErrorMessage = auth.ErrorMessage;
            }

            IsAuthenticated = false;
        }
        finally
        {
            IsInitializing = false;
        }
    }

    private void OnAuthenticated(string serverUrl, string token)
    {
        _config.ServerUrl = serverUrl;
        _config.AuthToken = token;
        _ = SaveConfigSafeAsync();
        _ = EnterAuthenticatedShellAsync();
    }

    private async Task EnterAuthenticatedShellAsync()
    {
        BuildLibraryViewModels();
        Settings.UpdateConnectionInfo(_config.ServerUrl, _service.CurrentUserName);
        IsAuthenticated = true;
        IsSettingsSelected = false;
        _backStack.Clear();
        CanGoBack = false;
        SelectedNavIndex = 0;
        NavigateToIndex(0);

        await PlaybackBar.LoadPlayersAsync(_config.LastSelectedPlayerId);
    }

    private void BuildLibraryViewModels()
    {
        _navCallbacks = new LibraryNavigationCallbacks
        {
            OpenArtist = artist => PushDetail(new ArtistDetailViewModel(artist, _service, _navCallbacks!)),
            OpenAlbum = album => PushDetail(new AlbumDetailViewModel(album, _service, _navCallbacks!)),
            OpenPlaylist = playlist => PushDetail(new PlaylistDetailViewModel(playlist, _service, _navCallbacks!)),
            PlayItem = (item, mode) => PlaybackBar.PlayItemAsync(item, mode),
            ToggleFavorite = async item =>
            {
                try
                {
                    await _service.ToggleFavoriteAsync(item);
                }
                catch (Exception ex)
                {
                    PlaybackBar.StatusError = ex.Message;
                }
            }
        };

        _homeVm = new HomeViewModel(_service, _navCallbacks);
        _searchVm = new SearchViewModel(_service, _navCallbacks);
        _artistsVm = new ArtistsViewModel(_service, _navCallbacks);
        _albumsVm = new AlbumsViewModel(_service, _navCallbacks);
        _tracksVm = new TracksViewModel(_service, _navCallbacks);
        _playlistsVm = new PlaylistsViewModel(_service, _navCallbacks);
    }

    private void NavigateToIndex(int index)
    {
        PageViewModelBase? target = index switch
        {
            0 => _homeVm,
            1 => _searchVm,
            2 => _artistsVm,
            3 => _albumsVm,
            4 => _tracksVm,
            5 => _playlistsVm,
            _ => _homeVm
        };

        if (target is null)
        {
            return;
        }

        IsSettingsSelected = false;
        _backStack.Clear();
        CanGoBack = false;
        CurrentPage = target;
        _ = target.InitializeAsync();
    }

    private void PushDetail(PageViewModelBase detailPage)
    {
        if (CurrentPage is not null)
        {
            _backStack.Push(CurrentPage);
        }

        CanGoBack = _backStack.Count > 0;
        CurrentPage = detailPage;
        _ = detailPage.InitializeAsync();
    }

    [RelayCommand]
    private void GoBack()
    {
        if (_backStack.Count == 0)
        {
            return;
        }

        CurrentPage = _backStack.Pop();
        CanGoBack = _backStack.Count > 0;
    }

    [RelayCommand]
    private void OpenSettings()
    {
        if (!IsAuthenticated)
        {
            return;
        }

        _backStack.Clear();
        CanGoBack = false;
        SelectedNavIndex = -1;
        IsSettingsSelected = true;
        ShowUpdateBanner = false;
        CurrentPage = Settings;
    }

    [RelayCommand]
    private void DismissUpdateBanner()
    {
        _updateBannerDismissed = true;
        ShowUpdateBanner = false;
    }

    private void OnThemeModeChangedFromSettings(AppThemeMode mode)
    {
        ThemeMode = mode;
        _themeService.ApplyTheme(mode);
        _config.ThemeMode = mode;
        _ = SaveConfigSafeAsync();
    }

    private async Task OnDynamicColorChangedFromSettings(bool enabled)
    {
        DynamicColorEnabled = enabled;
        _config.DynamicColorEnabled = enabled;
        _ = SaveConfigSafeAsync();
        await PlaybackBar.RefreshDynamicColorAsync();
    }

    private void OnAutoCheckForUpdatesChangedFromSettings(bool enabled)
    {
        _config.AutoCheckForUpdates = enabled;
        _ = SaveConfigSafeAsync();
    }

    private void OnUpdateStateChanged()
    {
        HasAvailableUpdate = Settings.HasAvailableUpdate;
        IsUpdateReadyToRestart = Settings.IsReadyToRestart;

        if (!Settings.HasAvailableUpdate)
        {
            UpdateBannerText = string.Empty;
            ShowUpdateBanner = false;
            return;
        }

        UpdateBannerText = Settings.IsReadyToRestart
            ? (string.IsNullOrWhiteSpace(Settings.AvailableVersion)
                ? "An update is ready to install."
                : $"Version {Settings.AvailableVersion} is ready to install.")
            : (string.IsNullOrWhiteSpace(Settings.AvailableVersion)
                ? "A new update is available."
                : $"Version {Settings.AvailableVersion} is available.");

        ShowUpdateBanner = !_updateBannerDismissed && CurrentPage != Settings;
    }

    [RelayCommand]
    private async Task SignOutAsync()
    {
        await _service.DisconnectAsync();
        _dynamicColor.Clear();
        _backStack.Clear();
        CanGoBack = false;
        IsSettingsSelected = false;
        CurrentPage = null;
        IsAuthenticated = false;
        Settings.UpdateConnectionInfo(null, null);

        _config.AuthToken = null;
        await SaveConfigSafeAsync();

        Login.ServerUrl = _config.ServerUrl ?? string.Empty;
        Login.ErrorMessage = null;
    }

    private void OnPlayerSelected(string? playerId)
    {
        if (_config.LastSelectedPlayerId == playerId)
        {
            return;
        }

        _config.LastSelectedPlayerId = playerId;
        _ = SaveConfigSafeAsync();
    }

    private async Task SaveConfigSafeAsync()
    {
        try
        {
            await _configStore.SaveAsync(_config);
        }
        catch
        {
            // Non-fatal; app remains usable.
        }
    }

    public void Dispose()
    {
        PlaybackBar.Dispose();
    }
}
