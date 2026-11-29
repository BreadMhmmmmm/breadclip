using System.ComponentModel;
using System.Runtime.InteropServices;

namespace InstantReplay.Poc.Platform;

internal sealed class DisplayChangeWatcher : IDisposable
{
    private const uint WmDisplayChange = 0x007E;
    private const uint WmQuit = 0x0012;
    private readonly Action _changed;
    private readonly Action<Exception> _failed;
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Thread _thread;
    private readonly object _disposeGate = new();
    private readonly WindowProcedure _procedure;
    private nint _window;
    private uint _threadId;
    private bool _disposed;

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint WindowProcedure(nint window, uint message, nuint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClass
    {
        public uint Style;
        public WindowProcedure Procedure;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background;
        public string? MenuName;
        public string ClassName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMessage
    {
        public nint Window;
        public uint Message;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public int X;
        public int Y;
        public uint Private;
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClass(ref WindowClass windowClass);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool UnregisterClass(string className, nint instance);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint DefWindowProc(nint window, uint message, nuint wParam, nint lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowEx(uint extendedStyle, string className, string title, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetMessage(out NativeMessage message, nint window, uint min, uint max);
    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref NativeMessage message);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint DispatchMessage(ref NativeMessage message);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostThreadMessage(uint threadId, uint message, nuint wParam, nint lParam);

    public DisplayChangeWatcher(Action changed, Action<Exception> failed)
    {
        _changed = changed;
        _failed = failed;
        _procedure = OnMessage;
        _thread = new Thread(MessageLoop) { IsBackground = true, Name = "InstantReplay display changes" };
        _thread.Start();
        try { _ready.Task.GetAwaiter().GetResult(); }
        catch { _thread.Join(); throw; }
    }

    private void MessageLoop()
    {
        var className = "InstantReplay.DisplayChanges." + Guid.NewGuid().ToString("N");
        var instance = GetModuleHandle(null);
        var registered = false;
        try
        {
            _threadId = GetCurrentThreadId();
            var windowClass = new WindowClass { Procedure = _procedure, Instance = instance, ClassName = className };
            if (RegisterClass(ref windowClass) == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Display notification class registration failed.");
            registered = true;
            // Broadcasts skip message-only windows. Use a hidden top-level window.
            _window = CreateWindowEx(0, className, "InstantReplay display changes", 0x80000000,
                0, 0, 0, 0, 0, 0, instance, 0);
            if (_window == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), "Display notification window creation failed.");
            _ready.TrySetResult();
            while (true)
            {
                var result = GetMessage(out var message, 0, 0, 0);
                if (result < 0) throw new Win32Exception(Marshal.GetLastWin32Error(), "Display notification message loop failed.");
                if (result == 0) break;
                TranslateMessage(ref message);
                DispatchMessage(ref message);
            }
        }
        catch (Exception error)
        {
            if (!_ready.TrySetException(error)) ReportFailure(error);
        }
        finally
        {
            if (_window != 0)
            {
                DestroyWindow(_window);
                _window = 0;
            }
            if (registered) UnregisterClass(className, instance);
            GC.KeepAlive(_procedure);
        }
    }

    private nint OnMessage(nint window, uint message, nuint wParam, nint lParam)
    {
        // Sent broadcasts can run inside GetMessage without appearing in its MSG.
        // Never allow managed callback exceptions to cross the native window procedure.
        if (message == WmDisplayChange)
        {
            try { _changed(); }
            catch (Exception error) { ReportFailure(error); }
            return 0;
        }
        return DefWindowProc(window, message, wParam, lParam);
    }

    private void ReportFailure(Exception error)
    {
        try { _failed(error); }
        catch { /* Native callback boundary: capture failure reporting must not unwind into user32. */ }
    }

    public void Dispose()
    {
        lock (_disposeGate)
        {
            if (_disposed) return;
            if (Thread.CurrentThread == _thread)
                throw new InvalidOperationException("Display notifications must be disposed outside their callback.");
            if (_thread.IsAlive && !PostThreadMessage(_threadId, WmQuit, 0, 0) && _thread.IsAlive)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Display notification shutdown failed.");
            if (!_thread.Join(TimeSpan.FromSeconds(3)))
                throw new TimeoutException("The display notification thread did not stop.");
            _disposed = true;
        }
    }
}
