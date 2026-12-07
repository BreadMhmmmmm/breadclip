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
        VerifyPriorityRecovery();
    }

    private static void VerifyPriorityRecovery()
    {
        using var events = new StringWriter();
        using var hotkeys = new GlobalHotkeys(new JsonLog(events));
        _ = hotkeys.RegisteredDurations;

        // 1. Simulate a missed Ctrl key-up across an elevated window boundary, plus a missed Alt key-down.
        hotkeys.HandlePriorityEvent(0xA2, 0x00, down: true, up: false, static _ => false);
        // Now hardware Alt+S arrives (LLKHF_ALTDOWN = 0x20, Ctrl physically released).
        var consumed = hotkeys.HandlePriorityEvent(0x53, 0x20, down: true, up: false, static vk => vk == 0xA4);
        if (!consumed)
            throw new InvalidOperationException("Stale modifier blocked hardware Alt+S recovery.");
        var req1 = hotkeys.ReadRequestAsync().WaitAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
        if (req1 is null || req1.Value.Seconds != 30)
            throw new InvalidOperationException("Recovered Alt+S did not queue a replay save.");

        // 2. Simulate a missed S key-up leaving _priorityHeldKey stuck, then press hardware Alt+S again.
        var recoveredSecond = hotkeys.HandlePriorityEvent(0x53, 0x20, down: true, up: false, static vk => vk == 0xA4);
        if (!recoveredSecond)
            throw new InvalidOperationException("Stuck _priorityHeldKey did not clear when key was physically released.");
        var req2 = hotkeys.ReadRequestAsync().WaitAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
        if (req2 is null || req2.Value.Seconds != 30)
            throw new InvalidOperationException("Second Alt+S after missed key-up did not queue a replay save.");
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostThreadMessage(uint threadId, uint message, nuint wParam, nint lParam);
}
