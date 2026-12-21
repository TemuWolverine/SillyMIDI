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
                var startInfo = new ProcessStartInfo("explorer.exe")
                {
                    UseShellExecute = true
                };
                startInfo.ArgumentList.Add($"/select,{logFilePath}");
                using var process = Process.Start(startInfo);
            }
            else if (OperatingSystem.IsMacOS())
            {
                var startInfo = new ProcessStartInfo("open")
                {
                    UseShellExecute = false
                };
                startInfo.ArgumentList.Add("-R");
                startInfo.ArgumentList.Add(logFilePath);
                using var process = Process.Start(startInfo);
            }
            else
            {
                var directory = Path.GetDirectoryName(logFilePath) ?? logFilePath;
                var startInfo = new ProcessStartInfo("xdg-open")
                {
                    UseShellExecute = false
                };
                startInfo.ArgumentList.Add(directory);
                using var process = Process.Start(startInfo);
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
