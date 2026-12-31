using global::Android.App;
using global::Android.Content;
using global::Android.Graphics;
using global::Android.Media;
using global::Android.Media.Session;
using global::Android.OS;
using Microsoft.Extensions.Logging;
using SillyMIDI.Platform;

namespace SillyMIDI.Android.Platform;

/// <summary>
/// Native Android MediaSession + MediaStyle notification integration for
/// notification shade, lock-screen media card, and Bluetooth media controls.
/// </summary>
public sealed class AndroidMediaSessionService : ISystemMediaIntegration
{
    private const string ChannelId = "sillymidi_media_playback";
    private const string ChannelName = "Media playback";
    private const int NotificationId = 1001;

    private const string ActionPrevious = "com.sillymidi.app.action.MEDIA_PREVIOUS";
    private const string ActionPlayPause = "com.sillymidi.app.action.MEDIA_PLAY_PAUSE";
    private const string ActionNext = "com.sillymidi.app.action.MEDIA_NEXT";

    private readonly Context _context;
    private readonly ILogger<AndroidMediaSessionService> _logger;
    private readonly HttpClient _artworkClient = new() { Timeout = TimeSpan.FromSeconds(10) };

    private MediaSession? _session;
    private SessionCallback? _callback;
    private NotificationManager? _notificationManager;
    private MediaActionReceiver? _actionReceiver;

    private readonly Lock _stateLock = new();
    private MediaMetadataSnapshot? _lastSnapshot;
    private string? _cachedArtworkUrl;
    private Bitmap? _cachedArtworkBitmap;
    private int _artworkLoadVersion;
    private bool _disposed;

