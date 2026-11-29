using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using System.Collections.Concurrent;
using InstantReplay.Poc.Diagnostics;

namespace InstantReplay.Poc.Platform;

internal readonly record struct HotkeyRequest(int Seconds, long Timestamp) { internal bool IsMarker => Seconds == 0; }

internal sealed partial class GlobalHotkeys : IDisposable
{
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModNoRepeat = 0x4000;
    private const uint WmHotkey = 0x0312;
    private const uint WmQuit = 0x0012;
    private const uint WmChange = 0x8001;
    private const uint PmNoRemove = 0x0000;
    private static readonly int[] Durations = [30, 60, 120, 180, 240, 300];
    private readonly JsonLog _log;
    private readonly Channel<HotkeyRequest> _requests = Channel.CreateBounded<HotkeyRequest>(new BoundedChannelOptions(32)
    {
        SingleReader = true,
        SingleWriter = true,
        FullMode = BoundedChannelFullMode.Wait
    });
    private readonly TaskCompletionSource<IReadOnlyList<int>> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Thread _thread;
    private readonly object _disposeGate = new();
    private uint _threadId;
    private bool _disposed;
    private long _droppedRequests;
    private ReplayShortcut _primary;
    private int _primaryId = 1;
    private bool _primaryNativeRegistered;
    private ReplayShortcut? _marker;
    private int _markerId = 100;
    private bool _markerRegistered;
    internal bool MarkerRegistered { get { _ = RegisteredDurations; return _markerRegistered; } }
    private readonly ConcurrentQueue<(ReplayShortcut Binding, TaskCompletionSource<bool> Result, bool Marker)> _changes = new();

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMessage
    {
        public nint Window;
        public uint Message;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public NativePoint Point;
        public uint Private;
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint window, int id);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetMessage(out NativeMessage message, nint window, uint min, uint max);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekMessage(out NativeMessage message, nint window, uint min, uint max, uint remove);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostThreadMessage(uint threadId, uint message, nuint wParam, nint lParam);

    public GlobalHotkeys(JsonLog log, ReplayShortcut? primary = null, ReplayShortcut? marker = null)
    {
        _log = log;
        _primary = (primary ?? ReplayShortcut.Default).Validate();
        _marker = marker?.Validate();
        if (_marker is { } candidate && (candidate == _primary || Enumerable.Range(1, Durations.Length - 1).Any(i => { var b = Binding(i); return b.Key == candidate.Key && b.Modifiers == candidate.Modifiers; }))) _marker = null;
        _thread = new Thread(MessageLoop) { IsBackground = true, Name = "InstantReplay hotkeys" };
        _thread.Start();
    }

    internal Task<IReadOnlyList<int>> Ready => _ready.Task;
    public IReadOnlyList<int> RegisteredDurations => _ready.Task.GetAwaiter().GetResult();
    public IReadOnlyList<string> RegisteredHotkeys => RegisteredDurations
        .Select(seconds => $"{Binding(Array.IndexOf(Durations, seconds)).Name} ({seconds}s)")
        .ToArray();

    private (uint Key, uint Modifiers, string Name) Binding(int index) => index == 0
        ? (_primary.Key, _primary.Modifiers, _primary.Name)
        : (0x70u + (uint)index, ModControl | ModAlt, $"Ctrl+Alt+F{index + 1}");

    public Task<bool> ChangePrimaryAsync(ReplayShortcut binding)
    {
        binding.Validate();
        lock (_disposeGate)
        {
            if (_disposed || !_thread.IsAlive) return Task.FromResult(false);
            _ = RegisteredDurations; // Publishes the native queue before posting.
            var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _changes.Enqueue((binding, result, false));
            if (!PostThreadMessage(_threadId, WmChange, 0, 0)) result.TrySetException(new Win32Exception(Marshal.GetLastWin32Error()));
            return result.Task;
        }
    }

    internal Task<bool> ChangeMarkerAsync(ReplayShortcut binding)
    {
        binding.Validate(); lock (_disposeGate)
        {
            if (_disposed || !_thread.IsAlive) return Task.FromResult(false);
            _ = RegisteredDurations; var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _changes.Enqueue((binding, result, true)); if (!PostThreadMessage(_threadId, WmChange, 0, 0)) result.TrySetException(new Win32Exception(Marshal.GetLastWin32Error()));
            return result.Task;
        }
    }
    public async Task<HotkeyRequest?> ReadRequestAsync()
    {
        try { return await _requests.Reader.ReadAsync(); }
        catch (ChannelClosedException) { return null; }
    }

