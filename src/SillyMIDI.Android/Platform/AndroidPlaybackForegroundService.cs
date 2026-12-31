using global::Android.App;
using global::Android.Content;
using global::Android.Content.PM;
using global::Android.OS;

namespace SillyMIDI.Android.Platform;

/// <summary>
/// Foreground service (mediaPlayback) with a partial wake lock so playback survives
/// screen lock and backgrounding on Android.
/// </summary>
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeMediaPlayback)]
public sealed class AndroidPlaybackForegroundService : Service
{
    private const string ActionStartOrUpdate = "com.sillymidi.app.action.FG_START_OR_UPDATE";
    private const string ActionDetach = "com.sillymidi.app.action.FG_DETACH";
    private const string ActionStop = "com.sillymidi.app.action.FG_STOP";
    private const string ExtraNotificationId = "notification_id";
    private const long WakeLockTimeoutMs = 60L * 60L * 1000L; // 1 hour safety cap; refreshed on updates.

    private static readonly Lock StateLock = new();
    private static Notification? _pendingNotification;
    private static int _pendingNotificationId = 1001;
    private static bool _isRunning;

    private PowerManager.WakeLock? _wakeLock;

    public static void StartOrUpdate(Context context, int notificationId, Notification notification)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(notification);

        bool alreadyRunning;
        lock (StateLock)
        {
            _pendingNotificationId = notificationId;
            _pendingNotification = notification;
            alreadyRunning = _isRunning;
        }

        using var intent = new Intent(context, typeof(AndroidPlaybackForegroundService));
        intent.SetAction(ActionStartOrUpdate);
        intent.PutExtra(ExtraNotificationId, notificationId);

        try
        {
            if (!alreadyRunning && OperatingSystem.IsAndroidVersionAtLeast(26))
            {
                context.StartForegroundService(intent);
            }
            else
            {
                context.StartService(intent);
            }
        }
        catch (Java.Lang.IllegalStateException)
        {
            // Android 12+ throws ForegroundServiceStartNotAllowedException / BackgroundServiceStartNotAllowedException
            // when starting a service from the background.
            lock (StateLock)
            {
                _isRunning = false;
            }
        }
    }

    public static void DetachAndRelease(Context context)
    {
        ArgumentNullException.ThrowIfNull(context);

        lock (StateLock)
        {
            if (!_isRunning)
            {
                return;
            }
        }

        using var intent = new Intent(context, typeof(AndroidPlaybackForegroundService));
        intent.SetAction(ActionDetach);
        try
        {
            context.StartService(intent);
        }
        catch (Java.Lang.IllegalStateException)
        {
            lock (StateLock)
            {
                _isRunning = false;
            }
        }
    }

    public static void Stop(Context context)
    {
        ArgumentNullException.ThrowIfNull(context);

        lock (StateLock)
        {
            _pendingNotification = null;
            if (!_isRunning)
            {
                return;
            }
        }

        using var intent = new Intent(context, typeof(AndroidPlaybackForegroundService));
        intent.SetAction(ActionStop);
        try
        {
            context.StartService(intent);
        }
        catch (Java.Lang.IllegalStateException)
        {
            try
            {
                context.StopService(intent);
            }
            catch (Java.Lang.IllegalStateException)
            {
                // Ignore background stop restriction.
            }

            lock (StateLock)
            {
                _isRunning = false;
            }
        }
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        var action = intent?.Action;

        if (string.Equals(action, ActionStop, StringComparison.Ordinal))
        {
            ReleaseWakeLock();
            StopForegroundSafe(removeNotification: true);
            lock (StateLock)
            {
                _isRunning = false;
            }
            StopSelf();
            return StartCommandResult.NotSticky;
        }

        if (string.Equals(action, ActionDetach, StringComparison.Ordinal))
        {
            ReleaseWakeLock();
            StopForegroundSafe(removeNotification: false);
            lock (StateLock)
            {
                _isRunning = false;
            }
            StopSelf();
            return StartCommandResult.NotSticky;
        }

        Notification? notification;
        int notificationId;
        lock (StateLock)
        {
            notification = _pendingNotification;
            notificationId = intent?.GetIntExtra(ExtraNotificationId, _pendingNotificationId) ?? _pendingNotificationId;
        }

        if (notification is null)
        {
            ReleaseWakeLock();
            StopSelf();
            return StartCommandResult.NotSticky;
        }

        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(29))
            {
                StartForeground(notificationId, notification, ForegroundService.TypeMediaPlayback);
            }
            else
            {
                StartForeground(notificationId, notification);
            }

            lock (StateLock)
            {
                _isRunning = true;
            }

            AcquireWakeLock();
        }
        catch
        {
            ReleaseWakeLock();
            lock (StateLock)
            {
                _isRunning = false;
            }
            StopSelf();
            return StartCommandResult.NotSticky;
        }

        return StartCommandResult.Sticky;
    }

    public override void OnDestroy()
    {
        ReleaseWakeLock();
        lock (StateLock)
        {
            _isRunning = false;
        }

        base.OnDestroy();
    }

    private void AcquireWakeLock()
    {
        try
        {
            if (_wakeLock is null)
            {
                var powerManager = GetSystemService(PowerService) as PowerManager;
                _wakeLock = powerManager?.NewWakeLock(WakeLockFlags.Partial, "SillyMIDI:PlaybackWakeLock");
                if (_wakeLock is not null)
                {
                    _wakeLock.SetReferenceCounted(false);
                }
            }

            _wakeLock?.Acquire(WakeLockTimeoutMs);
        }
        catch
        {
            // Best-effort wake lock; do not crash playback service.
        }
    }

    private void ReleaseWakeLock()
    {
        try
        {
            if (_wakeLock is { IsHeld: true })
            {
                _wakeLock.Release();
            }
        }
        catch
        {
            // Best-effort release.
        }
    }

    private void StopForegroundSafe(bool removeNotification)
    {
        try
        {
#pragma warning disable CA1416, CA1422
            if (OperatingSystem.IsAndroidVersionAtLeast(24))
            {
                StopForeground(removeNotification ? StopForegroundFlags.Remove : StopForegroundFlags.Detach);
            }
            else
            {
                StopForeground(removeNotification);
            }
#pragma warning restore CA1416, CA1422
        }
        catch
        {
            // Best-effort teardown.
        }
    }
}
