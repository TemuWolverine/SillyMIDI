using SillyMIDI.Platform;

namespace SillyMIDI.Android.Platform;

public sealed class AndroidPlatformPaths : IPlatformPaths
{
    private readonly global::Android.Content.Context _context;

    public AndroidPlatformPaths(global::Android.Content.Context context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context.ApplicationContext ?? context;
    }

    public string GetConfigDirectory() =>
        _context.FilesDir?.AbsolutePath
        ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    public string GetImageCacheDirectory() =>
        Path.Combine(_context.CacheDir?.AbsolutePath ?? GetConfigDirectory(), "Images");

    public string GetLogDirectory() =>
        Path.Combine(GetConfigDirectory(), "Logs");
}
