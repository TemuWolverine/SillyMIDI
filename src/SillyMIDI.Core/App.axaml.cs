using System.ComponentModel;
using AsyncImageLoader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SillyMIDI.Configuration;
using SillyMIDI.DependencyInjection;
using SillyMIDI.Platform;
using SillyMIDI.ViewModels;
using SillyMIDI.Views;

namespace SillyMIDI;

public sealed class App : Application
{
    private ServiceProvider? _serviceProvider;
    private MainWindowViewModel? _mainViewModel;
    private ISystemMediaIntegration? _systemMedia;
    private IAppConfigService? _appConfig;
    private TrayIcon? _trayIcon;
    private NativeMenuItem? _trayTrackItem;
    private MiniPlayerWindow? _miniPlayerWindow;
    private bool _isRestoringFromMiniPlayer;
    private int _osMediaUpdatePending;
    private ILogger<App>? _logger;

    public static Action<IServiceCollection>? ConfiguredHostServices { get; private set; }
    public static SingleInstanceGuard? ConfiguredSingleInstance { get; private set; }

    public static void ConfigureHostServices(Action<IServiceCollection> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        ConfiguredHostServices = configure;
    }

    public static void ConfigureSingleInstance(SingleInstanceGuard guard)
    {
        ArgumentNullException.ThrowIfNull(guard);
        ConfiguredSingleInstance = guard;
    }

    public static ServiceProvider BuildServiceProvider(Action<IServiceCollection>? configureHost = null)
    {
        var services = new ServiceCollection();
        configureHost?.Invoke(services);
        services.AddSillyMidiCore();

#if DEBUG
        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
#else
        return services.BuildServiceProvider();
#endif
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
#if DEBUG
        this.AttachDeveloperTools();
#endif
    
    }

    public override void OnFrameworkInitializationCompleted()
    {
        _serviceProvider = BuildServiceProvider(ConfiguredHostServices);
        _logger = _serviceProvider.GetRequiredService<ILogger<App>>();
        _logger.LogInformation("SillyMIDI starting up.");

        var imageLoader = _serviceProvider.GetRequiredService<IAsyncImageLoader>();
        var previousLoader = ImageLoader.AsyncImageLoader;
        ImageLoader.AsyncImageLoader = imageLoader;
        (previousLoader as IDisposable)?.Dispose();

        _mainViewModel = _serviceProvider.GetRequiredService<MainWindowViewModel>();
        _appConfig = _serviceProvider.GetRequiredService<IAppConfigService>();
        _systemMedia = _serviceProvider.GetRequiredService<ISystemMediaIntegration>();
        AttachSystemMediaBridge(_mainViewModel.PlaybackBar, _systemMedia);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var configService = _appConfig;
            configService.LoadSync();

            desktop.MainWindow = new MainWindow(configService)
            {
                DataContext = _mainViewModel,
                Topmost = configService.Current.AlwaysOnTop
            };
            desktop.ShutdownRequested += OnShutdownRequested;
            configService.ConfigChanged += OnDesktopConfigChanged;
            _mainViewModel.PlaybackBar.MiniPlayerRequested += OnMiniPlayerRequested;
            SetupDesktopTrayIcon(desktop, _mainViewModel.PlaybackBar);

            if (ConfiguredSingleInstance is { IsPrimaryInstance: true } guard)
            {
                guard.ActivationRequested += OnActivationRequested;
                guard.StartListening();
            }
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
        {
            _mainViewModel.PlaybackBar.MiniPlayerRequested += OnSingleViewMiniPlayerRequested;
            singleView.MainView = new MainView
            {
                DataContext = _mainViewModel
            };
        }

        _ = InitializeAppAsync();

        base.OnFrameworkInitializationCompleted();
    }

