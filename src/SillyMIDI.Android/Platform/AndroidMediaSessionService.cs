using global::Android.Content;
using global::Android.Media;
using global::Android.Media.Session;
using Microsoft.Extensions.Logging;
using SillyMIDI.Platform;

namespace SillyMIDI.Android.Platform;

/// <summary>
/// Native Android MediaSession integration for lock-screen, notification shade, and Bluetooth media controls.
/// </summary>
public sealed class AndroidMediaSessionService : ISystemMediaIntegration
{
    private readonly Context _context;
    private readonly ILogger<AndroidMediaSessionService> _logger;
    private MediaSession? _session;
    private SessionCallback? _callback;

    public AndroidMediaSessionService(Context context, ILogger<AndroidMediaSessionService> logger)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(logger);
        _context = context;
        _logger = logger;
    }

    public bool IsSupported => true;

    public event Action? PlayPauseRequested { add { } remove { } }
    public event Action? PlayRequested;
    public event Action? PauseRequested;
    public event Action? StopRequested;
    public event Action? NextRequested;
    public event Action? PreviousRequested;
    public event Action<TimeSpan>? SeekRequested;

    public void Initialize()
    {
        if (_session is not null)
        {
            return;
        }

        try
        {
            _session = new MediaSession(_context, "SillyMIDI");
            _callback = new SessionCallback(this);
            _session.SetCallback(_callback);
            _session.Active = true;
            _logger.LogInformation("Android MediaSession initialized.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to initialize Android MediaSession.");
        }
    }

    public void UpdateState(MediaMetadataSnapshot snapshot)
    {
        if (_session is null)
        {
            return;
        }

        try
        {
            var metaBuilder = new MediaMetadata.Builder()
                .PutString(MediaMetadata.MetadataKeyTitle, snapshot.Title)
                .PutString(MediaMetadata.MetadataKeyArtist, snapshot.Artist)
                .PutString(MediaMetadata.MetadataKeyAlbum, snapshot.Album)
                .PutLong(MediaMetadata.MetadataKeyDuration, (long)Math.Max(0, snapshot.Duration.TotalMilliseconds));
            _session.SetMetadata(metaBuilder.Build());

            var state = snapshot.IsPlaying ? PlaybackStateCode.Playing : PlaybackStateCode.Paused;
            if (!snapshot.CanControlPlayback)
            {
                state = PlaybackStateCode.Stopped;
            }

            var actions = PlaybackState.ActionPlayPause
                          | PlaybackState.ActionPlay
                          | PlaybackState.ActionPause
                          | PlaybackState.ActionStop
                          | PlaybackState.ActionSkipToNext
                          | PlaybackState.ActionSkipToPrevious
                          | PlaybackState.ActionSeekTo;

            var stateBuilder = new PlaybackState.Builder()
                .SetActions(actions)
                .SetState(state, (long)Math.Max(0, snapshot.Position.TotalMilliseconds), snapshot.IsPlaying ? 1.0f : 0.0f);
            _session.SetPlaybackState(stateBuilder.Build());
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to update Android MediaSession state.");
        }
    }

    public void Clear()
    {
        if (_session is null)
        {
            return;
        }

        try
        {
            _session.SetMetadata(null);
            var stateBuilder = new PlaybackState.Builder()
                .SetState(PlaybackStateCode.None, 0, 0.0f);
            _session.SetPlaybackState(stateBuilder.Build());
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to clear Android MediaSession.");
        }
    }

    public void Dispose()
    {
        try
        {
            if (_session is not null)
            {
                _session.Active = false;
                _session.Release();
                _session.Dispose();
                _session = null;
            }

            _callback?.Dispose();
            _callback = null;
        }
        catch
        {
            // Ignore disposal failures on shutdown.
        }
    }

    private sealed class SessionCallback : MediaSession.Callback
    {
        private readonly AndroidMediaSessionService _owner;

        public SessionCallback(AndroidMediaSessionService owner)
        {
            _owner = owner;
        }

        public override void OnPlay() => _owner.PlayRequested?.Invoke();
        public override void OnPause() => _owner.PauseRequested?.Invoke();
        public override void OnStop() => _owner.StopRequested?.Invoke();
        public override void OnSkipToNext() => _owner.NextRequested?.Invoke();
        public override void OnSkipToPrevious() => _owner.PreviousRequested?.Invoke();
        public override void OnSeekTo(long pos) => _owner.SeekRequested?.Invoke(TimeSpan.FromMilliseconds(Math.Max(0, pos)));
    }
}
