namespace SillyMIDI.Logging;

public interface ILogFileLauncher
{
    bool IsSupported { get; }
    bool TryShowLogFile(string logFilePath, out string? errorMessage);
}
