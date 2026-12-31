using Sendspin.SDK.Audio;
using Sendspin.SDK.Client;
using Sendspin.SDK.Connection;
using SillyMIDI.MusicAssistant.Models;

namespace SillyMIDI.Playback;

public interface ISendspinPlaybackService : IDisposable, IAsyncDisposable
{
    bool IsSupported { get; }
    string BackendName { get; }
    string ClientName { get; }
    string? ClientId { get; }
    bool IsConnected { get; }
    ConnectionState ConnectionState { get; }
    SendspinTrustLevel TrustLevel { get; }
    AudioPlayerState PlayerState { get; }
    string? LastError { get; }
    bool SupportsOutputDeviceSelection => false;
    string? SelectedOutputDeviceId => null;

    event Action? StateChanged;
    event Action<string>? PairingCompleted;

    IReadOnlyList<AudioDeviceInfo> GetOutputDevices() => [];
    Task SetOutputDeviceAsync(string? deviceId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    string? GetPairingToken();
    string? RotatePairingToken();
    Task<string?> GetPairingTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult(GetPairingToken());
    Task<string?> RotatePairingTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult(RotatePairingToken());
    bool IsThisDevice(Player? player);
    Task ConnectAsync(
        string serverUrl,
        Func<string, CancellationToken, Task<bool>>? pairWithServerAsync = null,
        CancellationToken cancellationToken = default);
    Task DisconnectAsync();
}
