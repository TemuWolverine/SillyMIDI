using global::Android.App;
using global::Android.Content.PM;
using Avalonia.Android;

namespace SillyMIDI.Android;

[Activity(
    Label = "SillyMIDI",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public sealed class MainActivity : AvaloniaMainActivity
{
}