    private async Task InitializeAppAsync()
    {
        if (_serviceProvider is not null)
        {
            try
            {
                var audioPlayback = _serviceProvider.GetRequiredService<IAudioPlaybackService>();
                await audioPlayback.InitializeAsync();
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Platform audio playback initialization failed.");
                // Keep UI startup resilient when a platform audio backend is stubbed or unavailable.
            }
        }

        if (_mainViewModel is not null)
        {
            try
            {
                await _mainViewModel.InitializeAsync();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Main view model initialization failed.");
            }

            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime &&
                _appConfig?.Current.StartInMiniPlayer == true &&
                _mainViewModel.IsAuthenticated)
            {
                Dispatcher.UIThread.Post(ShowMiniPlayerWindow);
            }
        }
    }

    public void DisposeServices()
    {
        ConfiguredSingleInstance?.ActivationRequested -= OnActivationRequested;

        _logger?.LogInformation("SillyMIDI shutting down.");
        _logger = null;

        if (_mainViewModel is not null)
        {
            _mainViewModel.PlaybackBar.PropertyChanged -= OnPlaybackBarPropertyChangedForOs;
            _mainViewModel.PlaybackBar.MiniPlayerRequested -= OnMiniPlayerRequested;
            _mainViewModel.PlaybackBar.MiniPlayerRequested -= OnSingleViewMiniPlayerRequested;
            _mainViewModel.ExpandFromCompactRequested -= OnMiniPlayerRestoreRequested;
        }

        _appConfig?.ConfigChanged -= OnDesktopConfigChanged;

        if (_miniPlayerWindow is not null)
        {
            _miniPlayerWindow.Closed -= OnMiniPlayerClosed;
            _miniPlayerWindow.Close();
            _miniPlayerWindow = null;
        }

        if (_systemMedia is not null)
        {
            _systemMedia.PlayPauseRequested -= OnOsPlayPauseRequested;
            _systemMedia.PlayRequested -= OnOsPlayRequested;
            _systemMedia.PauseRequested -= OnOsPauseRequested;
            _systemMedia.StopRequested -= OnOsStopRequested;
            _systemMedia.NextRequested -= OnOsNextRequested;
            _systemMedia.PreviousRequested -= OnOsPreviousRequested;
            _systemMedia.SeekRequested -= OnOsSeekRequested;
            _systemMedia = null;
        }

        if (_trayIcon is not null)
        {
            _trayIcon.IsVisible = false;
            TrayIcon.SetIcons(this, []);
            _trayIcon.Dispose();
            _trayIcon = null;
        }

        _trayTrackItem = null;
        _appConfig = null;
        _mainViewModel = null;

        if (_serviceProvider is not null)
        {
            var provider = _serviceProvider;
            _serviceProvider = null;

            ImageLoader.AsyncImageLoader = null!;

            try
            {
                Task.Run(() => provider.DisposeAsync().AsTask()).Wait(TimeSpan.FromSeconds(2));
            }
            catch
            {
                // Ignore disposal errors during shutdown.
            }
        }
    }

    private void OnActivationRequested()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_miniPlayerWindow is { } miniWindow)
            {
                if (miniWindow.WindowState == WindowState.Minimized)
                {
                    miniWindow.WindowState = WindowState.Normal;
                }

                miniWindow.Show();
                miniWindow.Activate();

                if (OperatingSystem.IsWindows())
                {
                    var prev = miniWindow.Topmost;
                    miniWindow.Topmost = true;
                    miniWindow.Topmost = prev;
                }

                return;
            }

            if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } window })
            {
                return;
            }

            if (window.WindowState == WindowState.Minimized)
            {
                window.WindowState = WindowState.Normal;
            }

            window.Show();
            window.Activate();

            if (OperatingSystem.IsWindows())
            {
                var previousTopmost = window.Topmost;
                window.Topmost = true;
                window.Topmost = previousTopmost;
            }
        });
    }

    private void OnDesktopConfigChanged(AppConfig config)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: { } window })
            {
                window.Topmost = config.AlwaysOnTop;
            }

            if (_miniPlayerWindow is not null)
            {
                _miniPlayerWindow.Topmost = config.AlwaysOnTop;
            }
        });
    }

    private void OnSingleViewMiniPlayerRequested()
    {
        if (_mainViewModel is not null)
        {
            _mainViewModel.IsUserCompactMode = !_mainViewModel.IsUserCompactMode;
        }
    }

    private void OnMiniPlayerRequested()
    {
        _ = _appConfig?.UpdateAsync(c => c.StartInMiniPlayer = true);
        ShowMiniPlayerWindow();
    }

    private void ShowMiniPlayerWindow()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop || _mainViewModel is null)
        {
            return;
        }

        _mainViewModel.IsDesktopMiniPlayerActive = true;

        if (_miniPlayerWindow is null)
        {
            _miniPlayerWindow = new MiniPlayerWindow(_appConfig)
            {
                DataContext = _mainViewModel,
                Topmost = _appConfig?.Current.AlwaysOnTop ?? false
            };
            _mainViewModel.ExpandFromCompactRequested -= OnMiniPlayerRestoreRequested;
            _mainViewModel.ExpandFromCompactRequested += OnMiniPlayerRestoreRequested;
            _miniPlayerWindow.Closed += OnMiniPlayerClosed;
        }

        desktop.MainWindow?.Hide();
        _miniPlayerWindow.Show();
        _miniPlayerWindow.Activate();
    }

    private void OnMiniPlayerRestoreRequested()
    {
        _ = _appConfig?.UpdateAsync(c => c.StartInMiniPlayer = false);

        if (_mainViewModel is not null)
        {
            _mainViewModel.IsDesktopMiniPlayerActive = false;
        }

        if (_miniPlayerWindow is not null)
        {
            _isRestoringFromMiniPlayer = true;
            try
            {
                var win = _miniPlayerWindow;
                _miniPlayerWindow = null;
                win.Closed -= OnMiniPlayerClosed;
                win.Close();
            }
            finally
            {
                _isRestoringFromMiniPlayer = false;
            }
        }

        OnActivationRequested();
    }

    private void OnMiniPlayerClosed(object? sender, EventArgs e)
    {
        _miniPlayerWindow = null;
        if (_isRestoringFromMiniPlayer)
        {
            return;
        }

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (desktop.MainWindow is MainWindow mainWindow)
            {
                mainWindow.AllowClose = true;
            }

            desktop.Shutdown();
        }
    }

    private void OnShutdownRequested(object? sender, ShutdownRequestedEventArgs e)
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: MainWindow window })
        {
            window.AllowClose = true;
        }

        DisposeServices();
    }

    private void AttachSystemMediaBridge(PlaybackBarViewModel playbackBar, ISystemMediaIntegration media)
    {
        playbackBar.PropertyChanged += OnPlaybackBarPropertyChangedForOs;
        media.PlayPauseRequested += OnOsPlayPauseRequested;
        media.PlayRequested += OnOsPlayRequested;
        media.PauseRequested += OnOsPauseRequested;
        media.StopRequested += OnOsStopRequested;
        media.NextRequested += OnOsNextRequested;
        media.PreviousRequested += OnOsPreviousRequested;
        media.SeekRequested += OnOsSeekRequested;

        try
        {
            media.Initialize();
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "System media integration initialization failed.");
        }
    }

    private void OnPlaybackBarPropertyChangedForOs(object? sender, PropertyChangedEventArgs e)
    {
        if (_mainViewModel is null)
        {
            return;
        }

        if (e.PropertyName is not (
            nameof(PlaybackBarViewModel.TrackTitle)
            or nameof(PlaybackBarViewModel.TrackSubtitle)
            or nameof(PlaybackBarViewModel.CurrentTrackName)
            or nameof(PlaybackBarViewModel.CurrentArtistName)
            or nameof(PlaybackBarViewModel.ArtworkUrl)
            or nameof(PlaybackBarViewModel.IsPlaying)
            or nameof(PlaybackBarViewModel.DurationSeconds)
            or nameof(PlaybackBarViewModel.CanControlPlayback)))
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _osMediaUpdatePending, 1, 0) != 0)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            Interlocked.Exchange(ref _osMediaUpdatePending, 0);
            if (_mainViewModel is null)
            {
                return;
            }

            var pb = _mainViewModel.PlaybackBar;
            var title = pb.CurrentTrackName ?? pb.TrackTitle;
            var artist = pb.CurrentArtistName ?? string.Empty;
            var album = pb.ActiveQueue?.CurrentItem?.MediaItem?.Album?.Name ?? string.Empty;

            _systemMedia?.UpdateState(new MediaMetadataSnapshot(
                Title: title,
                Artist: artist,
                Album: album,
                ArtworkUrl: pb.ArtworkUrl,
                Duration: TimeSpan.FromSeconds(Math.Max(0, pb.DurationSeconds)),
                Position: TimeSpan.FromSeconds(Math.Max(0, pb.ElapsedSeconds)),
                IsPlaying: pb.IsPlaying,
                CanControlPlayback: pb.CanControlPlayback));

            if (_trayTrackItem is not null)
            {
                var label = string.IsNullOrWhiteSpace(artist) ? title : $"{title} — {artist}";
                _trayTrackItem.Header = label;
            }
        });
    }

    private void OnOsPlayPauseRequested() => Dispatcher.UIThread.Post(() =>
    {
        if (_mainViewModel is { } vm)
        {
            _ = vm.PlaybackBar.PlayPauseCommand.ExecuteAsync(null);
        }
    });

    private void OnOsPlayRequested() => Dispatcher.UIThread.Post(() =>
    {
        if (_mainViewModel is { PlaybackBar.IsPlaying: false } vm)
        {
            _ = vm.PlaybackBar.PlayPauseCommand.ExecuteAsync(null);
        }
    });

    private void OnOsPauseRequested() => Dispatcher.UIThread.Post(() =>
    {
        if (_mainViewModel is { PlaybackBar.IsPlaying: true } vm)
        {
            _ = vm.PlaybackBar.PlayPauseCommand.ExecuteAsync(null);
        }
    });

    private void OnOsStopRequested() => Dispatcher.UIThread.Post(() =>
    {
        if (_mainViewModel is { } vm)
        {
            _ = vm.PlaybackBar.StopCommand.ExecuteAsync(null);
        }
    });

    private void OnOsNextRequested() => Dispatcher.UIThread.Post(() =>
    {
        if (_mainViewModel is { } vm)
        {
            _ = vm.PlaybackBar.NextCommand.ExecuteAsync(null);
        }
    });

    private void OnOsPreviousRequested() => Dispatcher.UIThread.Post(() =>
    {
        if (_mainViewModel is { } vm)
        {
            _ = vm.PlaybackBar.PreviousCommand.ExecuteAsync(null);
        }
    });

    private void OnOsSeekRequested(TimeSpan position) => Dispatcher.UIThread.Post(() =>
    {
        if (_mainViewModel is { } vm)
        {
            _ = vm.PlaybackBar.CommitSeekAsync(position.TotalSeconds);
        }
    });

    private void SetupDesktopTrayIcon(IClassicDesktopStyleApplicationLifetime desktop, PlaybackBarViewModel playbackBar)
    {
        try
        {
            WindowIcon? icon = null;
            var iconUri = OperatingSystem.IsWindows()
                ? "avares://SillyMIDI.Core/Assets/logo.ico"
                : "avares://SillyMIDI.Core/Assets/logo-128.png";
            using (var stream = AssetLoader.Open(new Uri(iconUri)))
            {
                icon = new WindowIcon(stream);
            }

            _trayTrackItem = new NativeMenuItem("Nothing playing") { IsEnabled = false };

            var playPauseItem = new NativeMenuItem("Play / Pause");
            playPauseItem.Click += (_, _) => _ = playbackBar.PlayPauseCommand.ExecuteAsync(null);

            var nextItem = new NativeMenuItem("Next track");
            nextItem.Click += (_, _) => _ = playbackBar.NextCommand.ExecuteAsync(null);

            var prevItem = new NativeMenuItem("Previous track");
            prevItem.Click += (_, _) => _ = playbackBar.PreviousCommand.ExecuteAsync(null);

            var showHideItem = new NativeMenuItem("Show / Hide SillyMIDI");
            showHideItem.Click += (_, _) => ToggleMainWindowVisibility(desktop);

            var quitItem = new NativeMenuItem("Quit");
            quitItem.Click += (_, _) =>
            {
                if (desktop.MainWindow is MainWindow win)
                {
                    win.AllowClose = true;
                }
                desktop.Shutdown();
            };

            var menu = new NativeMenu();
            menu.Items.Add(_trayTrackItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(playPauseItem);
            menu.Items.Add(prevItem);
            menu.Items.Add(nextItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(showHideItem);
            menu.Items.Add(quitItem);

            _trayIcon = new TrayIcon
            {
                Icon = icon,
                ToolTipText = "SillyMIDI",
                Menu = menu,
                IsVisible = true
            };
            _trayIcon.Clicked += (_, _) => OnActivationRequested();
            TrayIcon.SetIcons(this, [_trayIcon]);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Could not initialize system tray icon.");
        }
    }

    private void ToggleMainWindowVisibility(IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (desktop.MainWindow is not { } window)
        {
            return;
        }

        if (window.IsVisible && window.WindowState != WindowState.Minimized)
        {
            window.Hide();
        }
        else
        {
            OnActivationRequested();
        }
    }
}
