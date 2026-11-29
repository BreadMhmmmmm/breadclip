using System.Reflection;
using System.Runtime.InteropServices;
using InstantReplay.Poc.Platform;

internal static class DisplayChangeChecks
{
    public static void Run()
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var count = 0;
            Exception? failure = null;
            using var notified = new AutoResetEvent(false);
            using var watcher = new DisplayChangeWatcher(() =>
            {
                Interlocked.Increment(ref count);
                notified.Set();
            }, error => failure = error);
            var window = Window(watcher);
            var thread = (Thread)Field(watcher, "_thread");
            if (attempt % 2 == 0)
            {
                SendChange(watcher);
                if (Volatile.Read(ref count) != 1)
                    throw new InvalidOperationException("A sent display notification missed the window procedure.");
                notified.WaitOne(0);
                if (!PostMessage(window, 0x007E, 0, 0) || !notified.WaitOne(TimeSpan.FromSeconds(3)) || count != 2)
                    throw new InvalidOperationException("A posted display notification was not delivered.");
            }
            Action stop = () =>
            {
                watcher.Dispose();
                if (thread.IsAlive || IsWindow(window))
                    throw new InvalidOperationException("Display notification disposal left its thread or window alive.");
            };
            Parallel.Invoke(stop, stop);
            watcher.Dispose();
            if (failure is not null) throw new InvalidOperationException("Display watcher failed.", failure);
        }

        var original = new IOException("Injected display callback failure.");
        var reports = 0;
        using var failing = new DisplayChangeWatcher(() => throw original, error =>
        {
            if (ReferenceEquals(error, original)) Interlocked.Increment(ref reports);
            throw new IOException("Injected failure-reporting error.");
        });
        SendChange(failing);
        SendChange(failing);
        if (reports != 2) throw new InvalidOperationException("Callback exceptions escaped or stopped message dispatch.");
    }

    // Target only the watcher's private window; never broadcast synthetic changes.
    public static void SendChange(DisplayChangeWatcher watcher)
    {
        if (SendMessageTimeout(Window(watcher), 0x007E, 0, 0, 0x0002, 3000, out _) == 0)
            throw new TimeoutException("The owned display notification window did not respond.");
    }

    private static nint Window(DisplayChangeWatcher watcher) => (nint)Field(watcher, "_window");
    private static object Field(object owner, string name) => owner.GetType()
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)!;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint SendMessageTimeout(nint window, uint message, nuint wParam, nint lParam,
        uint flags, uint timeout, out nuint result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool PostMessage(nint window, uint message, nuint wParam, nint lParam);
    [DllImport("user32.dll")]
    private static extern bool IsWindow(nint window);
}
