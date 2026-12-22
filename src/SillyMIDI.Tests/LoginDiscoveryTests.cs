using SillyMIDI.Services.Discovery;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class LoginDiscoveryTests
{
    private sealed class FakeMassServerDiscovery : IMassServerDiscovery
    {
        private readonly List<DiscoveredServer> _servers = [];

        public event EventHandler<DiscoveredServer>? ServerDiscovered;
        public event EventHandler<DiscoveredServer>? ServerLost;

        public IReadOnlyList<DiscoveredServer> DiscoveredServers => [.. _servers];
        public IReadOnlyList<DiscoveredServer> ServersToReturn { get; set; } = [];
        public bool StopCalled { get; private set; }

        public Task StartDiscoveryAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public void StopDiscovery()
        {
            StopCalled = true;
            _servers.Clear();
        }

        public Task<IReadOnlyList<DiscoveredServer>> ScanAsync(TimeSpan? scanTime = null, CancellationToken cancellationToken = default)
        {
            _servers.Clear();
            _servers.AddRange(ServersToReturn);
            return Task.FromResult<IReadOnlyList<DiscoveredServer>>([.. _servers]);
        }

        public void RaiseDiscovered(DiscoveredServer server)
        {
            _servers.Add(server);
            ServerDiscovered?.Invoke(this, server);
        }

        public void RaiseLost(DiscoveredServer server)
        {
            _servers.Remove(server);
            ServerLost?.Invoke(this, server);
        }
    }

    private static DiscoveredServer CreateServer(string address = "192.168.1.50", int port = 8095, string hostname = "mass.local", string? version = "2.5.0") => new()
    {
        Hostname = hostname,
        Address = address,
        Port = port,
        Version = version
    };

    [Fact]
    public async Task ScanForServers_PopulatesList_AndAutoFillsEmptyServerUrl()
    {
        var server = CreateServer();
        var discovery = new FakeMassServerDiscovery { ServersToReturn = [server] };
        var vm = new LoginViewModel(new FakeMusicAssistantService(), discovery);

        await vm.ScanForServersCommand.ExecuteAsync(null);

        Assert.True(vm.HasDiscoveredServers);
        Assert.Single(vm.DiscoveredServers);
        Assert.Equal("192.168.1.50:8095", vm.ServerUrl);
        Assert.Null(vm.DiscoveryStatus);
    }

    [Fact]
    public async Task ScanForServers_DoesNotOverwriteExistingServerUrl()
    {
        var discovery = new FakeMassServerDiscovery { ServersToReturn = [CreateServer()] };
        var vm = new LoginViewModel(new FakeMusicAssistantService(), discovery)
        {
            ServerUrl = "10.0.0.5:8095"
        };

        await vm.ScanForServersCommand.ExecuteAsync(null);

        Assert.Equal("10.0.0.5:8095", vm.ServerUrl);
        Assert.Single(vm.DiscoveredServers);
    }

    [Fact]
    public void SelectServer_UpdatesServerUrl_AndClearsError()
    {
        var vm = new LoginViewModel(new FakeMusicAssistantService(), new FakeMassServerDiscovery())
        {
            ErrorMessage = "Previous error"
        };

        vm.SelectServerCommand.Execute(CreateServer("192.168.1.99", 8095));

        Assert.Equal("192.168.1.99:8095", vm.ServerUrl);
        Assert.Null(vm.ErrorMessage);
    }

    [Fact]
    public void ServerDiscoveredAndLostEvents_UpdateCollection()
    {
        var server = CreateServer();
        var discovery = new FakeMassServerDiscovery();
        var vm = new LoginViewModel(new FakeMusicAssistantService(), discovery);

        discovery.RaiseDiscovered(server);
        Assert.Single(vm.DiscoveredServers);
        Assert.Equal("192.168.1.50:8095", vm.ServerUrl);

        discovery.RaiseLost(server);
        Assert.Empty(vm.DiscoveredServers);
        Assert.False(vm.HasDiscoveredServers);
    }

    [Fact]
    public void DiscoveredServer_FormatsDisplayNames()
    {
        var server = CreateServer(hostname: "mass.local.", version: "2.5.0");
        Assert.Equal("mass.local", server.DisplayName);
        Assert.Equal("mass.local (v2.5.0)", server.FullDisplayName);
        Assert.Equal("192.168.1.50:8095", server.ConnectionUrl);
    }
}
