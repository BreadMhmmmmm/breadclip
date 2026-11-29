using System.Reflection;
using System.Runtime.InteropServices;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;

internal static class HotkeyChecks
{
    public static void Run()
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            using var events = new StringWriter();
            var hotkeys = new GlobalHotkeys(new JsonLog(events));
            var thread = (Thread)typeof(GlobalHotkeys).GetField("_thread", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(hotkeys)!;
            try
            {
                Action stop = () =>
                {
                    hotkeys.Dispose();
                    if (thread.IsAlive)
                        throw new InvalidOperationException("Immediate disposal left the hotkey message thread running.");
                };
                if (attempt % 2 == 0) stop();
                else Parallel.Invoke(stop, stop);
                if (hotkeys.ReadRequestAsync().WaitAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult() is not null)
                    throw new InvalidOperationException("Disposed hotkeys still accepted a request.");
                hotkeys.Dispose();
            }
            finally
            {
                // Clean up the old implementation's leaked thread if this regression fails.
                if (thread.IsAlive)
                {
                    var id = (uint)typeof(GlobalHotkeys).GetField("_threadId", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .GetValue(hotkeys)!;
                    if (id != 0) PostThreadMessage(id, 0x0012, 0, 0);
                    if (!thread.Join(TimeSpan.FromSeconds(3)))
                        throw new TimeoutException("The hotkey check could not release its message thread.");
                }
            }
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostThreadMessage(uint threadId, uint message, nuint wParam, nint lParam);
}
