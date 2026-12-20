using System.Diagnostics;

namespace SillyMIDI.Logging;

public sealed class LogFileLauncher : ILogFileLauncher
{
    public bool IsSupported =>
        OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();

    public bool TryShowLogFile(string logFilePath, out string? errorMessage)
    {
        if (!IsSupported)
        {
            errorMessage = "Opening the log file is not supported on this platform.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(logFilePath) || !File.Exists(logFilePath))
        {
            errorMessage = "No log file exists yet. Enable logging to generate one.";
            return false;
        }

        try
        {
            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{logFilePath}\"")
                {
                    UseShellExecute = true
                });
            }
            else if (OperatingSystem.IsMacOS())
            {
                Process.Start(new ProcessStartInfo("open", $"-R \"{logFilePath}\"")
                {
                    UseShellExecute = false
                });
            }
            else
            {
                var directory = Path.GetDirectoryName(logFilePath) ?? logFilePath;
                Process.Start(new ProcessStartInfo("xdg-open", directory)
                {
                    UseShellExecute = false
                });
            }

            errorMessage = null;
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            return false;
        }
    }
}
