using SillyMIDI.Logging;

namespace SillyMIDI.Tests.Fakes;

internal sealed class FakeLogFileLauncher : ILogFileLauncher
{
    public bool IsSupported { get; set; } = true;
    public bool ShouldSucceed { get; set; } = true;
    public string? ErrorToReturn { get; set; }
    public string? LastShownPath { get; private set; }
    public int CallCount { get; private set; }

    public bool TryShowLogFile(string logFilePath, out string? errorMessage)
    {
        CallCount++;
        LastShownPath = logFilePath;
        if (ShouldSucceed)
        {
            errorMessage = null;
            return true;
        }

        errorMessage = ErrorToReturn ?? "Failed to open log file.";
        return false;
    }
}
