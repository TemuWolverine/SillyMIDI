using Sendspin.SDK.Audio;
using Sendspin.SDK.Client;
using Sendspin.SDK.Connection;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.Playback;

namespace SillyMIDI.Tests.Fakes;

internal sealed class FakeSendspinPlaybackService : ISendspinPlaybackService
{
    public bool IsSupported { get; set; } = true;
    public string BackendName { get; set; } = "FakeSendspin";
    public string ClientName { get; set; } = "TEST (SillyMIDI)";
    public string? ClientId { get; set; } = "client-123";
    public bool IsConnected { get; set; }
    public ConnectionState ConnectionState { get; set; } = ConnectionState.Disconnected;
    public SendspinTrustLevel TrustLevel { get; set; } = SendspinTrustLevel.None;
    public AudioPlayerState PlayerState { get; set; } = AudioPlayerState.Stopped;
    public string? LastError { get; set; }
    public string? PairingToken { get; set; } = "initial-psk";
    public bool InvokePairingCallbackOnConnect { get; set; }
    public bool ConnectResult { get; set; } = true;

    public List<string> ConnectCalls { get; } = [];
    public int DisconnectCallCount { get; private set; }
    public int RotateTokenCallCount { get; private set; }

    public event Action? StateChanged;
    public event Action<string>? PairingCompleted;

    public string? GetPairingToken() => PairingToken;

    public string? RotatePairingToken()
    {
        RotateTokenCallCount++;
        PairingToken = $"rotated-psk-{RotateTokenCallCount}";
        StateChanged?.Invoke();
        return PairingToken;
    }

    public bool IsThisDevice(Player? player)
    {
        if (player is null) return false;
        return (!string.IsNullOrEmpty(ClientId) && string.Equals(player.PlayerId, ClientId, StringComparison.OrdinalIgnoreCase))
               || string.Equals(player.DisplayName, ClientName, StringComparison.OrdinalIgnoreCase)
               || string.Equals(player.Name, ClientName, StringComparison.OrdinalIgnoreCase);
    }

    public async Task ConnectAsync(
        string serverUrl,
        Func<string, CancellationToken, Task<bool>>? pairWithServerAsync = null,
        CancellationToken cancellationToken = default)
    {
        ConnectCalls.Add(serverUrl);
        if (InvokePairingCallbackOnConnect && pairWithServerAsync is not null && PairingToken is not null)
        {
            var paired = await pairWithServerAsync(PairingToken, cancellationToken);
            if (!paired)
            {
                LastError = "Pairing rejected.";
                StateChanged?.Invoke();
                return;
            }

            TrustLevel = SendspinTrustLevel.Paired;
            PairingCompleted?.Invoke("server-1");
        }

        if (ConnectResult)
        {
            IsConnected = true;
            ConnectionState = ConnectionState.Connected;
            LastError = null;
        }
        else
        {
            IsConnected = false;
            ConnectionState = ConnectionState.Disconnected;
            LastError ??= "Connect failed.";
        }

        StateChanged?.Invoke();
    }

    public Task DisconnectAsync()
    {
        DisconnectCallCount++;
        IsConnected = false;
        ConnectionState = ConnectionState.Disconnected;
        StateChanged?.Invoke();
        return Task.CompletedTask;
    }

    public void RaiseStateChanged() => StateChanged?.Invoke();

    public void Dispose() { }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
