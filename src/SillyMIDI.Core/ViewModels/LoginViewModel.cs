using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.Extensions;
using SillyMIDI.Services;
using SillyMIDI.Services.Discovery;

namespace SillyMIDI.ViewModels;

public sealed partial class LoginViewModel : ObservableObject, IDisposable
{
    private readonly IMusicAssistantService _service;
    private readonly IMassServerDiscovery? _discovery;
    private bool _discoveryStarted;
    private bool _disposed;

    public LoginViewModel(IMusicAssistantService service, IMassServerDiscovery? discovery = null)
    {
        ArgumentNullException.ThrowIfNull(service);
        _service = service;
        _discovery = discovery;
        ServerUrl = string.Empty;

        if (_discovery is not null)
        {
            _discovery.ServerDiscovered += OnServerDiscovered;
            _discovery.ServerLost += OnServerLost;
        }
    }

    public event Action<string, string>? Authenticated;

    [ObservableProperty]
    public partial string ServerUrl { get; set; }

    [ObservableProperty]
    public partial string Username { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Password { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool IsScanning { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial string? DiscoveryStatus { get; set; }

    public BulkObservableCollection<DiscoveredServer> DiscoveredServers { get; } = [];

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasDiscoveredServers => DiscoveredServers.Count > 0;
    public bool HasDiscovery => _discovery is not null;
    public bool HasDiscoveryStatus => !string.IsNullOrWhiteSpace(DiscoveryStatus);

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasError));
    }

    partial void OnDiscoveryStatusChanged(string? value)
    {
        OnPropertyChanged(nameof(HasDiscoveryStatus));
    }

    public void StartDiscovery()
    {
        if (_discovery is null || _discoveryStarted)
        {
            return;
        }

        _discoveryStarted = true;
        _ = RunInitialScanAndStartAsync();
    }

    public void StopDiscovery()
    {
        if (_discovery is null || !_discoveryStarted)
        {
            return;
        }

        _discoveryStarted = false;
        _discovery.StopDiscovery();
        IsScanning = false;
    }

    private async Task RunInitialScanAndStartAsync()
    {
        await ScanForServersAsync();
        if (_discovery is not null && _discoveryStarted)
        {
            await _discovery.StartDiscoveryAsync();
        }
    }

    [RelayCommand]
    private async Task ScanForServersAsync()
    {
        if (_discovery is null || IsScanning)
        {
            return;
        }

        IsScanning = true;
        DiscoveryStatus = "Searching local network...";
        try
        {
            var servers = await _discovery.ScanAsync();
            UpdateServersList(servers);
            DiscoveryStatus = servers.Count == 0 ? "No servers found on the local network." : null;
        }
        catch
        {
            DiscoveryStatus = "Could not scan local network.";
        }
        finally
        {
            IsScanning = false;
        }
    }

    [RelayCommand]
    private void SelectServer(DiscoveredServer? server)
    {
        if (server is null)
        {
            return;
        }

        ServerUrl = server.ConnectionUrl;
        ErrorMessage = null;
    }

    [RelayCommand]
    private async Task SignInAsync()
    {
        if (IsBusy)
        {
            return;
        }

        ErrorMessage = null;
        if (string.IsNullOrWhiteSpace(ServerUrl))
        {
            ErrorMessage = "Enter your Music Assistant server address (for example 10.0.1.20:8095).";
            return;
        }

        if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrWhiteSpace(Password))
        {
            ErrorMessage = "Enter both your username and password.";
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _service.LoginWithCredentialsAsync(ServerUrl, Username, Password);
            if (!result.Success || string.IsNullOrWhiteSpace(result.Token))
            {
                ErrorMessage = result.ErrorMessage ?? "Sign-in failed.";
                return;
            }

            var server = _service.CurrentServerUrl ?? ImageUrlHelper.NormalizeHost(ServerUrl);
            Password = string.Empty;
            StopDiscovery();
            Authenticated?.Invoke(server, result.Token);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OnServerDiscovered(object? sender, DiscoveredServer server)
    {
        PostToUi(() =>
        {
            if (!DiscoveredServers.Any(s => s.Address == server.Address && s.Port == server.Port))
            {
                DiscoveredServers.Add(server);
                OnPropertyChanged(nameof(HasDiscoveredServers));
                DiscoveryStatus = null;

                if (string.IsNullOrWhiteSpace(ServerUrl))
                {
                    ServerUrl = server.ConnectionUrl;
                }
            }
        });
    }

    private void OnServerLost(object? sender, DiscoveredServer server)
    {
        PostToUi(() =>
        {
            var existing = DiscoveredServers.FirstOrDefault(s =>
                s.Address == server.Address && s.Port == server.Port);
            if (existing is not null)
            {
                DiscoveredServers.Remove(existing);
                OnPropertyChanged(nameof(HasDiscoveredServers));
            }
        });
    }

    private void UpdateServersList(IReadOnlyList<DiscoveredServer> servers)
    {
        DiscoveredServers.ReplaceAll(servers);
        OnPropertyChanged(nameof(HasDiscoveredServers));

        if (string.IsNullOrWhiteSpace(ServerUrl) && servers.Count > 0)
        {
            ServerUrl = servers[0].ConnectionUrl;
        }
    }

    private static void PostToUi(Action action) => UiThread.PostOrInvoke(action);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopDiscovery();
        if (_discovery is not null)
        {
            _discovery.ServerDiscovered -= OnServerDiscovered;
            _discovery.ServerLost -= OnServerLost;
        }
    }
}
