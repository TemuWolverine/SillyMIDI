using SillyMIDI.Platform;

namespace SillyMIDI.Android.Platform;

/// <summary>
/// Placeholder for a future Android audio playback backend (e.g., AudioTrack, Media3/ExoPlayer, or Oboe).
/// </summary>
public sealed class AndroidAudioPlaybackService : IAudioPlaybackService
{
    private readonly global::Android.Content.Context _context;

    public AndroidAudioPlaybackService(global::Android.Content.Context context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context.ApplicationContext ?? context;
    }

    public string BackendName => "Android (Unconfigured)";
    public bool IsSupported => false;

    public ValueTask InitializeAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
