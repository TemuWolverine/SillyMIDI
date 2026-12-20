using SillyMIDI.Platform;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class SingleInstanceTests
{
    [Fact]
    public void TryAcquire_AllowsOnlyOnePrimaryInstance_UntilDisposed()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-single-{Guid.NewGuid()}");
        var pipeName = $"SillyMIDI.Test.{Guid.NewGuid():N}";
        try
        {
            using (var primary = SingleInstanceGuard.TryAcquire(tempDir, pipeName))
            {
                Assert.True(primary.IsPrimaryInstance);

                using var secondary = SingleInstanceGuard.TryAcquire(tempDir, pipeName);
                Assert.False(secondary.IsPrimaryInstance);
            }

            using var reacquired = SingleInstanceGuard.TryAcquire(tempDir, pipeName);
            Assert.True(reacquired.IsPrimaryInstance);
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
    public async Task SignalPrimaryInstance_RaisesActivationRequestedOnPrimary()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-single-{Guid.NewGuid()}");
        var pipeName = $"SillyMIDI.Test.{Guid.NewGuid():N}";
        try
        {
            using var primary = SingleInstanceGuard.TryAcquire(tempDir, pipeName);
            Assert.True(primary.IsPrimaryInstance);

            var activated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            primary.ActivationRequested += () => activated.TrySetResult();
            primary.StartListening();

            using var secondary = SingleInstanceGuard.TryAcquire(tempDir, pipeName);
            Assert.False(secondary.IsPrimaryInstance);

            var signaled = secondary.SignalPrimaryInstance(timeoutMs: 2000);
            Assert.True(signaled);

            var completed = await Task.WhenAny(activated.Task, Task.Delay(2000));
            Assert.Same(activated.Task, completed);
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
