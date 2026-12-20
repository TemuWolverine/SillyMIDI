using Microsoft.Extensions.Logging;
using SillyMIDI.Logging;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class FileLoggingTests
{
    [Fact]
    public void FileLoggerProvider_DoesNotCreateFile_WhenDisabled()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-log-{Guid.NewGuid()}");
        var logPath = Path.Combine(tempDir, "sillymidi.log");
        try
        {
            var settings = new FileLoggerSettings(logPath)
            {
                IsEnabled = false,
                MinimumLevel = LogLevel.Trace
            };
            using var provider = new FileLoggerProvider(settings);
            var logger = provider.CreateLogger("TestCategory");

            logger.LogError("Should not be written");

            Assert.False(File.Exists(logPath));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void FileLoggerProvider_FiltersDynamicallyByEnabledAndLevel_AndLogsExceptions()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-log-{Guid.NewGuid()}");
        var logPath = Path.Combine(tempDir, "sillymidi.log");
        try
        {
            var settings = new FileLoggerSettings(logPath)
            {
                IsEnabled = true,
                MinimumLevel = LogLevel.Warning
            };
            using var provider = new FileLoggerProvider(settings);
            var logger = provider.CreateLogger("Playback");

            logger.LogInformation("Filtered info");
            logger.LogWarning("Visible warning");

            settings.MinimumLevel = LogLevel.Debug;
            logger.LogDebug("Now visible debug");
            logger.LogError(new InvalidOperationException("Boom"), "Failed action");

            settings.IsEnabled = false;
            logger.LogCritical("Disabled critical");

            provider.Flush();
            var content = File.ReadAllText(logPath);
            Assert.DoesNotContain("Filtered info", content);
            Assert.Contains("[WRN] Playback: Visible warning", content);
            Assert.Contains("[DBG] Playback: Now visible debug", content);
            Assert.Contains("[ERR] Playback: Failed action", content);
            Assert.Contains("InvalidOperationException: Boom", content);
            Assert.DoesNotContain("Disabled critical", content);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
