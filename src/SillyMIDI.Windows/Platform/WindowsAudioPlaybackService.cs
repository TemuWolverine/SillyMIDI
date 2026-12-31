using Microsoft.Extensions.Logging;
using Sendspin.SDK.Audio;
using SillyMIDI.Platform;
using SillyMIDI.Playback;
using SillyMIDI.Windows.Playback;
using SoundFlow.Backends.MiniAudio;

namespace SillyMIDI.Windows.Platform;

public sealed class WindowsAudioPlaybackService : IAudioPlaybackService
{
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<WindowsAudioPlaybackService> _logger;

    public WindowsAudioPlaybackService(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
        _logger = loggerFactory.CreateLogger<WindowsAudioPlaybackService>();
    }

    public string BackendName => "SoundFlow (MiniAudio)";
    public bool IsSupported => true;
    public bool SupportsOutputDeviceSelection => true;

    public IReadOnlyList<AudioDeviceInfo> GetOutputDevices()
    {
        try
        {
            using var engine = new MiniAudioEngine();
            engine.UpdateAudioDevicesInfo();
            var list = new List<AudioDeviceInfo>(engine.PlaybackDevices.Length);
            foreach (var device in engine.PlaybackDevices)
            {
                if (!string.IsNullOrWhiteSpace(device.Name))
                {
                    list.Add(new AudioDeviceInfo
                    {
                        Id = device.Name,
                        Name = device.Name,
                        IsDefault = device.IsDefault
                    });
                }
            }

            return list;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to enumerate Windows audio output devices.");
            return [];
        }
    }

    public AudioDeviceCapabilities Capabilities { get; } = new()
    {
        NativeSampleRate = 48000,
        NativeBitDepth = 32,
        Channels = 2
    };

    public IAudioPlayer CreatePlayer() => new SoundflowPlayer(_loggerFactory);

    public ValueTask InitializeAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
