using AsyncImageLoader;
using AsyncImageLoader.Core.Caching;
using AsyncImageLoader.Core.Pipeline;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using SillyMIDI.Configuration;
using SillyMIDI.Logging;
using SillyMIDI.Platform;
using SillyMIDI.Playback;
using SillyMIDI.Services;
using SillyMIDI.Services.Discovery;
using SillyMIDI.ViewModels;

namespace SillyMIDI.DependencyInjection;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSillyMidiCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Platform defaults (hosts register overrides before calling AddSillyMidiCore).
        services.TryAddSingleton<IPlatformPaths>(_ => new DefaultPlatformPaths());
        services.TryAddSingleton<IAudioPlaybackService>(_ => new NullAudioPlaybackService());
        services.TryAddSingleton<IUpdateService>(_ => NullUpdateService.Instance);
        services.TryAddSingleton<ISystemMediaIntegration>(_ => NullSystemMediaIntegration.Instance);

        // Logging (factory-level Trace allows dynamic runtime filtering via FileLoggerSettings).
        services.AddSingleton<FileLoggerSettings>(sp =>
            new FileLoggerSettings(Path.Combine(sp.GetRequiredService<IPlatformPaths>().GetLogDirectory(), "sillymidi.log")));

        services.AddSingleton<ILogFileLauncher>(_ => new LogFileLauncher());

        services.AddLogging(builder =>
        {
            builder.ClearProviders();
            builder.SetMinimumLevel(LogLevel.Trace);
        });

        services.AddSingleton<ILoggerProvider>(sp =>
            new FileLoggerProvider(sp.GetRequiredService<FileLoggerSettings>()));

        services.AddSingleton<ILogger>(sp =>
            sp.GetRequiredService<ILoggerFactory>().CreateLogger("SillyMIDI"));

        // Infrastructure singletons (explicit lambdas for NativeAOT safety).
        services.AddSingleton<BoundedDiskImageByteCache>(sp =>
        {
            var cacheDir = sp.GetRequiredService<IPlatformPaths>().GetImageCacheDirectory();
            return new BoundedDiskImageByteCache(new DiskImageByteCache(cacheDir), cacheDir);
        });
        services.AddSingleton<IImageByteCache>(sp => sp.GetRequiredService<BoundedDiskImageByteCache>());

        services.AddSingleton<CoalescingHttpImageTransport>(_ => new CoalescingHttpImageTransport());

        services.AddSingleton<IAsyncImageLoader>(sp =>
        {
            var byteCache = sp.GetRequiredService<IImageByteCache>();
            var transport = sp.GetRequiredService<CoalescingHttpImageTransport>();

            return ImageLoaderPipelineBuilder.RamCached(new MemoryImageCacheOptions
                {
                    MaxItems = 200,
                    SlidingExpiration = TimeSpan.FromMinutes(5),
                    AbsoluteExpiration = TimeSpan.FromMinutes(20)
                })
                .UseByteCache(byteCache)
                .UseTransport(transport)
                .UseDecoder(new CappedBitmapDecoder(maxDecodeWidth: 512))
                .Build();
        });

        services.AddSingleton<ArtworkBytesService>(sp =>
            new ArtworkBytesService(
                sp.GetRequiredService<IImageByteCache>(),
                sp.GetRequiredService<CoalescingHttpImageTransport>()));

        services.AddSingleton<AppConfigStore>(sp =>
            new AppConfigStore(Path.Combine(sp.GetRequiredService<IPlatformPaths>().GetConfigDirectory(), "config.json")));

        services.AddSingleton<IAppConfigService>(sp =>
            new AppConfigService(sp.GetRequiredService<AppConfigStore>()));

        services.AddSingleton<IMusicAssistantService>(sp =>
            new MusicAssistantService(
                sp.GetRequiredService<ILogger<MusicAssistantService>>(),
                sp.GetRequiredService<ILoggerFactory>()));
        services.AddSingleton<ISendspinPlaybackService>(sp =>
            new SendspinPlaybackService(
                sp.GetRequiredService<IAudioPlaybackService>(),
                sp.GetRequiredService<IPlatformPaths>(),
                sp.GetRequiredService<ILoggerFactory>()));
        services.AddSingleton<IThemeService>(_ => new ThemeService());
        services.AddSingleton<IArtworkColorService>(_ => new ArtworkColorService());
        services.AddSingleton<IDynamicColorService>(_ => new DynamicColorService());

        services.AddSingleton<IDetailViewModelFactory>(sp =>
            new DetailViewModelFactory(sp.GetRequiredService<IMusicAssistantService>()));

        services.AddSingleton<INavigationService>(sp =>
            new NavigationService(
                sp.GetRequiredService<IMusicAssistantService>(),
                sp.GetRequiredService<PlaybackBarViewModel>(),
                sp.GetRequiredService<IDetailViewModelFactory>()));

        services.AddSingleton<IMassServerDiscovery>(sp =>
            new MassServerDiscovery(sp.GetService<ILogger<MassServerDiscovery>>()));

        // Shell ViewModels (singletons).
        services.AddSingleton<LoginViewModel>(sp =>
            new LoginViewModel(
                sp.GetRequiredService<IMusicAssistantService>(),
                sp.GetRequiredService<IMassServerDiscovery>()));

        services.AddSingleton<PlaybackBarViewModel>(sp =>
            new PlaybackBarViewModel(
                sp.GetRequiredService<IMusicAssistantService>(),
                sp.GetRequiredService<ArtworkBytesService>(),
                sp.GetRequiredService<IDynamicColorService>(),
                sp.GetRequiredService<IAppConfigService>(),
                sp.GetRequiredService<ILogger<PlaybackBarViewModel>>(),
                sp.GetRequiredService<IArtworkColorService>()));

        services.AddSingleton<SettingsViewModel>(sp =>
            new SettingsViewModel(
                sp.GetRequiredService<IUpdateService>(),
                sp.GetRequiredService<IAppConfigService>(),
                sp.GetRequiredService<IThemeService>(),
                sp.GetRequiredService<FileLoggerSettings>(),
                sp.GetRequiredService<ILogFileLauncher>(),
                sp.GetRequiredService<ILogger<SettingsViewModel>>(),
                sp.GetRequiredService<ISendspinPlaybackService>(),
                sp.GetRequiredService<IMusicAssistantService>(),
                sp.GetRequiredService<BoundedDiskImageByteCache>()));

        services.AddSingleton<NowPlayingViewModel>(sp =>
            new NowPlayingViewModel(
                sp.GetRequiredService<IMusicAssistantService>(),
                sp.GetRequiredService<PlaybackBarViewModel>(),
                sp.GetRequiredService<INavigationService>(),
                sp.GetRequiredService<ILogger<NowPlayingViewModel>>()));

        services.AddSingleton<MainWindowViewModel>(sp =>
            new MainWindowViewModel(
                sp.GetRequiredService<IAppConfigService>(),
                sp.GetRequiredService<IMusicAssistantService>(),
                sp.GetRequiredService<IThemeService>(),
                sp.GetRequiredService<IDynamicColorService>(),
                sp.GetRequiredService<IUpdateService>(),
                sp.GetRequiredService<INavigationService>(),
                sp.GetRequiredService<LoginViewModel>(),
                sp.GetRequiredService<PlaybackBarViewModel>(),
                sp.GetRequiredService<SettingsViewModel>(),
                sp.GetRequiredService<ILibraryPageFactory>(),
                sp.GetRequiredService<ILogger<MainWindowViewModel>>(),
                sp.GetRequiredService<IArtworkColorService>(),
                sp.GetRequiredService<NowPlayingViewModel>(),
                sp.GetRequiredService<ISendspinPlaybackService>()));

        // Library page ViewModels (transient so each sign-in starts with fresh pages).
        services.AddTransient<HomeViewModel>(sp =>
            new HomeViewModel(sp.GetRequiredService<IMusicAssistantService>(), sp.GetRequiredService<INavigationService>()));
        services.AddTransient<SearchViewModel>(sp =>
            new SearchViewModel(
                sp.GetRequiredService<IMusicAssistantService>(),
                sp.GetRequiredService<INavigationService>(),
                sp.GetRequiredService<IAppConfigService>()));
        services.AddTransient<ArtistsViewModel>(sp =>
            new ArtistsViewModel(sp.GetRequiredService<IMusicAssistantService>(), sp.GetRequiredService<INavigationService>()));
        services.AddTransient<AlbumsViewModel>(sp =>
            new AlbumsViewModel(sp.GetRequiredService<IMusicAssistantService>(), sp.GetRequiredService<INavigationService>()));
        services.AddTransient<TracksViewModel>(sp =>
            new TracksViewModel(sp.GetRequiredService<IMusicAssistantService>(), sp.GetRequiredService<INavigationService>()));
        services.AddTransient<PlaylistsViewModel>(sp =>
            new PlaylistsViewModel(sp.GetRequiredService<IMusicAssistantService>(), sp.GetRequiredService<INavigationService>()));
        services.AddTransient<AudiobooksViewModel>(sp =>
            new AudiobooksViewModel(sp.GetRequiredService<IMusicAssistantService>(), sp.GetRequiredService<INavigationService>()));
        services.AddTransient<PodcastsViewModel>(sp =>
            new PodcastsViewModel(sp.GetRequiredService<IMusicAssistantService>(), sp.GetRequiredService<INavigationService>()));
        services.AddTransient<RadioViewModel>(sp =>
            new RadioViewModel(sp.GetRequiredService<IMusicAssistantService>(), sp.GetRequiredService<INavigationService>()));
        services.AddTransient<GenresViewModel>(sp =>
            new GenresViewModel(sp.GetRequiredService<IMusicAssistantService>(), sp.GetRequiredService<INavigationService>()));

        services.AddSingleton<Func<HomeViewModel>>(sp => () => sp.GetRequiredService<HomeViewModel>());
        services.AddSingleton<Func<SearchViewModel>>(sp => () => sp.GetRequiredService<SearchViewModel>());
        services.AddSingleton<Func<ArtistsViewModel>>(sp => () => sp.GetRequiredService<ArtistsViewModel>());
        services.AddSingleton<Func<AlbumsViewModel>>(sp => () => sp.GetRequiredService<AlbumsViewModel>());
        services.AddSingleton<Func<TracksViewModel>>(sp => () => sp.GetRequiredService<TracksViewModel>());
        services.AddSingleton<Func<PlaylistsViewModel>>(sp => () => sp.GetRequiredService<PlaylistsViewModel>());
        services.AddSingleton<Func<AudiobooksViewModel>>(sp => () => sp.GetRequiredService<AudiobooksViewModel>());
        services.AddSingleton<Func<PodcastsViewModel>>(sp => () => sp.GetRequiredService<PodcastsViewModel>());
        services.AddSingleton<Func<RadioViewModel>>(sp => () => sp.GetRequiredService<RadioViewModel>());
        services.AddSingleton<Func<GenresViewModel>>(sp => () => sp.GetRequiredService<GenresViewModel>());

        services.AddSingleton<ILibraryPageFactory>(sp =>
            new LibraryPageFactory(
                sp.GetRequiredService<Func<HomeViewModel>>(),
                sp.GetRequiredService<Func<SearchViewModel>>(),
                sp.GetRequiredService<Func<ArtistsViewModel>>(),
                sp.GetRequiredService<Func<AlbumsViewModel>>(),
                sp.GetRequiredService<Func<TracksViewModel>>(),
                sp.GetRequiredService<Func<PlaylistsViewModel>>(),
                sp.GetRequiredService<Func<AudiobooksViewModel>>(),
                sp.GetRequiredService<Func<PodcastsViewModel>>(),
                sp.GetRequiredService<Func<RadioViewModel>>(),
                sp.GetRequiredService<Func<GenresViewModel>>()));

        return services;
    }
}
