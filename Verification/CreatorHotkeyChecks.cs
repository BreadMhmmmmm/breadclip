using System.Reflection;
using System.Runtime.InteropServices;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;

internal static class CreatorHotkeyChecks
{
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint message, nuint wParam, nint lParam);
    internal static async Task RunAsync()
    {
        var log = new JsonLog(TextWriter.Null); var primary = new ReplayShortcut(0x79,7); var marker = new ReplayShortcut(0x7A,7); var replacement = new ReplayShortcut(0x7C,7);
        using var active = new GlobalHotkeys(log, primary, marker); using var occupied = new GlobalHotkeys(log, new(0x7B,7));
        if (!active.MarkerRegistered) throw new InvalidDataException("Marker key unavailable for test");
        if (await active.ChangeMarkerAsync(primary) || await active.ChangePrimaryAsync(marker) || await active.ChangeMarkerAsync(new(0x7B,7))) throw new InvalidDataException("Conflicting shortcut replaced a binding");
        if (!await active.ChangeMarkerAsync(replacement)) throw new InvalidDataException("Available marker shortcut failed to rebind");
        var flags = BindingFlags.NonPublic | BindingFlags.Instance; var thread = (uint)typeof(GlobalHotkeys).GetField("_threadId",flags)!.GetValue(active)!; var id = (int)typeof(GlobalHotkeys).GetField("_markerId",flags)!.GetValue(active)!;
        if (!PostThreadMessage(thread,0x312,(nuint)id,0)) throw new InvalidDataException("Could not dispatch native marker message");
        var request = await active.ReadRequestAsync().WaitAsync(TimeSpan.FromSeconds(2));
        if (request is not { IsMarker: true, Timestamp: > 0 }) throw new InvalidDataException("Native marker lost its timestamp");
        using var released = new GlobalHotkeys(log, marker); if (!released.RegisteredDurations.Contains(30)) throw new InvalidDataException("Old marker shortcut leaked");
        Console.WriteLine("PASS native marker registration, save-key/marker conflicts, occupied-key preservation, live rebind, timestamp dispatch and old-key release");
    }
}