    public AndroidMediaSessionService(Context context, ILogger<AndroidMediaSessionService> logger)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(logger);
        _context = context;
        _logger = logger;
    }

    public bool IsSupported => true;

    public event Action? PlayPauseRequested;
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
            _notificationManager = _context.GetSystemService(Context.NotificationService) as NotificationManager;
            EnsureNotificationChannel();

            _session = new MediaSession(_context, "SillyMIDI");
            _callback = new SessionCallback(this);
            _session.SetCallback(_callback);
            _session.Active = true;

            _actionReceiver = new MediaActionReceiver(this);
            var filter = new IntentFilter();
            filter.AddAction(ActionPrevious);
            filter.AddAction(ActionPlayPause);
            filter.AddAction(ActionNext);
            if (OperatingSystem.IsAndroidVersionAtLeast(33))
            {
                _context.RegisterReceiver(_actionReceiver, filter, ReceiverFlags.NotExported);
            }
            else
            {
                _context.RegisterReceiver(_actionReceiver, filter);
            }

            _logger.LogInformation("Android MediaSession and media notification channel initialized.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to initialize Android MediaSession.");
        }
    }

    public void UpdateState(MediaMetadataSnapshot snapshot)
    {
        try
        {
            MediaSession? session = null;
            PreparedSessionUpdate? prepared = null;
            string? urlToLoad = null;
            lock (_stateLock)
            {
                if (_disposed || _session is null)
                {
                    return;
                }

                session = _session;
                _lastSnapshot = snapshot;
                Bitmap? artworkBitmap = null;
                var artworkUrl = snapshot.ArtworkUrl;
                if (!string.IsNullOrWhiteSpace(artworkUrl))
                {
                    if (string.Equals(artworkUrl, _cachedArtworkUrl, StringComparison.Ordinal))
                    {
                        artworkBitmap = _cachedArtworkBitmap;
                    }
                    else
                    {
                        urlToLoad = artworkUrl;
                    }
                }
                else if (_cachedArtworkUrl is not null)
                {
                    ClearCachedArtworkLocked();
                }

                prepared = PrepareSessionUpdate(session, snapshot, artworkBitmap);
            }

            if (prepared is not null && session is not null)
            {
                ApplyPreparedSessionUpdate(session, prepared);
            }

            if (urlToLoad is not null)
            {
                _ = LoadArtworkAsync(urlToLoad);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to update Android MediaSession state.");
        }
    }

    public void Clear()
    {
        Interlocked.Increment(ref _artworkLoadVersion);

        try
        {
            lock (_stateLock)
            {
                _lastSnapshot = null;
                ClearCachedArtworkLocked();

                if (_disposed)
                {
                    return;
                }

                if (_session is not null)
                {
                    _session.SetMetadata(null);
                    var state = new PlaybackState.Builder()
                        .SetState(PlaybackStateCode.None, 0, 0.0f)
                        ?.Build();
                    _session.SetPlaybackState(state);
                }

                AndroidPlaybackForegroundService.Stop(_context);
                _notificationManager?.Cancel(NotificationId);
            }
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
            Interlocked.Increment(ref _artworkLoadVersion);

            lock (_stateLock)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                _lastSnapshot = null;
                AndroidPlaybackForegroundService.Stop(_context);
                _notificationManager?.Cancel(NotificationId);

                if (_actionReceiver is not null)
                {
                    try
                    {
                        _context.UnregisterReceiver(_actionReceiver);
                    }
                    catch
                    {
                        // Receiver may already be unregistered.
                    }

                    _actionReceiver.Dispose();
                    _actionReceiver = null;
                }

                if (_session is not null)
                {
                    _session.Active = false;
                    _session.Release();
                    _session.Dispose();
                    _session = null;
                }

                _callback?.Dispose();
                _callback = null;

                ClearCachedArtworkLocked();
            }

            _artworkClient.Dispose();
        }
        catch
        {
            // Ignore disposal failures on shutdown.
        }
    }

    private void EnsureNotificationChannel()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26) || _notificationManager is null)
        {
            return;
        }

        var channel = new NotificationChannel(ChannelId, ChannelName, NotificationImportance.Low)
        {
            Description = "Controls for currently playing music",
            LockscreenVisibility = NotificationVisibility.Public
        };
        channel.SetShowBadge(false);
        channel.EnableVibration(false);
        channel.SetSound(null, null);
        _notificationManager.CreateNotificationChannel(channel);
    }

    private async Task LoadArtworkAsync(string artworkUrl)
    {
        var version = Interlocked.Increment(ref _artworkLoadVersion);
        try
        {
            var bytes = await _artworkClient.GetByteArrayAsync(artworkUrl).ConfigureAwait(false);
            if (version != Volatile.Read(ref _artworkLoadVersion))
            {
                return;
            }

            var bitmap = BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length);
            if (bitmap is null)
            {
                return;
            }

            if (version != Volatile.Read(ref _artworkLoadVersion))
            {
                bitmap.Dispose();
                return;
            }

            MediaSession? session = null;
            PreparedSessionUpdate? prepared = null;
            Bitmap? previous = null;
            lock (_stateLock)
            {
                if (_disposed || version != Volatile.Read(ref _artworkLoadVersion))
                {
                    bitmap.Dispose();
                    return;
                }

                previous = _cachedArtworkBitmap;
                _cachedArtworkUrl = artworkUrl;
                _cachedArtworkBitmap = bitmap;

                if (_session is not null &&
                    _lastSnapshot is { } current &&
                    string.Equals(current.ArtworkUrl, artworkUrl, StringComparison.Ordinal))
                {
                    session = _session;
                    prepared = PrepareSessionUpdate(session, current, bitmap);
                }
            }

            previous?.Dispose();

            if (prepared is not null && session is not null)
            {
                ApplyPreparedSessionUpdate(session, prepared);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to load album artwork for Android media notification.");
        }
    }

    private void ClearCachedArtworkLocked()
    {
        _cachedArtworkUrl = null;
        var previous = _cachedArtworkBitmap;
        _cachedArtworkBitmap = null;
        previous?.Dispose();
    }

    private sealed class PreparedSessionUpdate : IDisposable
    {
        public MediaMetadata? Metadata { get; init; }
        public PlaybackState? PlaybackState { get; init; }
        public Notification? Notification { get; set; }
        public bool IsPlaying { get; init; }

        public void Dispose()
        {
            Notification?.Dispose();
            PlaybackState?.Dispose();
            Metadata?.Dispose();
        }
    }

    private PreparedSessionUpdate PrepareSessionUpdate(MediaSession session, MediaMetadataSnapshot snapshot, Bitmap? artworkBitmap)
    {
        MediaMetadata? metadata = null;
        using (var metaBuilder = new MediaMetadata.Builder()
            .PutString(MediaMetadata.MetadataKeyTitle, snapshot.Title)
            ?.PutString(MediaMetadata.MetadataKeyArtist, snapshot.Artist)
            ?.PutString(MediaMetadata.MetadataKeyAlbum, snapshot.Album)
            ?.PutLong(MediaMetadata.MetadataKeyDuration, (long)Math.Max(0, snapshot.Duration.TotalMilliseconds)))
        {
            if (metaBuilder is not null)
            {
                if (artworkBitmap is not null && !artworkBitmap.IsRecycled)
                {
                    metaBuilder.PutBitmap(MediaMetadata.MetadataKeyAlbumArt, artworkBitmap);
                }

                metadata = metaBuilder.Build();
            }
        }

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

        PlaybackState? playbackState;
        using (var stateBuilder = new PlaybackState.Builder())
        {
            playbackState = stateBuilder
                .SetActions(actions)
                ?.SetState(state, (long)Math.Max(0, snapshot.Position.TotalMilliseconds), snapshot.IsPlaying ? 1.0f : 0.0f)
                ?.Build();
        }

        var notification = BuildMediaNotification(session, snapshot, artworkBitmap);
        return new PreparedSessionUpdate
        {
            Metadata = metadata,
            PlaybackState = playbackState,
            Notification = notification,
            IsPlaying = snapshot.IsPlaying
        };
    }

    private void ApplyPreparedSessionUpdate(MediaSession session, PreparedSessionUpdate prepared)
    {
        using (prepared)
        {
            session.SetMetadata(prepared.Metadata);
            session.SetPlaybackState(prepared.PlaybackState);

            if (prepared.Notification is not null && _notificationManager is not null)
            {
                if (OperatingSystem.IsAndroidVersionAtLeast(33) &&
                    _context.CheckSelfPermission(global::Android.Manifest.Permission.PostNotifications) != global::Android.Content.PM.Permission.Granted)
                {
                    return;
                }

                if (prepared.IsPlaying)
                {
                    // Hand ownership of the Notification to AndroidPlaybackForegroundService,
                    // which reads it later inside OnStartCommand.
                    var notification = prepared.Notification;
                    prepared.Notification = null;
                    AndroidPlaybackForegroundService.StartOrUpdate(_context, NotificationId, notification);
                }
                else
                {
                    AndroidPlaybackForegroundService.DetachAndRelease(_context);
                    _notificationManager.Notify(NotificationId, prepared.Notification);
                }
            }
        }
    }

    private Notification? BuildMediaNotification(MediaSession session, MediaMetadataSnapshot snapshot, Bitmap? artworkBitmap)
    {
        if (_notificationManager is null || string.IsNullOrWhiteSpace(snapshot.Title))
        {
            return null;
        }

        using var contentIntent = CreateLaunchPendingIntent();
        using var prevAction = BuildAction(global::Android.Resource.Drawable.IcMediaPrevious, "Previous", ActionPrevious, 1);
        var playPauseIcon = snapshot.IsPlaying
            ? global::Android.Resource.Drawable.IcMediaPause
            : global::Android.Resource.Drawable.IcMediaPlay;
        var playPauseLabel = snapshot.IsPlaying ? "Pause" : "Play";
        using var playPauseAction = BuildAction(playPauseIcon, playPauseLabel, ActionPlayPause, 2);
        using var nextAction = BuildAction(global::Android.Resource.Drawable.IcMediaNext, "Next", ActionNext, 3);

        using var style = new Notification.MediaStyle()
            .SetMediaSession(session.SessionToken)
            ?.SetShowActionsInCompactView(0, 1, 2);

#pragma warning disable CA1416, CA1422
        using var builder = OperatingSystem.IsAndroidVersionAtLeast(26)
            ? new Notification.Builder(_context, ChannelId)
            : new Notification.Builder(_context);
#pragma warning restore CA1416, CA1422

        builder
            .SetSmallIcon(playPauseIcon)
            ?.SetContentTitle(snapshot.Title)
            ?.SetContentText(snapshot.Artist)
            ?.SetSubText(snapshot.Album)
            ?.SetVisibility(NotificationVisibility.Public)
            ?.SetOngoing(snapshot.IsPlaying)
            ?.SetOnlyAlertOnce(true)
            ?.SetShowWhen(false);

        if (style is not null)
        {
            builder.SetStyle(style);
        }

        if (prevAction is not null)
        {
            builder.AddAction(prevAction);
        }

        if (playPauseAction is not null)
        {
            builder.AddAction(playPauseAction);
        }

        if (nextAction is not null)
        {
            builder.AddAction(nextAction);
        }

        if (contentIntent is not null)
        {
            builder.SetContentIntent(contentIntent);
        }

        if (artworkBitmap is not null && !artworkBitmap.IsRecycled)
        {
            builder.SetLargeIcon(artworkBitmap);
        }

        return builder.Build();
    }

    private PendingIntent? CreateLaunchPendingIntent()
    {
        using var launchIntent = _context.PackageManager?.GetLaunchIntentForPackage(_context.PackageName ?? string.Empty);
        if (launchIntent is null)
        {
            return null;
        }

        launchIntent.SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        var flags = PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable;
        return PendingIntent.GetActivity(_context, 0, launchIntent, flags);
    }

    private Notification.Action? BuildAction(int iconResId, string title, string action, int requestCode)
    {
        using var intent = new Intent(action);
        intent.SetPackage(_context.PackageName);
        var flags = PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable;
        using var pendingIntent = PendingIntent.GetBroadcast(_context, requestCode, intent, flags);
        using var actionBuilder = new Notification.Action.Builder(iconResId, title, pendingIntent);
        return actionBuilder.Build();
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

    private sealed class MediaActionReceiver : BroadcastReceiver
    {
        private readonly AndroidMediaSessionService _owner;

        public MediaActionReceiver(AndroidMediaSessionService owner)
        {
            _owner = owner;
        }

        public override void OnReceive(Context? context, Intent? intent)
        {
            switch (intent?.Action)
            {
                case ActionPrevious:
                    _owner.PreviousRequested?.Invoke();
                    break;
                case ActionPlayPause:
                    _owner.PlayPauseRequested?.Invoke();
                    break;
                case ActionNext:
                    _owner.NextRequested?.Invoke();
                    break;
            }
        }
    }
}
