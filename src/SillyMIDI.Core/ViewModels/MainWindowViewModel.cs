using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Input;
using Avalonia;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SillyMIDI.Configuration;
using SillyMIDI.Extensions;
using SillyMIDI.Platform;
using SillyMIDI.Playback;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject, IQueueItemHost, IDisposable
{
    ICommand IQueueItemHost.PlayQueueItemCommand => NowPlaying.PlayQueueItemCommand;
    ICommand IQueueItemHost.RemoveQueueItemCommand => NowPlaying.RemoveQueueItemCommand;
    ICommand IQueueItemHost.MoveQueueItemUpCommand => NowPlaying.MoveQueueItemUpCommand;
    ICommand IQueueItemHost.MoveQueueItemDownCommand => NowPlaying.MoveQueueItemDownCommand;
    public const string DefaultWindowTitle = "SillyMIDI";

    private readonly IAppConfigService _configService;
    private readonly IMusicAssistantService _service;
    private readonly IThemeService _themeService;
    private readonly IDynamicColorService _dynamicColor;
    private readonly IUpdateService _updateService;
    private readonly INavigationService _navigation;
    private readonly ILibraryPageFactory _libraryPageFactory;
    private readonly ISendspinPlaybackService? _sendspin;
    private readonly ILogger<MainWindowViewModel> _logger;
    private readonly bool _ownsNowPlaying;

    private bool _updateBannerDismissed;
    private bool _sendspinBannerDismissed;
    private string? _dismissedRemotePlayerPromptForPlayerId;
    private PlayerItemViewModel? _observedLocalPlayer;
    private bool _syncingConfig;
    private HomeViewModel? _homeViewModel;
    private SearchViewModel? _searchViewModel;
    private ArtistsViewModel? _artistsViewModel;
    private AlbumsViewModel? _albumsViewModel;
    private TracksViewModel? _tracksViewModel;
    private PlaylistsViewModel? _playlistsViewModel;
    private AudiobooksViewModel? _audiobooksViewModel;
    private PodcastsViewModel? _podcastsViewModel;
    private RadioViewModel? _radioViewModel;
    private GenresViewModel? _genresViewModel;
    private LibraryHubViewModel? _libraryHubViewModel;
    private PlayersPageViewModel? _playersPageViewModel;

    public MainWindowViewModel(
        IAppConfigService configService,
        IMusicAssistantService service,
        IThemeService themeService,
        IDynamicColorService dynamicColor,
        IUpdateService updateService,
        INavigationService navigation,
        LoginViewModel login,
        PlaybackBarViewModel playbackBar,
        SettingsViewModel settings,
        ILibraryPageFactory libraryPageFactory,
        ILogger<MainWindowViewModel>? logger = null,
        IArtworkColorService? artworkColors = null,
        NowPlayingViewModel? nowPlaying = null,
        ISendspinPlaybackService? sendspin = null)
    {
        ArgumentNullException.ThrowIfNull(configService);
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(themeService);
        ArgumentNullException.ThrowIfNull(dynamicColor);
        ArgumentNullException.ThrowIfNull(updateService);
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(login);
        ArgumentNullException.ThrowIfNull(playbackBar);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(libraryPageFactory);

        _configService = configService;
        _service = service;
        _themeService = themeService;
        _dynamicColor = dynamicColor;
        _updateService = updateService;
        _navigation = navigation;
        _libraryPageFactory = libraryPageFactory;
        _sendspin = sendspin;
        _logger = logger ?? NullLogger<MainWindowViewModel>.Instance;

        Login = login;
        PlaybackBar = playbackBar;
        Settings = settings;
        ArtworkColors = artworkColors ?? playbackBar.ArtworkColors;
        if (nowPlaying is not null)
        {
            NowPlaying = nowPlaying;
            _ownsNowPlaying = false;
        }
        else
        {
            NowPlaying = new NowPlayingViewModel(service, playbackBar, navigation);
            _ownsNowPlaying = true;
        }

        Login.Authenticated += OnAuthenticated;
        Settings.SignOutRequested += OnSignOutRequested;
        Settings.UpdateStateChanged += OnUpdateStateChanged;
        Settings.SendspinStateChanged += OnSendspinStateChanged;
        PlaybackBar.NowPlayingRequested += OnNowPlayingRequested;
        PlaybackBar.QueueDrawerToggleRequested += OnQueueDrawerToggleRequested;
        PlaybackBar.PropertyChanged += OnPlaybackBarPropertyChanged;
        PlaybackBar.Players.CollectionChanged += OnPlayersCollectionChanged;
        _service.Reconnected += OnServiceReconnected;
        _navigation.StateChanged += OnNavigationStateChanged;
        _navigation.FavoriteChanged += OnFavoriteChanged;
        ArtworkColors.PropertyChanged += OnArtworkColorsPropertyChanged;
        _configService.ConfigChanged += OnConfigChanged;
        UpdateShowArtworkGradient();
        UpdateWindowTitle();
    }

    public LoginViewModel Login { get; }
    public PlaybackBarViewModel PlaybackBar { get; }
    public SettingsViewModel Settings { get; }
    public NowPlayingViewModel NowPlaying { get; }
    public IArtworkColorService ArtworkColors { get; }
    public INavigationService Navigation => _navigation;
    public IMusicAssistantService MusicAssistantService => _service;

    public event Action? SearchFocusRequested;
    public event Action? ExpandFromCompactRequested;

    [ObservableProperty]
    public partial MobileTab ActiveMobileTab { get; set; } = MobileTab.Home;

    public bool IsMobileHomeTab => ActiveMobileTab == MobileTab.Home;
    public bool IsMobileLibraryTab => ActiveMobileTab == MobileTab.Library;
    public bool IsMobileSearchTab => ActiveMobileTab == MobileTab.Search;
    public bool IsMobilePlayersTab => ActiveMobileTab == MobileTab.Players;
    public bool IsMobileSettingsTab => ActiveMobileTab == MobileTab.Settings;

    partial void OnActiveMobileTabChanged(MobileTab value)
    {
        OnPropertyChanged(nameof(IsMobileHomeTab));
        OnPropertyChanged(nameof(IsMobileLibraryTab));
        OnPropertyChanged(nameof(IsMobileSearchTab));
        OnPropertyChanged(nameof(IsMobilePlayersTab));
        OnPropertyChanged(nameof(IsMobileSettingsTab));
    }

    [ObservableProperty]
    public partial bool IsNarrowViewport { get; set; }

    [ObservableProperty]
    public partial bool IsUserCompactMode { get; set; }

    [ObservableProperty]
    public partial bool IsDesktopMiniPlayerActive { get; set; }

    public bool IsCompactShellActive => IsNarrowViewport || IsUserCompactMode;
    public bool ShowDesktopShellInMainView => IsAuthenticated && !IsDesktopMiniPlayerActive && !IsCompactShellActive;
    public bool ShowMobileShellInMainView => IsAuthenticated && !IsDesktopMiniPlayerActive && IsCompactShellActive;
    public bool ShowExpandFromCompactButton => IsDesktopMiniPlayerActive || (!IsNarrowViewport && IsUserCompactMode);

    partial void OnIsNarrowViewportChanged(bool value) => RaiseShellModePropertiesChanged();
    partial void OnIsUserCompactModeChanged(bool value) => RaiseShellModePropertiesChanged();
    partial void OnIsDesktopMiniPlayerActiveChanged(bool value) => RaiseShellModePropertiesChanged();

    private void RaiseShellModePropertiesChanged()
    {
        OnPropertyChanged(nameof(IsCompactShellActive));
        OnPropertyChanged(nameof(ShowDesktopShellInMainView));
        OnPropertyChanged(nameof(ShowMobileShellInMainView));
        OnPropertyChanged(nameof(ShowExpandFromCompactButton));
    }

    public void UpdateViewportWidth(double width)
    {
        if (double.IsNaN(width) || width <= 0)
        {
            return;
        }

        IsNarrowViewport = width < 600;
    }

    [RelayCommand]
    private void ExpandFromCompactMode()
    {
        if (IsDesktopMiniPlayerActive)
        {
            ExpandFromCompactRequested?.Invoke();
            return;
        }

        IsUserCompactMode = false;
    }

    [RelayCommand]
    private void SelectMobileTab(MobileTab tab)
    {
        if (!IsAuthenticated)
        {
            return;
        }

        ActiveMobileTab = tab;
        switch (tab)
        {
            case MobileTab.Home:
                NavigateToIndex(0);
                break;
            case MobileTab.Library:
                IsSettingsSelected = false;
                ActiveDestination = null;
                _navigation.NavigateTo(_libraryHubViewModel ??= new LibraryHubViewModel(d => NavigateToIndex((int)d)), initialize: false);
                break;
            case MobileTab.Search:
                NavigateToIndex(1);
                break;
            case MobileTab.Players:
                IsSettingsSelected = false;
                ActiveDestination = null;
                _navigation.NavigateTo(_playersPageViewModel ??= new PlayersPageViewModel(PlaybackBar), initialize: false);
                if (PlaybackBar.Players.Count == 0)
                {
                    _ = PlaybackBar.RefreshPlayersCommand.ExecuteAsync(null);
                }
                break;
            case MobileTab.Settings:
                OpenSettings();
                break;
        }
    }

    [ObservableProperty]
    public partial bool IsInitializing { get; set; } = true;

    [ObservableProperty]
    public partial bool IsAuthenticated { get; set; }

    [ObservableProperty]
    public partial bool IsSettingsSelected { get; set; }

    [ObservableProperty]
    public partial SidebarNavDestination? ActiveDestination { get; set; } = SidebarNavDestination.Home;

    public bool IsHomeSelected => !IsSettingsSelected && ActiveDestination == SidebarNavDestination.Home;
    public bool IsSearchSelected => !IsSettingsSelected && ActiveDestination == SidebarNavDestination.Search;
    public bool IsArtistsSelected => !IsSettingsSelected && ActiveDestination == SidebarNavDestination.Artists;
    public bool IsAlbumsSelected => !IsSettingsSelected && ActiveDestination == SidebarNavDestination.Albums;
    public bool IsTracksSelected => !IsSettingsSelected && ActiveDestination == SidebarNavDestination.Tracks;
    public bool IsPlaylistsSelected => !IsSettingsSelected && ActiveDestination == SidebarNavDestination.Playlists;
    public bool IsAudiobooksSelected => !IsSettingsSelected && ActiveDestination == SidebarNavDestination.Audiobooks;
    public bool IsPodcastsSelected => !IsSettingsSelected && ActiveDestination == SidebarNavDestination.Podcasts;
    public bool IsRadioSelected => !IsSettingsSelected && ActiveDestination == SidebarNavDestination.Radio;
    public bool IsGenresSelected => !IsSettingsSelected && ActiveDestination == SidebarNavDestination.Genres;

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

    partial void OnActiveDestinationChanged(SidebarNavDestination? value) => RaiseNavSelectionPropertiesChanged();
    partial void OnIsSettingsSelectedChanged(bool value) => RaiseNavSelectionPropertiesChanged();

    private void RaiseNavSelectionPropertiesChanged()
    {
        OnPropertyChanged(nameof(IsHomeSelected));
        OnPropertyChanged(nameof(IsSearchSelected));
        OnPropertyChanged(nameof(IsArtistsSelected));
        OnPropertyChanged(nameof(IsAlbumsSelected));
        OnPropertyChanged(nameof(IsTracksSelected));
        OnPropertyChanged(nameof(IsPlaylistsSelected));
        OnPropertyChanged(nameof(IsAudiobooksSelected));
        OnPropertyChanged(nameof(IsPodcastsSelected));
        OnPropertyChanged(nameof(IsRadioSelected));
        OnPropertyChanged(nameof(IsGenresSelected));
    }

    [ObservableProperty]
    public partial bool IsSidebarExpanded { get; set; }

    [ObservableProperty]
    public partial bool IsQueueDrawerOpen { get; set; }

    [ObservableProperty]
    public partial PageViewModelBase? CurrentPage { get; set; }

    [ObservableProperty]
    public partial bool CanGoBack { get; set; }

    [ObservableProperty]
    public partial bool CanGoForward { get; set; }

    public bool ShowNavigationBar => CanGoBack || CanGoForward;

    partial void OnCanGoBackChanged(bool value) => OnPropertyChanged(nameof(ShowNavigationBar));
    partial void OnCanGoForwardChanged(bool value) => OnPropertyChanged(nameof(ShowNavigationBar));

    [ObservableProperty]
    public partial bool HasAvailableUpdate { get; set; }

    [ObservableProperty]
    public partial bool IsUpdateReadyToRestart { get; set; }

    [ObservableProperty]
    public partial bool ShowUpdateBanner { get; set; }

    [ObservableProperty]
    public partial bool ShowSendspinPairingBanner { get; set; }

    [ObservableProperty]
    public partial bool ShowRemotePlayerPrompt { get; set; }

    [ObservableProperty]
    public partial bool CanJoinRemotePlayerGroup { get; set; }

    [ObservableProperty]
    public partial string RemotePlayerPromptText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string UpdateBannerText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ShowArtworkGradient { get; set; }

    [ObservableProperty]
    public partial string WindowTitle { get; set; } = DefaultWindowTitle;

    partial void OnIsAuthenticatedChanged(bool value)
    {
        UpdateWindowTitle();
        RaiseShellModePropertiesChanged();
        UpdateRemotePlayerPrompt();
    }

    partial void OnIsSidebarExpandedChanged(bool value)
    {
        if (!_syncingConfig)
        {
            _ = _configService.UpdateAsync(c => c.IsSidebarExpanded = value);
        }
    }

    [RelayCommand]
    private void ToggleSidebar() => IsSidebarExpanded = !IsSidebarExpanded;

    [RelayCommand]
    private void NavigateToDestination(SidebarNavDestination destination)
    {
        if (!IsAuthenticated)
        {
            return;
        }

        NavigateToIndex((int)destination);
    }

    public async Task InitializeAsync()
    {
        IsInitializing = true;
        try
        {
            var config = _configService.IsLoaded ? _configService.Current : await _configService.LoadAsync();
            Settings.SyncFromConfig(config);
            _themeService.ApplyTheme(config.ThemeMode);
            _syncingConfig = true;
            try
            {
                IsSidebarExpanded = config.IsSidebarExpanded;
                SyncSidebarVisibility(config);
            }
            finally
            {
                _syncingConfig = false;
            }
            UpdateShowArtworkGradient();
            Login.ServerUrl = config.ServerUrl ?? string.Empty;
            _logger.LogInformation("Loaded app configuration (theme: {ThemeMode}, autoUpdate: {AutoUpdate}, fileLogging: {LoggingEnabled}, logLevel: {LogLevel}).",
                config.ThemeMode, config.AutoCheckForUpdates, config.LoggingEnabled, config.FileLogLevel);

            if (config.AutoCheckForUpdates && _updateService.IsSupported)
            {
                _ = Settings.CheckForUpdatesSilentlyAsync();
            }

            if (!string.IsNullOrWhiteSpace(config.ServerUrl) && !string.IsNullOrWhiteSpace(config.AuthToken))
            {
                var auth = await _service.ConnectWithTokenAsync(config.ServerUrl, config.AuthToken);
                if (auth.Success)
                {
                    await EnterAuthenticatedShellAsync();
                    return;
                }

                _logger.LogWarning("Auto-reconnect failed for {ServerUrl}: {ErrorMessage}", config.ServerUrl, auth.ErrorMessage);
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
        _ = HandleAuthenticatedAsync(serverUrl, token);
    }

    private async Task HandleAuthenticatedAsync(string serverUrl, string token)
    {
        try
        {
            await _configService.UpdateAsync(c =>
            {
                c.ServerUrl = serverUrl;
                c.AuthToken = token;
            });
            await EnterAuthenticatedShellAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to enter authenticated shell after login.");
            Login.ErrorMessage = $"Could not finish sign-in: {ex.Message}";
            IsAuthenticated = false;
        }
    }

    private async Task EnterAuthenticatedShellAsync()
    {
        ResetLibraryViewModels();
        Settings.UpdateConnectionInfo(_configService.Current.ServerUrl, _service.CurrentUserName);
        IsSettingsSelected = false;
        ActiveDestination = SidebarNavDestination.Home;
        IsAuthenticated = true;
        NavigateToIndex(0);

        await PlaybackBar.LoadPlayersAsync(_configService.Current.LastSelectedPlayerId);

        var serverUrl = _service.CurrentServerUrl ?? _configService.Current.ServerUrl;
        if (_sendspin is { IsSupported: true } && !string.IsNullOrWhiteSpace(serverUrl))
        {
            _ = ConnectSendspinAsync(serverUrl);
        }
    }

    private async Task ConnectSendspinAsync(string serverUrl)
    {
        if (_sendspin is null)
        {
            return;
        }

        try
        {
            await _sendspin.ConnectAsync(serverUrl, (token, ct) => _service.PairSendspinPlayerAsync(token, ct));
            if (_sendspin.IsConnected && PlaybackBar.SelectedPlayer is null)
            {
                await UiThread.InvokeAsync(() => PlaybackBar.LoadPlayersAsync(_sendspin.ClientId));
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Sendspin auto-connect failed.");
        }
    }

    private void ResetLibraryViewModels()
    {
        _homeViewModel = null;
        _searchViewModel?.Dispose();
        _searchViewModel = null;
        _artistsViewModel = null;
        _albumsViewModel = null;
        _tracksViewModel = null;
        _playlistsViewModel = null;
        _audiobooksViewModel = null;
        _podcastsViewModel = null;
        _radioViewModel = null;
        _genresViewModel = null;
        _libraryHubViewModel = null;
        _playersPageViewModel = null;
    }

    private void NavigateToIndex(int index)
    {
        PageViewModelBase target = index switch
        {
            0 => _homeViewModel ??= _libraryPageFactory.CreateHome(),
            1 => _searchViewModel ??= _libraryPageFactory.CreateSearch(),
            2 => _artistsViewModel ??= _libraryPageFactory.CreateArtists(),
            3 => _albumsViewModel ??= _libraryPageFactory.CreateAlbums(),
            4 => _tracksViewModel ??= _libraryPageFactory.CreateTracks(),
            5 => _playlistsViewModel ??= _libraryPageFactory.CreatePlaylists(),
            6 => _audiobooksViewModel ??= _libraryPageFactory.CreateAudiobooks(),
            7 => _podcastsViewModel ??= _libraryPageFactory.CreatePodcasts(),
            8 => _radioViewModel ??= _libraryPageFactory.CreateRadio(),
            9 => _genresViewModel ??= _libraryPageFactory.CreateGenres(),
            _ => _homeViewModel ??= _libraryPageFactory.CreateHome()
        };

        IsSettingsSelected = false;
        ActiveDestination = (SidebarNavDestination)index;
        _navigation.NavigateTo(target);
    }

    [RelayCommand]
    private void GoBack() => _navigation.GoBack();

    [RelayCommand]
    private void GoForward() => _navigation.GoForward();

    [RelayCommand]
    private void OpenSearch()
    {
        if (!IsAuthenticated)
        {
            return;
        }

        NavigateToIndex(1);
        SearchFocusRequested?.Invoke();
    }

    [RelayCommand]
    private void ToggleNowPlayingLyrics()
    {
        if (!IsAuthenticated)
        {
            return;
        }

        if (ReferenceEquals(_navigation.CurrentPage, NowPlaying) && NowPlaying.ShowLyrics)
        {
            if (_navigation.CanGoBack)
            {
                _navigation.GoBack();
            }
            else
            {
                NowPlaying.ShowLyrics = false;
            }
            return;
        }

        NowPlaying.ShowLyrics = true;
        OnNowPlayingRequested();
    }

    public void AdjustVolume(double delta)
    {
        if (!IsAuthenticated || !PlaybackBar.HasSelectedPlayer)
        {
            return;
        }

        PlaybackBar.VolumeLevel = Math.Clamp(PlaybackBar.VolumeLevel + delta, 0, 100);
    }

    [RelayCommand]
    private void OpenSettings()
    {
        if (!IsAuthenticated)
        {
            return;
        }

        ActiveDestination = null;
        IsSettingsSelected = true;
        ShowUpdateBanner = false;
        ShowSendspinPairingBanner = false;
        ShowRemotePlayerPrompt = false;
        _navigation.NavigateTo(Settings, initialize: false);
        _ = Settings.InitializeAsync();
    }

    [RelayCommand]
    private void DismissUpdateBanner()
    {
        _updateBannerDismissed = true;
        ShowUpdateBanner = false;
    }

    [RelayCommand]
    private void DismissSendspinPairingBanner()
    {
        _sendspinBannerDismissed = true;
        ShowSendspinPairingBanner = false;
    }

    [RelayCommand]
    private void DismissRemotePlayerPrompt()
    {
        _dismissedRemotePlayerPromptForPlayerId = PlaybackBar.SelectedPlayer?.PlayerId;
        ShowRemotePlayerPrompt = false;
    }

    [RelayCommand]
    private async Task JoinRemotePlayerGroupAsync()
    {
        var localPlayer = FindLocalPlayer();
        if (localPlayer is null || !localPlayer.CanToggleGroupMembership || localPlayer.IsInCurrentGroup)
        {
            return;
        }

        await PlaybackBar.TogglePlayerGroupMembershipCommand.ExecuteAsync(localPlayer);
        UpdateRemotePlayerPrompt();
    }

    [RelayCommand]
    private async Task TransferQueueToThisDeviceAsync()
    {
        var localPlayer = FindLocalPlayer();
        var sourceQueueId = PlaybackBar.ActiveQueueId;
        if (localPlayer is null || string.IsNullOrEmpty(sourceQueueId) ||
            string.Equals(sourceQueueId, localPlayer.PlayerId, StringComparison.Ordinal))
        {
            return;
        }

        try
        {
            await _service.TransferQueueAsync(sourceQueueId, localPlayer.PlayerId);
            await PlaybackBar.SelectPlayerCommand.ExecuteAsync(localPlayer);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not transfer queue from {SourceQueueId} to {TargetPlayerId}.", sourceQueueId, localPlayer.PlayerId);
            PlaybackBar.StatusError = ex.Message;
        }
        finally
        {
            UpdateRemotePlayerPrompt();
        }
    }

    [RelayCommand]
    private void ToggleQueueDrawer()
    {
        if (!IsAuthenticated)
        {
            return;
        }

        IsQueueDrawerOpen = !IsQueueDrawerOpen;
        if (IsQueueDrawerOpen)
        {
            NowPlaying.EnsureQueueLoadedForDrawer();
        }
    }

    [RelayCommand]
    private void CloseQueueDrawer() => IsQueueDrawerOpen = false;

    private void OnQueueDrawerToggleRequested() => ToggleQueueDrawer();

    private void OnNowPlayingRequested()
    {
        if (!IsAuthenticated || _navigation.CurrentPage == NowPlaying)
        {
            return;
        }

        ActiveDestination = null;
        IsSettingsSelected = false;
        _navigation.Push(NowPlaying);
    }

    private void OnNavigationStateChanged()
    {
        CurrentPage = _navigation.CurrentPage;
        CanGoBack = _navigation.CanGoBack;
        CanGoForward = _navigation.CanGoForward;

        if (ReferenceEquals(CurrentPage, _homeViewModel))
            ActiveDestination = SidebarNavDestination.Home;
        else if (ReferenceEquals(CurrentPage, _searchViewModel))
            ActiveDestination = SidebarNavDestination.Search;
        else if (ReferenceEquals(CurrentPage, _artistsViewModel))
            ActiveDestination = SidebarNavDestination.Artists;
        else if (ReferenceEquals(CurrentPage, _albumsViewModel))
            ActiveDestination = SidebarNavDestination.Albums;
        else if (ReferenceEquals(CurrentPage, _tracksViewModel))
            ActiveDestination = SidebarNavDestination.Tracks;
        else if (ReferenceEquals(CurrentPage, _playlistsViewModel))
            ActiveDestination = SidebarNavDestination.Playlists;
        else if (ReferenceEquals(CurrentPage, _audiobooksViewModel))
            ActiveDestination = SidebarNavDestination.Audiobooks;
        else if (ReferenceEquals(CurrentPage, _podcastsViewModel))
            ActiveDestination = SidebarNavDestination.Podcasts;
        else if (ReferenceEquals(CurrentPage, _radioViewModel))
            ActiveDestination = SidebarNavDestination.Radio;
        else if (ReferenceEquals(CurrentPage, _genresViewModel))
            ActiveDestination = SidebarNavDestination.Genres;
        else if (ReferenceEquals(CurrentPage, Settings) || ReferenceEquals(CurrentPage, NowPlaying))
            ActiveDestination = null;

        IsSettingsSelected = ReferenceEquals(CurrentPage, Settings);

        if (ReferenceEquals(CurrentPage, _homeViewModel))
            ActiveMobileTab = MobileTab.Home;
        else if (ReferenceEquals(CurrentPage, _searchViewModel))
            ActiveMobileTab = MobileTab.Search;
        else if (ReferenceEquals(CurrentPage, _libraryHubViewModel))
            ActiveMobileTab = MobileTab.Library;
        else if (ReferenceEquals(CurrentPage, _playersPageViewModel))
            ActiveMobileTab = MobileTab.Players;
        else if (ReferenceEquals(CurrentPage, Settings))
            ActiveMobileTab = MobileTab.Settings;
        UpdateSendspinPairingBanner();
        UpdateRemotePlayerPrompt();
    }

    private void OnFavoriteChanged(SillyMIDI.MusicAssistant.Models.MediaItemBase item)
    {
        PlaybackBar.SyncCurrentFavoriteFromItem(item);
    }

    private void OnServiceReconnected()
    {
        if (!IsAuthenticated)
        {
            return;
        }

        _ = HandleServiceReconnectedAsync();
    }

    private async Task HandleServiceReconnectedAsync()
    {
        try
        {
            _logger.LogInformation("Music Assistant reconnected; refreshing players.");
            var preferredId = PlaybackBar.SelectedPlayer?.PlayerId ?? _configService.Current.LastSelectedPlayerId;
            await PlaybackBar.LoadPlayersAsync(preferredId);

            var serverUrl = _service.CurrentServerUrl ?? _configService.Current.ServerUrl;
            if (_sendspin is { IsSupported: true, IsConnected: false } && !string.IsNullOrWhiteSpace(serverUrl))
            {
                await ConnectSendspinAsync(serverUrl);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to resync state after reconnect.");
        }
    }

    private void OnSignOutRequested() => _ = SignOutAsync();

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

    private void OnSendspinStateChanged()
    {
        UpdateSendspinPairingBanner();
        UpdateRemotePlayerPrompt();
    }

    private void UpdateSendspinPairingBanner()
    {
        ShowSendspinPairingBanner =
            IsAuthenticated &&
            !_sendspinBannerDismissed &&
            CurrentPage != Settings &&
            Settings.NeedsSendspinPairing;
    }

    private PlayerItemViewModel? FindLocalPlayer() =>
        _sendspin is null
            ? null
            : PlaybackBar.Players.FirstOrDefault(p => _sendspin.IsThisDevice(p.Model));

    private void SetObservedLocalPlayer(PlayerItemViewModel? localPlayer)
    {
        if (ReferenceEquals(_observedLocalPlayer, localPlayer))
        {
            return;
        }

        if (_observedLocalPlayer is not null)
        {
            _observedLocalPlayer.PropertyChanged -= OnObservedLocalPlayerPropertyChanged;
        }

        _observedLocalPlayer = localPlayer;
        if (_observedLocalPlayer is not null)
        {
            _observedLocalPlayer.PropertyChanged += OnObservedLocalPlayerPropertyChanged;
        }
    }

    private void OnObservedLocalPlayerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) ||
            e.PropertyName is nameof(PlayerItemViewModel.IsInCurrentGroup)
                or nameof(PlayerItemViewModel.CanToggleGroupMembership))
        {
            UpdateRemotePlayerPrompt();
        }
    }

    private void OnPlayersCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        UpdateRemotePlayerPrompt();

    private void UpdateRemotePlayerPrompt()
    {
        UiThread.PostOrInvoke(() =>
        {
            var localPlayer = FindLocalPlayer();
            SetObservedLocalPlayer(localPlayer);

            var selected = PlaybackBar.SelectedPlayer;
            if (!IsAuthenticated ||
                CurrentPage == Settings ||
                _sendspin is null ||
                selected is null ||
                localPlayer is null ||
                _sendspin.IsThisDevice(selected.Model))
            {
                if (selected is not null && _sendspin?.IsThisDevice(selected.Model) == true)
                {
                    _dismissedRemotePlayerPromptForPlayerId = null;
                }

                CanJoinRemotePlayerGroup = false;
                ShowRemotePlayerPrompt = false;
                RemotePlayerPromptText = string.Empty;
                return;
            }

            var hasQueueContent = PlaybackBar.ActiveQueue is { Items: > 0 } ||
                                  PlaybackBar.ActiveQueue?.CurrentItem is not null;
            if (localPlayer.IsInCurrentGroup ||
                !PlaybackBar.IsPlaying ||
                !hasQueueContent ||
                string.Equals(_dismissedRemotePlayerPromptForPlayerId, selected.PlayerId, StringComparison.Ordinal))
            {
                CanJoinRemotePlayerGroup = false;
                ShowRemotePlayerPrompt = false;
                return;
            }

            CanJoinRemotePlayerGroup = localPlayer.CanToggleGroupMembership;
            RemotePlayerPromptText = CanJoinRemotePlayerGroup
                ? $"Controlling {selected.DisplayName}. Join this group or transfer the queue to this device?"
                : $"Controlling {selected.DisplayName}. Transfer the queue to this device?";
            ShowRemotePlayerPrompt = true;
        });
    }

    [RelayCommand]
    private async Task SignOutAsync()
    {
        _logger.LogInformation("Signing out of Music Assistant.");
        if (_sendspin is not null)
        {
            try
            {
                await _sendspin.DisconnectAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Sendspin disconnect failed during sign-out.");
            }
        }

        try
        {
            await _service.DisconnectAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Music Assistant disconnect failed during sign-out.");
        }

        PlaybackBar.ResetForSignOut();
        NowPlaying.ResetForSignOut();
        ArtworkColors.Clear();
        _dynamicColor.Clear();
        _navigation.Clear();
        ResetLibraryViewModels();
        IsSettingsSelected = false;
        IsQueueDrawerOpen = false;
        _dismissedRemotePlayerPromptForPlayerId = null;
        SetObservedLocalPlayer(null);
        CanJoinRemotePlayerGroup = false;
        ShowRemotePlayerPrompt = false;
        RemotePlayerPromptText = string.Empty;
        IsAuthenticated = false;
        Settings.UpdateConnectionInfo(null, null);

        await _configService.UpdateAsync(c => c.AuthToken = null);

        Login.ServerUrl = _configService.Current.ServerUrl ?? string.Empty;
        Login.ErrorMessage = null;
    }

    private void OnArtworkColorsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(IArtworkColorService.HasColors))
        {
            UpdateShowArtworkGradient();
        }
    }

    private void OnConfigChanged(AppConfig config)
    {
        UpdateShowArtworkGradient();
        UiThread.PostOrInvoke(() => SyncSidebarVisibility(config));
    }

    private void SyncSidebarVisibility(AppConfig config)
    {
        var visibility = config.SidebarVisibility ?? new SidebarVisibilitySettings();
        ShowSidebarArtists = visibility.ShowArtists;
        ShowSidebarAlbums = visibility.ShowAlbums;
        ShowSidebarTracks = visibility.ShowTracks;
        ShowSidebarPlaylists = visibility.ShowPlaylists;
        ShowSidebarAudiobooks = visibility.ShowAudiobooks;
        ShowSidebarPodcasts = visibility.ShowPodcasts;
        ShowSidebarRadio = visibility.ShowRadio;
        ShowSidebarGenres = visibility.ShowGenres;
    }

    private void UpdateShowArtworkGradient() =>
        UiThread.PostOrInvoke(() =>
            ShowArtworkGradient = ArtworkColors.HasColors && _configService.Current.DynamicColorEnabled);

    private void OnPlaybackBarPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) ||
            e.PropertyName is nameof(PlaybackBarViewModel.IsPlaying)
                or nameof(PlaybackBarViewModel.HasSelectedPlayer)
                or nameof(PlaybackBarViewModel.CurrentTrackName)
                or nameof(PlaybackBarViewModel.CurrentArtistName))
        {
            UpdateWindowTitle();
        }

        if (string.IsNullOrEmpty(e.PropertyName) ||
            e.PropertyName is nameof(PlaybackBarViewModel.SelectedPlayer)
                or nameof(PlaybackBarViewModel.SelectedPlayerLabel)
                or nameof(PlaybackBarViewModel.HasSelectedPlayer)
                or nameof(PlaybackBarViewModel.IsGroupActive)
                or nameof(PlaybackBarViewModel.ActiveGroupMemberCount)
                or nameof(PlaybackBarViewModel.IsPlaying)
                or nameof(PlaybackBarViewModel.ActiveQueue))
        {
            UpdateRemotePlayerPrompt();
        }
    }

    private string ComputeWindowTitle()
    {
        if (!IsAuthenticated || !PlaybackBar.HasSelectedPlayer || !PlaybackBar.IsPlaying)
        {
            return DefaultWindowTitle;
        }

        var track = PlaybackBar.CurrentTrackName?.Trim();
        if (string.IsNullOrEmpty(track))
        {
            return DefaultWindowTitle;
        }

        var artist = PlaybackBar.CurrentArtistName?.Trim();
        return string.IsNullOrEmpty(artist) ? track : $"{track} - {artist}";
    }

    private void UpdateWindowTitle() =>
        UiThread.PostOrInvoke(() => WindowTitle = ComputeWindowTitle());

    public void Dispose()
    {
        Login.Authenticated -= OnAuthenticated;
        Settings.SignOutRequested -= OnSignOutRequested;
        Settings.UpdateStateChanged -= OnUpdateStateChanged;
        Settings.SendspinStateChanged -= OnSendspinStateChanged;
        PlaybackBar.NowPlayingRequested -= OnNowPlayingRequested;
        PlaybackBar.QueueDrawerToggleRequested -= OnQueueDrawerToggleRequested;
        PlaybackBar.PropertyChanged -= OnPlaybackBarPropertyChanged;
        PlaybackBar.Players.CollectionChanged -= OnPlayersCollectionChanged;
        SetObservedLocalPlayer(null);
        _service.Reconnected -= OnServiceReconnected;
        _navigation.StateChanged -= OnNavigationStateChanged;
        _navigation.FavoriteChanged -= OnFavoriteChanged;
        ArtworkColors.PropertyChanged -= OnArtworkColorsPropertyChanged;
        _configService.ConfigChanged -= OnConfigChanged;
        ResetLibraryViewModels();
        if (_ownsNowPlaying)
        {
            NowPlaying.Dispose();
        }
    }
}
