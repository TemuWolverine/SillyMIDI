using AsyncImageLoader;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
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

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var configService = _serviceProvider.GetRequiredService<IAppConfigService>();
            configService.LoadSync();

            desktop.MainWindow = new MainWindow(configService)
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
        }
    }

    public void DisposeServices()
    {
        if (ConfiguredSingleInstance is not null)
        {
            ConfiguredSingleInstance.ActivationRequested -= OnActivationRequested;
        }

        _logger?.LogInformation("SillyMIDI shutting down.");
        _logger = null;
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
