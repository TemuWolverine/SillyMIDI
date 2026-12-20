using AsyncImageLoader;
using AsyncImageLoader.Core.Caching;
using AsyncImageLoader.Core.Pipeline;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using SillyMIDI.Configuration;
using SillyMIDI.Platform;
using SillyMIDI.Services;
using SillyMIDI.ViewModels;
using SillyMIDI.Views;

namespace SillyMIDI;

public sealed class App : Application
{
    private MusicAssistantService? _musicAssistantService;
    private ArtworkBytesService? _artworkBytesService;
    private IDisposable? _imageLoaderPipeline;
    private MainWindowViewModel? _mainViewModel;

    public static PlatformServices? ConfiguredPlatformServices { get; private set; }
    public static SingleInstanceGuard? ConfiguredSingleInstance { get; private set; }
    public PlatformServices PlatformServices { get; private set; } = PlatformServices.CreateDefault();

    public static void ConfigurePlatformServices(PlatformServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        ConfiguredPlatformServices = services;
    }

    public static void ConfigureSingleInstance(SingleInstanceGuard guard)
    {
        ArgumentNullException.ThrowIfNull(guard);
        ConfiguredSingleInstance = guard;
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        PlatformServices = ConfiguredPlatformServices ?? PlatformServices.CreateDefault();

        var cacheDir = PlatformServices.Paths.GetImageCacheDirectory();
        var byteCache = new DiskImageByteCache(cacheDir);
        var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        var pipeline = ImageLoaderPipelineBuilder.RamCached(new MemoryImageCacheOptions
            {
                MaxItems = 200,
                SlidingExpiration = TimeSpan.FromMinutes(5),
                AbsoluteExpiration = TimeSpan.FromMinutes(20)
            })
            .UseByteCache(byteCache)
            .UseHttpClient(httpClient, disposeHttpClient: true)
            .Build();

        var previousLoader = ImageLoader.AsyncImageLoader;
        ImageLoader.AsyncImageLoader = pipeline;
        (previousLoader as IDisposable)?.Dispose();
        _imageLoaderPipeline = pipeline;

        var configPath = Path.Combine(PlatformServices.Paths.GetConfigDirectory(), "config.json");
        var configStore = new AppConfigStore(configPath);
        _musicAssistantService = new MusicAssistantService();
        _artworkBytesService = new ArtworkBytesService(byteCache);

        var themeService = new ThemeService();
        var dynamicColorService = new DynamicColorService();

        _mainViewModel = new MainWindowViewModel(
            configStore,
            _musicAssistantService,
            _artworkBytesService,
            themeService,
            dynamicColorService,
            PlatformServices.Updates);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = _mainViewModel
            };
            desktop.ShutdownRequested += OnShutdownRequested;

            if (ConfiguredSingleInstance is { IsPrimaryInstance: true } guard)
            {
                guard.ActivationRequested += OnActivationRequested;
                guard.StartListening();
            }
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
        {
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
        try
        {
            await PlatformServices.AudioPlayback.InitializeAsync();
        }
        catch
        {
            // Keep UI startup resilient when a platform audio backend is stubbed or unavailable.
        }

        if (_mainViewModel is not null)
        {
            await _mainViewModel.InitializeAsync();
        }
    }

    public void DisposeServices()
    {
        if (ConfiguredSingleInstance is not null)
        {
            ConfiguredSingleInstance.ActivationRequested -= OnActivationRequested;
        }

        _mainViewModel?.Dispose();
        _mainViewModel = null;

        _musicAssistantService?.Dispose();
        _musicAssistantService = null;

        _artworkBytesService?.Dispose();
        _artworkBytesService = null;

        _imageLoaderPipeline?.Dispose();
        _imageLoaderPipeline = null;

        try
        {
            PlatformServices.AudioPlayback.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        catch
        {
            // Ignore disposal errors during shutdown.
        }
    }

    private void OnActivationRequested()
    {
        Dispatcher.UIThread.Post(() =>
        {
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

    private void OnShutdownRequested(object? sender, ShutdownRequestedEventArgs e)
    {
        DisposeServices();
    }
}
