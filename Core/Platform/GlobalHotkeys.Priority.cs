using System.Runtime.InteropServices;

namespace InstantReplay.Poc.Platform;

internal sealed partial class GlobalHotkeys
{
    private const uint LkhfInjected = 0x10;
    private const uint LkhfAltDown = 0x20;

    private delegate nint KeyboardHook(int code, nuint message, nint data);
    private KeyboardHook? _priorityCallback;
    private nint _priorityHook;
    private uint _priorityHeldKey;
    private static readonly int[] ModifierKeys = [0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C];
    private readonly bool[] _priorityKeys = new bool[256];

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowsHookExW(int type, KeyboardHook callback, nint module, uint thread);
    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hook, int code, nuint message, nint data);
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string? module);

    // Intercept the exact save chord for the default binding or a native conflict.
    // A successful intercept consumes the key before it generates WM_HOTKEY.
    private bool EnablePriorityHook()
    {
        if (_priorityHook != 0) return true;
        foreach (var key in ModifierKeys) _priorityKeys[key] = GetAsyncKeyState(key) < 0;
        _priorityCallback ??= PriorityKey;
        _priorityHook = SetWindowsHookExW(13, _priorityCallback, GetModuleHandleW(null), 0);
        return _priorityHook != 0;
    }

    private void DisablePriorityHook()
    {
        if (_priorityHook != 0) UnhookWindowsHookEx(_priorityHook);
        _priorityHook = 0;
        _priorityHeldKey = 0;
    }

    private nint PriorityKey(int code, nuint message, nint data)
    {
        if (code == 0)
        {
            var key = unchecked((uint)Marshal.ReadInt32(data));
            var flags = unchecked((uint)Marshal.ReadInt32(data, 8));
            var down = message is 0x100 or 0x104;
            var up = message is 0x101 or 0x105;
            if (HandlePriorityEvent(key, flags, down, up, static vk => GetAsyncKeyState(vk) < 0))
                return 1;
        }
        return CallNextHookEx(_priorityHook, code, message, data);
    }

    // Reconcile tracked hook state against actual OS key state on hardware input so missed
    // key-up or key-down transitions across elevated/UIPI focus boundaries never stick.
    internal bool HandlePriorityEvent(uint key, uint flags, bool down, bool up, Func<int, bool> isKeyDown)
    {
        var injected = (flags & LkhfInjected) != 0;
        if (!injected)
        {
            foreach (var mod in ModifierKeys) _priorityKeys[mod] = isKeyDown(mod);
            if (_priorityHeldKey != 0 && !isKeyDown((int)_priorityHeldKey))
                _priorityHeldKey = 0;
        }

        // Async key state is updated after low-level callbacks. Track event
        // order ourselves so fast chords and injected input stay reliable.
        var modifierKey = key switch { 0x10 => 0xA0u, 0x11 => 0xA2u, 0x12 => 0xA4u, _ => key };
        if ((down || up) && Array.IndexOf(ModifierKeys, (int)modifierKey) >= 0)
            _priorityKeys[modifierKey] = down;

        if (key == _priorityHeldKey && (down || up))
        {
            if (up) _priorityHeldKey = 0;
            return true; // Suppress repeats and the matching release.
        }

        var primaryKey = key switch { 0xA0 or 0xA1 => 0x10u, 0xA2 or 0xA3 => 0x11u, 0xA4 or 0xA5 => 0x12u, _ => key };
        if (down && (key == _primary.Key || primaryKey == _primary.Key) &&
            (CurrentModifiers(injected, flags) & ~_primary.KeyModifier) == _primary.Modifiers)
        {
            _priorityHeldKey = key;
            var queued = _requests.Writer.TryWrite(new(30, System.Diagnostics.Stopwatch.GetTimestamp()));
            if (!queued)
                Interlocked.Increment(ref _droppedRequests);
            _log.Info("hotkey_priority_received", new { hotkey = _primary.Name, seconds = 30, queued });
            return true;
        }

        return false;
    }

    private uint CurrentModifiers(bool injected = true, uint flags = 0)
    {
        uint modifiers = 0;
        if (_priorityKeys[0xA4] || _priorityKeys[0xA5] || (!injected && (flags & LkhfAltDown) != 0)) modifiers |= 1;
        if (_priorityKeys[0xA2] || _priorityKeys[0xA3]) modifiers |= 2;
        if (_priorityKeys[0xA0] || _priorityKeys[0xA1]) modifiers |= 4;
        // Windows-key variants must continue through to the operating system.
        if (_priorityKeys[0x5B] || _priorityKeys[0x5C]) modifiers |= 8;
        return modifiers;
    }
}
