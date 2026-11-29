using System.Reflection;
using System.Runtime.InteropServices;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using InstantReplay.Tray;

internal static class ShortcutChecks
{
    internal static void Preferences()
    {
        using var fixture = new Fixture(); var path = Path.Combine(fixture.Root, "settings.json"); var log = new JsonLog(TextWriter.Null);
        if (RecorderPreferences.LoadShortcut(path, log) != ReplayShortcut.Default) throw new InvalidDataException("Missing shortcut did not retain Alt+S.");
        var binding = new ReplayShortcut(0x86, 7);
        RecorderPreferences.Save(path, 30, shortcut: binding); RecorderPreferences.Save(path, 60);
        if (RecorderPreferences.LoadShortcut(path, log) != binding) throw new InvalidDataException("FPS save lost the shortcut.");
        foreach(var key in new uint[]{0x24,0x70,0x1B,0x0D,0x09,0x60,0xBA,0xAF})
        {
            var single=new ReplayShortcut(key,0).Validate();
            RecorderPreferences.Save(path,60,shortcut:single);
            if(RecorderPreferences.LoadShortcut(path,log)!=single||string.IsNullOrWhiteSpace(single.Name))throw new InvalidDataException("Single-key shortcut persistence failed.");
        }
        var before = File.ReadAllText(path);
        foreach (var invalid in new[] { new ReplayShortcut(0, 0), new ReplayShortcut(0x53, 8), new ReplayShortcut(0xFF, 1) })
        {
            try { RecorderPreferences.Save(path, 60, shortcut: invalid); throw new InvalidDataException("Invalid shortcut accepted."); }
            catch (ArgumentException) { }
            if (File.ReadAllText(path) != before) throw new InvalidDataException("Invalid shortcut changed the settings file.");
        }
        var storage = new StorageSnapshot(100, 300, 10_000, 1);
        if (storage.ClipShare != .25 || new StorageSnapshot(0, 0, 0, 0).ClipShare != 0 ||
            new StorageSnapshot(100, 0, 10_000, 1).ClipShare != 1) throw new InvalidDataException("Clip bar includes unrelated drive usage or fails at full/empty storage.");
    }