    private void MessageLoop()
    {
        var registered = new List<int>();
        try
        {
            _threadId = GetCurrentThreadId();
            _ = PeekMessage(out _, 0, 0, 0, PmNoRemove); // Create the thread's message queue before publishing readiness.
            for (var i = 0; i < Durations.Length; i++)
            {
                var id = i + 1;
                var binding = Binding(i);
                if ((i!=0||_primary.KeyModifier==0)&&RegisterHotKey(0, id, binding.Modifiers | ModNoRepeat, binding.Key))
                {
                    registered.Add(Durations[i]);
                    if (i == 0)
                    {
                        _primaryNativeRegistered = true;
                        if (_primary == ReplayShortcut.Default) EnablePriorityHook();
                    }
                    _log.Info("hotkey_registered", new { hotkey = binding.Name, seconds = Durations[i] });
                }
                else
                {
                    var error = Marshal.GetLastWin32Error();
                    if (i == 0 && (error == 1409||_primary.KeyModifier!=0) && EnablePriorityHook())
                    {
                        registered.Add(Durations[i]);
                        _log.Info("hotkey_priority_fallback", new { hotkey = binding.Name });
                    }
                    else _log.Info("hotkey_unavailable", new { hotkey = binding.Name, seconds = Durations[i], win32Error = error });
                }
            }
            if (_marker is not null) _markerRegistered = RegisterHotKey(0, _markerId, _marker.Modifiers | ModNoRepeat, _marker.Key);
            _ready.TrySetResult(registered);

            while (true)
            {
                var result = GetMessage(out var message, 0, 0, 0);
                if (result <= 0)
                {
                    if (result < 0)
                        _log.Error("hotkey_message_loop_failed", new Win32Exception(Marshal.GetLastWin32Error()));
                    break;
                }
                if (message.Message == WmChange)
                {
                    while (_changes.TryDequeue(out var change))
                    {
                        if (change.Result.Task.IsCompleted) continue;
                        if (change.Marker)
                        {
                            if (change.Binding == _primary || Enumerable.Range(1, Durations.Length - 1).Any(i => { var b = Binding(i); return b.Key == change.Binding.Key && b.Modifiers == change.Binding.Modifiers; }))
                            { change.Result.TrySetResult(false); continue; }
                            if (_marker == change.Binding && _markerRegistered) { change.Result.TrySetResult(true); continue; }
                            var markerId = _markerId == 100 ? 101 : 100;
                            if (!RegisterHotKey(0, markerId, change.Binding.Modifiers | ModNoRepeat, change.Binding.Key)) { change.Result.TrySetResult(false); continue; }
                            if (_markerRegistered) UnregisterHotKey(0, _markerId);
                            _markerId = markerId; _marker = change.Binding; _markerRegistered = true; change.Result.TrySetResult(true); continue;
                        }
                        if (_markerRegistered && _marker == change.Binding) { change.Result.TrySetResult(false); continue; }
                        if (_primary == change.Binding && registered.Contains(30)) { change.Result.TrySetResult(true); continue; }
                        var nextId = _primaryId == 1 ? 7 : 1;
                        var nativeRegistered = change.Binding.KeyModifier==0&&RegisterHotKey(0, nextId, change.Binding.Modifiers | ModNoRepeat, change.Binding.Key);
                        var registrationError = nativeRegistered ? 0 : Marshal.GetLastWin32Error();
                        if (!nativeRegistered && (registrationError != 1409&&change.Binding.KeyModifier==0 || !EnablePriorityHook()))
                        {
                            _log.Info("hotkey_change_unavailable", new { hotkey = change.Binding.Name, win32Error = registrationError });
                            change.Result.TrySetResult(false); continue;
                        }
                        if (_primaryNativeRegistered) UnregisterHotKey(0, _primaryId);
                        _primaryNativeRegistered = nativeRegistered;
                        _primaryId = nextId; _primary = change.Binding;
                        if (nativeRegistered)
                        {
                            if (_primary == ReplayShortcut.Default) EnablePriorityHook();
                            else DisablePriorityHook();
                        }
                        if (!registered.Contains(30)) registered.Add(30);
                        _log.Info("hotkey_changed", new { hotkey = _primary.Name, seconds = 30 });
                        change.Result.TrySetResult(true);
                    }
                    continue;
                }
                if (message.Message != WmHotkey) continue;
                var id = unchecked((int)message.WParam);
                if (id == _markerId && _markerRegistered) { _requests.Writer.TryWrite(new(0, System.Diagnostics.Stopwatch.GetTimestamp())); continue; }
                var index = id == _primaryId ? 0 : id is >= 2 and <= 6 ? id - 1 : -1;
                if (index >= 0 && registered.Contains(Durations[index]))
                {
                    var queued = _requests.Writer.TryWrite(new(Durations[index], System.Diagnostics.Stopwatch.GetTimestamp()));
                    _log.Info("hotkey_received", new { hotkey = Binding(index).Name, seconds = Durations[index], queued });
                    if (!queued)
                        Interlocked.Increment(ref _droppedRequests);
                }
            }
        }
        catch (Exception ex)
        {
            _ready.TrySetException(ex);
            _log.Error("hotkey_start_failed", ex);
        }
        finally
        {
            DisablePriorityHook();
            if (_markerRegistered) UnregisterHotKey(0, _markerId);
            foreach (var duration in registered)
            {
                var id = duration == 30 ? _primaryId : Array.IndexOf(Durations, duration) + 1;
                if (duration != 30 || _primaryNativeRegistered) UnregisterHotKey(0, id);
            }
            _requests.Writer.TryComplete();
            while (_changes.TryDequeue(out var change)) change.Result.TrySetResult(false);
        }
    }

    public void Dispose()
    {
        lock (_disposeGate)
        {
            if (_disposed) return;
            // Readiness publishes the thread id after its native message queue exists.
            // Even failed startup must finish unregistering before disposal returns.
            try { _ready.Task.GetAwaiter().GetResult(); }
            catch { /* The message loop already logs startup failure. */ }
            if (_thread.IsAlive && _threadId != 0 && !PostThreadMessage(_threadId, WmQuit, 0, 0))
                _log.Error("hotkey_stop_failed", new Win32Exception(Marshal.GetLastWin32Error()));
            if (!_thread.Join(TimeSpan.FromSeconds(2)))
                throw new TimeoutException("The hotkey message thread did not stop.");
            _disposed = true;
            var dropped = Interlocked.Read(ref _droppedRequests);
            if (dropped > 0) _log.Info("hotkey_requests_dropped", new { count = dropped, reason = "pending_queue_full" });
        }
    }
}
