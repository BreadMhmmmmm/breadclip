using System.Diagnostics;
using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

// One coalesced native clock per UI thread. WinForms motion must not start or
// wait behind WPF rendering/decoder work, especially while a game owns the GPU.
internal sealed class UiFrameClock : IDisposable
{
    [ThreadStatic] private static UiFrameClock? _current;
    internal static UiFrameClock Current => _current ??= new();
    private readonly PulseWindow _window;
    private readonly ManualResetEventSlim _wake = new(false);
    private readonly Thread _clockThread;
    private int _pending;
    private volatile bool _running;
    private volatile bool _disposed;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private const int PulseMessage = 0x8000 + 173;
    [DllImport("user32.dll")] private static extern bool PostMessage(nint window, int message, nint wParam, nint lParam);
    private sealed class PulseWindow(UiFrameClock owner) : NativeWindow
    {
        internal void Open() => CreateHandle(new CreateParams { Caption = "Bread Clip motion clock", Parent = new nint(-3) });
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == PulseMessage)
            {
                // Keep the pulse reserved until callbacks return. A queued pulse can
                // otherwise outrank WM_PAINT as bounds and text invalidate together.
                try { owner.Pulse(); }
                finally { Interlocked.Exchange(ref owner._pending, 0); }
                return;
            }
            base.WndProc(ref message);
        }
    }
    private readonly HashSet<Action> _callbacks = [];
    private readonly HashSet<Action> _interactive = [];
    private readonly HashSet<Action> _highRefresh = [];
    private readonly List<Action> _frame = [];
    private long _lastDispatch;
    private bool _dispatching, _precision;
    private ThreadPriority? _savedPriority;
    private volatile int _interval = 8;
    internal static double DecorationSeconds => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
    // Fires piggyback ticks ONLY while UiFrameClock is already running for an active animation
    // (0 idle wakeups) so low-priority WM_TIMER border clocks never starve/teleport during hovers.
    internal static event Action? PassiveTick;
    private static bool HasVisibleWindow => Application.OpenForms.Cast<Form>().Any(form =>
        form.Visible && form.WindowState != FormWindowState.Minimized &&
        (form.Owner is null || form.Owner.Visible && form.Owner.WindowState != FormWindowState.Minimized));
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    internal static bool Foreground
    {
        get
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out var process);
            return process == (uint)Environment.ProcessId;
        }
    }
    private void UpdateCadence()
    {
        var foreground = Foreground;
        var visible = HasVisibleWindow;
        var wantPrecision = foreground || visible;
        if (wantPrecision && !_precision) _precision = timeBeginPeriod(1) == 0;
        else if (!wantPrecision && _precision) { _ = timeEndPeriod(1); _precision = false; }
        var interval = visible && _highRefresh.Count > 0 ? 4 :
            foreground || visible && _interactive.Count > 0 ? 8 : visible ? 16 : 100;
        if (interval == _interval && _running) return;
        _interval = interval;
        _wake.Set();
    }
    private void UpdateThreadPriority()
    {
        if (Environment.CurrentManagedThreadId != _thread) return;
        // Brief AboveNormal boost ONLY while interactive animations are actively running so
        // heavy games (e.g. EA SPORTS FC / FIFA) cannot preempt UI motion; restored immediately when idle.
        if (_interactive.Count > 0)
        {
            if (_savedPriority is null && Thread.CurrentThread.Priority < ThreadPriority.AboveNormal)
            {
                _savedPriority = Thread.CurrentThread.Priority;
                Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;
            }
        }
        else if (_savedPriority is { } saved)
        {
            _savedPriority = null;
            Thread.CurrentThread.Priority = saved;
        }
    }
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint period);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint period);
    private UiFrameClock()
    {
        _window = new(this);
        _window.Open();
        // Dedicated AboveNormal clock thread parks at 0% CPU when idle and avoids ThreadPool
        // starvation when a demanding game saturates CPU cores.
        _clockThread = new Thread(ClockLoop)
        {
            IsBackground = true,
            Name = "Bread Clip UI Clock",
            Priority = ThreadPriority.AboveNormal
        };
        _clockThread.Start();
        Application.ThreadExit += ThreadExit;
    }
    private void ClockLoop()
    {
        while (!_disposed)
        {
            if (!_running)
            {
                _wake.Wait();
                _wake.Reset();
                if (_disposed) break;
            }
            if (_running && Interlocked.CompareExchange(ref _pending, 1, 0) == 0)
            {
                if (!PostMessage(_window.Handle, PulseMessage, 0, 0))
                    Interlocked.Exchange(ref _pending, 0);
            }
            Thread.Sleep(Math.Max(2, _interval));
        }
    }
    private void Pulse() { if (_running) { UpdateCadence(); Dispatch(); } }
    private void ThreadExit(object? sender, EventArgs e) { if (Environment.CurrentManagedThreadId == _thread) Dispose(); }

    internal void Subscribe(Action callback, bool interactive = false, bool highRefresh = false)
    {
        if (_disposed || !_callbacks.Add(callback)) return;
        if (interactive) _interactive.Add(callback);
        if (highRefresh) _highRefresh.Add(callback);
        if (!_running) _lastDispatch = 0;
        _running = true;
        UpdateCadence();
        UpdateThreadPriority();
        _wake.Set();
    }
    internal void Unsubscribe(Action callback)
    {
        if (!_callbacks.Remove(callback)) return;
        var wasInteractive = _interactive.Remove(callback);
        var wasHighRefresh = _highRefresh.Remove(callback);
        UpdateThreadPriority();
        if (_callbacks.Count != 0)
        {
            if (wasInteractive || wasHighRefresh) UpdateCadence();
            return;
        }
        _running = false;
        if (_precision) { _ = timeEndPeriod(1); _precision = false; }
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _running = false;
        _wake.Set();
        if (_savedPriority is { } saved && Environment.CurrentManagedThreadId == _thread)
        {
            _savedPriority = null;
            Thread.CurrentThread.Priority = saved;
        }
        if (_precision) { _ = timeEndPeriod(1); _precision = false; }
        _callbacks.Clear();
        _interactive.Clear();
        _highRefresh.Clear();
        _window.DestroyHandle();
        Application.ThreadExit -= ThreadExit;
        if (ReferenceEquals(_current, this)) _current = null;
    }
    private void Dispatch()
    {
        if (_dispatching || _lastDispatch != 0 && Stopwatch.GetElapsedTime(_lastDispatch).TotalMilliseconds < (_interval == 4 ? 2.5 : 4)) return;
        _lastDispatch = Stopwatch.GetTimestamp();
        _dispatching = true;
        _frame.Clear();
        _frame.AddRange(_callbacks);
        try
        {
            foreach (var callback in _frame)
                if (_callbacks.Contains(callback)) callback();
            PassiveTick?.Invoke();
        }
        finally { _frame.Clear(); _dispatching = false; }
    }
}