    internal static async Task RebindAsync()
    {
        var log = new JsonLog(TextWriter.Null);
        var original = new ReplayShortcut(0x85, 7); var occupied = new ReplayShortcut(0x86, 7); var replacement = new ReplayShortcut(0x87, 7);
        using var active = new GlobalHotkeys(log, original); using var blocker = new GlobalHotkeys(log, occupied);
        if (!active.RegisteredDurations.Contains(30) || !blocker.RegisteredDurations.Contains(30)) throw new InvalidDataException("Diagnostic shortcut already occupied by another app.");
        if (!await active.ChangePrimaryAsync(occupied) || !active.RegisteredHotkeys.Any(name => name.StartsWith(occupied.Name)))
            throw new InvalidDataException("Conflicting save shortcut did not enable priority fallback.");
        await CheckPriorityAsync(active, occupied);
        using (var startupConflict = new GlobalHotkeys(log, occupied))
        {
            if (!startupConflict.RegisteredDurations.Contains(30)) throw new InvalidDataException("Startup conflict disabled saving.");
            await CheckPriorityAsync(startupConflict, occupied);
        }
        if (!await active.ChangePrimaryAsync(replacement) || !active.RegisteredHotkeys.Any(name => name.StartsWith(replacement.Name)))
            throw new InvalidDataException("Available shortcut did not replace the original.");
        using (var oldKey = new GlobalHotkeys(log, original))
            if (!oldKey.RegisteredDurations.Contains(30)) throw new InvalidDataException("Old shortcut registration leaked.");
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var thread = (uint)typeof(GlobalHotkeys).GetField("_threadId", flags)!.GetValue(active)!;
        var id = (int)typeof(GlobalHotkeys).GetField("_primaryId", flags)!.GetValue(active)!;
        if (!PostThreadMessage(thread, 0x312, (nuint)id, 0) || (await active.ReadRequestAsync().WaitAsync(TimeSpan.FromSeconds(2)))?.Seconds != 30)
            throw new InvalidDataException("Rebound native message did not request a 30-second replay.");
        if (!await active.ChangePrimaryAsync(ReplayShortcut.Default))
            throw new InvalidDataException("Alt+S could not be activated.");
        try
        {
            keybd_event(0x12, 0, 0, 0);
            keybd_event(0x53, 0, 0, 0);
            keybd_event(0x53, 0, 2, 0);
        }
        finally { keybd_event(0x12, 0, 2, 0); }
        if ((await active.ReadRequestAsync().WaitAsync(TimeSpan.FromSeconds(3)))?.Seconds != 30)
            throw new InvalidDataException("Alt+S did not generate a save request.");
        await Task.Delay(100);
        var requests = (System.Threading.Channels.Channel<HotkeyRequest>)typeof(GlobalHotkeys).GetField("_requests", flags)!.GetValue(active)!;
        if (requests.Reader.TryRead(out _)) throw new InvalidDataException("Alt+S generated duplicate requests.");
        foreach(var key in new uint[]{0x24,0x86,0x10})
        {
            var single=new ReplayShortcut(key,0);
            if(!await active.ChangePrimaryAsync(single))throw new InvalidDataException("Single-key native/hook registration failed.");
            keybd_event((byte)key,0,0,0);keybd_event((byte)key,0,2,0);
            if((await active.ReadRequestAsync().WaitAsync(TimeSpan.FromSeconds(3)))?.Seconds!=30)
                throw new InvalidDataException("Single-key replay request failed.");
        }
        using(var input=new ShortcutInput())
        {
            ReplayShortcut? captured=null;input.BindingChanged+=binding=>captured=binding;
            var capture=typeof(ShortcutInput).GetMethod("ProcessCmdKey",BindingFlags.Instance|BindingFlags.NonPublic)!;
            foreach(var key in new[]{System.Windows.Forms.Keys.Home,System.Windows.Forms.Keys.F23,System.Windows.Forms.Keys.Tab,System.Windows.Forms.Keys.Escape,System.Windows.Forms.Keys.Enter})
            {
                capture.Invoke(input,new object[]{new System.Windows.Forms.Message(),key});
                if(captured!=new ReplayShortcut((uint)key,0))throw new InvalidDataException("Shortcut mapping field lost a command key.");
            }
        }
        active.Dispose();
        if (await active.ChangePrimaryAsync(original)) throw new InvalidDataException("Disposed hotkeys accepted rebinding.");
        Console.WriteLine("PASS shortcut validation, persistence, conflict priority, startup fallback, repeat suppression, live rebinding, old-key release, request dispatch and shutdown");
    }

    private static async Task CheckPriorityAsync(GlobalHotkeys active, ReplayShortcut shortcut)
    {
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        if ((nint)typeof(GlobalHotkeys).GetField("_priorityHook", flags)!.GetValue(active)! == 0)
            throw new InvalidDataException("Conflicting save key has no keyboard hook.");
        try
        {
            keybd_event(0x11, 0, 0, 0);
            keybd_event(0x12, 0, 0, 0);
            keybd_event(0x10, 0, 0, 0);
            keybd_event((byte)shortcut.Key, 0, 0, 0);
            keybd_event((byte)shortcut.Key, 0, 0, 0);
            keybd_event((byte)shortcut.Key, 0, 2, 0);
        }
        finally
        {
            keybd_event(0x10, 0, 2, 0);
            keybd_event(0x12, 0, 2, 0);
            keybd_event(0x11, 0, 2, 0);
        }
        var request = await active.ReadRequestAsync().WaitAsync(TimeSpan.FromSeconds(3));
        if (request is not { Seconds: 30, Timestamp: > 0 }) throw new InvalidDataException("Conflicting save key lost its request.");
        await Task.Delay(100);
        var channel = (System.Threading.Channels.Channel<HotkeyRequest>)typeof(GlobalHotkeys).GetField("_requests", flags)!.GetValue(active)!;
        if (channel.Reader.TryRead(out _)) throw new InvalidDataException("Held save key produced duplicate requests.");
    }

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostThreadMessage(uint threadId, uint message, nuint wParam, nint lParam);
}
