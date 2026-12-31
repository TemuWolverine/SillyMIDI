using System.Net;
using Microsoft.Extensions.Logging;
using Zeroconf;

namespace SillyMIDI.Services.Discovery;

/// <summary>
/// mDNS-based discovery service for Music Assistant servers.
/// Uses the _mass._tcp service type to find servers on the local network.
/// </summary>
public sealed class MassServerDiscovery(ILogger<MassServerDiscovery>? logger = null) : IMassServerDiscovery, IDisposable
{
    private const string ServiceType = "_mass._tcp.local.";
    private static readonly TimeSpan DefaultScanTime = TimeSpan.FromSeconds(5);

    private readonly ILogger<MassServerDiscovery>? _logger = logger;
    private readonly List<DiscoveredServer> _discoveredServers = [];
    private readonly Lock _lock = new();
    private CancellationTokenSource? _discoveryCts;
    private Task? _discoveryTask;
    private int _disposed;

    public event EventHandler<DiscoveredServer>? ServerDiscovered;
    public event EventHandler<DiscoveredServer>? ServerLost;

    public IReadOnlyList<DiscoveredServer> DiscoveredServers
    {
        get
        {
            lock (_lock)
            {
                return [.. _discoveredServers];
            }
        }
    }

    public Task StartDiscoveryAsync(CancellationToken cancellationToken = default)
    {
        CancellationToken token;
        CancellationTokenSource? oldCts;
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

            oldCts = _discoveryCts;
            _discoveryCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _discoveredServers.Clear();
            token = _discoveryCts.Token;
        }

        CancelAndDispose(oldCts);

        _logger?.LogInformation("Starting Music Assistant server discovery via mDNS");

        var task = ContinuousDiscoveryAsync(token);
        lock (_lock)
        {
            _discoveryTask = task;
        }
        return Task.CompletedTask;
    }

    private async Task ContinuousDiscoveryAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await ScanAsync(DefaultScanTime, ct).ConfigureAwait(false);
                await Task.Delay(TimeSpan.FromSeconds(30), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Error during mDNS discovery scan");
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    public void StopDiscovery()
    {
        CancellationTokenSource? cts;
        lock (_lock)
        {
            cts = _discoveryCts;
            _discoveryCts = null;
            _discoveredServers.Clear();
        }

        CancelAndDispose(cts);

        _logger?.LogInformation("Stopped Music Assistant server discovery");
    }

    private static void CancelAndDispose(CancellationTokenSource? cts)
    {
        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        cts.Dispose();
    }

    public async Task<IReadOnlyList<DiscoveredServer>> ScanAsync(TimeSpan? scanTime = null, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        var effectiveScanTime = scanTime ?? DefaultScanTime;
        _logger?.LogDebug("Scanning for Music Assistant servers for {ScanTime}", effectiveScanTime);

        try
        {
            var results = await ZeroconfResolver.ResolveAsync(
                ServiceType,
                effectiveScanTime,
                cancellationToken: cancellationToken).ConfigureAwait(false);

            var newServers = new List<DiscoveredServer>();

            foreach (var result in results)
            {
                foreach (var service in result.Services.Values)
                {
                    var server = CreateDiscoveredServer(result, service);
                    if (server is not null)
                    {
                        newServers.Add(server);
                    }
                }
            }

            UpdateDiscoveredServers(newServers);
            return DiscoveredServers;
        }
        catch (OperationCanceledException)
        {
            return DiscoveredServers;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to scan for Music Assistant servers");
            return DiscoveredServers;
        }
    }

    private DiscoveredServer? CreateDiscoveredServer(IZeroconfHost host, IService service)
    {
        try
        {
            var address = host.IPAddresses?.FirstOrDefault(ip => !ip.Contains(':'))
                          ?? host.IPAddresses?.FirstOrDefault();

            if (string.IsNullOrEmpty(address))
            {
                _logger?.LogDebug("No IP address found for host {Host}", host.DisplayName);
                return null;
            }

            string? serverId = null;
            string? version = null;
            string? baseUrl = null;
            var isHaAddon = false;

            foreach (var prop in service.Properties)
            {
                foreach (var kvp in prop)
                {
                    switch (kvp.Key.ToLowerInvariant())
                    {
                        case "server_id":
                            serverId = kvp.Value;
                            break;
                        case "server_version":
                            version = kvp.Value;
                            break;
                        case "base_url":
                            baseUrl = kvp.Value;
                            break;
                        case "homeassistant_addon":
                            isHaAddon = string.Equals(kvp.Value, "true", StringComparison.OrdinalIgnoreCase);
                            break;
                    }
                }
            }

            var hostname = "Music Assistant";

            if (!string.IsNullOrEmpty(baseUrl) && Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri))
            {
                hostname = IPAddress.TryParse(uri.Host, out _)
                    ? $"Music Assistant ({uri.Host})"
                    : uri.Host;
            }

            if (!string.IsNullOrEmpty(host.DisplayName) &&
                host.DisplayName.Contains('.') &&
                host.DisplayName != serverId)
            {
                hostname = host.DisplayName.TrimEnd('.');
            }

            var server = new DiscoveredServer
            {
                Hostname = hostname,
                Address = address,
                Port = service.Port,
                ServerId = serverId,
                Version = version,
                BaseUrl = baseUrl,
                IsHomeAssistantAddon = isHaAddon
            };

            _logger?.LogDebug(
                "Discovered Music Assistant server: {Server} at {Address}:{Port} (HA Addon: {IsHaAddon})",
                server.DisplayName,
                server.Address,
                server.Port,
                server.IsHomeAssistantAddon);

            return server;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to parse discovered service from host {Host}", host.DisplayName);
            return null;
        }
    }

    private void UpdateDiscoveredServers(List<DiscoveredServer> newServers)
    {
        List<DiscoveredServer>? added = null;
        List<DiscoveredServer>? lost = null;

        lock (_lock)
        {
            foreach (var server in newServers)
            {
                var exists = _discoveredServers.Any(s =>
                    s.Address == server.Address && s.Port == server.Port);

                if (!exists)
                {
                    _discoveredServers.Add(server);
                    added ??= [];
                    added.Add(server);
                    _logger?.LogInformation("New Music Assistant server discovered: {Server}", server.DisplayName);
                }
            }

            for (var i = _discoveredServers.Count - 1; i >= 0; i--)
            {
                var current = _discoveredServers[i];
                if (!newServers.Any(n => n.Address == current.Address && n.Port == current.Port))
                {
                    _discoveredServers.RemoveAt(i);
                    lost ??= [];
                    lost.Add(current);
                    _logger?.LogInformation("Music Assistant server lost: {Server}", current.DisplayName);
                }
            }
        }

        // Raise events outside the lock to prevent re-entrancy deadlocks.
        if (added is not null)
        {
            foreach (var server in added)
            {
                ServerDiscovered?.Invoke(this, server);
            }
        }

        if (lost is not null)
        {
            foreach (var server in lost)
            {
                ServerLost?.Invoke(this, server);
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        StopDiscovery();
        lock (_lock)
        {
            _discoveryTask = null;
        }
    }
}
