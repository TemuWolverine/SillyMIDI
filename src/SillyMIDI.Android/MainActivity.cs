using global::Android.App;
using global::Android.Content.PM;
using global::Android.OS;
using Avalonia.Android;
using AndroidManifest = global::Android.Manifest;

namespace SillyMIDI.Android;

[Activity(
    Label = "SillyMIDI",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@mipmap/ic_launcher",
    RoundIcon = "@mipmap/ic_launcher_round",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public sealed class MainActivity : AvaloniaMainActivity
{
    private const int LocalNetworkPermissionRequestCode = 1001;
    private const int NotificationPermissionRequestCode = 1002;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        VolumeControlStream = global::Android.Media.Stream.Music;
        EnsureNotificationPermission();
        EnsureLocalNetworkPermission();
    }

    private void EnsureNotificationPermission()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            return;
        }

        if (CheckSelfPermission(AndroidManifest.Permission.PostNotifications) != Permission.Granted)
        {
            RequestPermissions([AndroidManifest.Permission.PostNotifications], NotificationPermissionRequestCode);
        }
    }

    private void EnsureLocalNetworkPermission()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(37))
        {
            return;
        }

        if (CheckSelfPermission(AndroidManifest.Permission.AccessLocalNetwork) != Permission.Granted)
        {
            RequestPermissions([AndroidManifest.Permission.AccessLocalNetwork], LocalNetworkPermissionRequestCode);
        }
    }

    protected override void OnDestroy()
    {
        if (IsFinishing && Avalonia.Application.Current is App app)
        {
            app.DisposeServices();
        }

        base.OnDestroy();
    }
}
