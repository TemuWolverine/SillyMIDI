using Microsoft.Extensions.Logging;
using Sendspin.SDK.Audio;
using SillyMIDI.Linux.Playback;
using SillyMIDI.Platform;
using SillyMIDI.Playback;

namespace SillyMIDI.Linux.Platform;

public sealed class LinuxAudioPlaybackService : IAudioPlaybackService
{
    private readonly ILoggerFactory _loggerFactory;

    public LinuxAudioPlaybackService(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
    }

    public string BackendName => "OpenAL (Silk.NET)";
    public bool IsSupported => true;
    public bool SupportsOutputDeviceSelection => true;

    public IReadOnlyList<AudioDeviceInfo> GetOutputDevices()
    {
        try
        {
            var probe = new OpenALAudioPlayer(_loggerFactory.CreateLogger<OpenALAudioPlayer>());
            try
            {
                return probe.GetDevices();
            }
            finally
            {
                _ = probe.DisposeAsync();
            }
        }
        catch
        {
            return [];
        }
    }

    public AudioDeviceCapabilities Capabilities { get; } = new()
    {
        NativeSampleRate = 48000,
        NativeBitDepth = 16,
        Channels = 2
    };

    public IAudioPlayer CreatePlayer() => new OpenALAudioPlayer(_loggerFactory.CreateLogger<OpenALAudioPlayer>());

    public ValueTask InitializeAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
