using Avalonia;
using Avalonia.Threading;

namespace SillyMIDI.Extensions;

public static class UiThread
{
    /// <summary>
    /// Executes <paramref name="action"/> immediately when already on the UI thread (or in headless tests),
    /// otherwise posts it to <see cref="Dispatcher.UIThread"/>.
    /// </summary>
    public static void PostOrInvoke(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (Application.Current is null || Dispatcher.UIThread.CheckAccess())
        {
            action();
            return;
        }

        Dispatcher.UIThread.Post(action);
    }

    /// <summary>
    /// Awaits <paramref name="asyncAction"/> on the UI thread, running inline when already on the UI thread
    /// (or in headless tests).
    /// </summary>
    public static async Task InvokeAsync(Func<Task> asyncAction)
    {
        ArgumentNullException.ThrowIfNull(asyncAction);

        if (Application.Current is null || Dispatcher.UIThread.CheckAccess())
        {
            await asyncAction();
            return;
        }

        await Dispatcher.UIThread.InvokeAsync(asyncAction);
    }
}
