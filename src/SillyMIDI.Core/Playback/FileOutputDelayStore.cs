using System.Globalization;
using Sendspin.SDK.Client;

namespace SillyMIDI.Playback;

/// <summary>
/// Persists the player's output delay calibration across restarts using invariant-culture text storage.
/// </summary>
public sealed class FileOutputDelayStore : IOutputDelayStore
{
    private readonly string _filePath;

    public FileOutputDelayStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = filePath;
    }

    public double? Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return null;
            }

            var text = File.ReadAllText(_filePath).Trim();
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                ? value
                : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Save(double outputDelayMs)
    {
        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = $"{_filePath}.{Guid.NewGuid():N}.tmp";
        File.WriteAllText(tempPath, outputDelayMs.ToString(CultureInfo.InvariantCulture));
        File.Move(tempPath, _filePath, overwrite: true);
    }
}
