using System.Diagnostics;
using InstantReplay.Poc.Platform;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX.Direct3D11;

namespace InstantReplay.Poc.Capture;

// A display that disappears or changes size is reopened on the same clock and frame
// channel. The recorder holds its last picture meanwhile, exactly as it does for a still
// screen, so replay history and sound continue across the gap.
internal sealed partial class WgcDisplayCapture
{
    private const int Interrupted = 3;
    private readonly IDirect3DDevice _device;
    private readonly bool _resume;
    private bool _borderless;
    private readonly object _sourceGate = new();
    private readonly CancellationTokenSource _stopResuming = new();
    private readonly List<Direct3D11CaptureFramePool> _retired = [];
    private Task _resuming = Task.CompletedTask;
    private TaskCompletionSource _interruptionChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Exception? _interruption;
    private long _maximumInterruptionTicks = TimeSpan.FromMinutes(5).Ticks;

    internal Display CurrentDisplay { get { lock (_sourceGate) return _display; } }
    internal Exception? Interruption => Volatile.Read(ref _interruption);
    internal Task InterruptionChanged => Volatile.Read(ref _interruptionChanged).Task;
    // Past the replay length every remaining second would be the held picture.
    internal void SetMaximumInterruption(TimeSpan value) => Interlocked.Exchange(ref _maximumInterruptionTicks, value.Ticks);
    internal Func<Display, Display?> FindDisplay { get; set; } = lost =>
        Displays.Enumerate().FirstOrDefault(item => string.Equals(item.Name, lost.Name, StringComparison.OrdinalIgnoreCase));

    private void Interrupt(Exception reason)
    {
        // A game window is reopened at its new size by a fresh session. Games often start
        // in a small window, and continuing would keep that size for the whole game.
        if (!_resume || _window != 0) { Fail(reason); return; }
        lock (_sourceGate)
        {
            if (Interlocked.CompareExchange(ref _state, Interrupted, Running) != Running) return;
            SetInterruption(reason);
            var previous = _resuming;
            _resuming = Task.Run(async () => { await previous; await ResumeAsync(reason); });
        }
        _log.Error("capture_interrupted", reason);
    }

    private void SetInterruption(Exception? reason)
    {
        Volatile.Write(ref _interruption, reason);
        Interlocked.Exchange(ref _interruptionChanged, new(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
    }

    private async Task ResumeAsync(Exception reason)
    {
        var started = Stopwatch.GetTimestamp();
        var cancel = _stopResuming.Token;
        try
        {
            // The recorder and encoder can still hold this pool's last frames.
            lock (_sourceGate) _retired.Add(_pool);
            _pool.FrameArrived -= OnFrameArrived;
            try { _item.Closed -= OnClosed; } catch (Exception error) { _log.Error("capture_item_release_failed", error); }
            try { _session.Dispose(); } catch (Exception error) { _log.Error("capture_session_release_failed", error); }
            Exception? last = null;
            for (var attempt = 0; ; attempt++)
            {
                // Windows reports several changes while a display settles.
                await Task.Delay(attempt < 20 ? 250 : 1000, cancel);
                if (Stopwatch.GetElapsedTime(started).Ticks > Interlocked.Read(ref _maximumInterruptionTicks)) throw reason;
                try
                {
                    if (FindDisplay(_display) is not { } display) continue;
                    Open(display);
                    break;
                }
                catch (Exception error) when (!IsDeviceLoss(error))
                {
                    if (last?.Message != error.Message) _log.Error("capture_resume_failed", error);
                    last = error;
                }
            }
            lock (_sourceGate)
            {
                if (Interlocked.CompareExchange(ref _state, Running, Interrupted) != Interrupted) return;
                if (!Volatile.Read(ref _borderless)) _session.IsBorderRequired = true; // Requested while opening.
                SetInterruption(null);
            }
            _session.StartCapture();
            _log.Info("capture_resumed", new { CurrentDisplay.Name, Width, Height,
                interruptedMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds });
            _ = ReleaseRetiredLaterAsync();
            OnDisplaySettingsChanged(); // It may have changed again while opening.
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        catch (Exception error)
        {
            // Also covers a lost GPU, which needs a new device and recorder.
            if (Interlocked.CompareExchange(ref _state, Failed, Interrupted) == Interrupted) FinishFailure(error);
            else Fail(error);
        }
    }

    private static bool IsDeviceLoss(Exception error) =>
        error.HResult is unchecked((int)0x887A0005) or unchecked((int)0x887A0006) or unchecked((int)0x887A0007) or unchecked((int)0x887A0020);

    private void StopResuming()
    {
        Task resuming;
        _stopResuming.Cancel();
        lock (_sourceGate) resuming = _resuming;
        resuming.GetAwaiter().GetResult();
    }

    private static readonly TimeSpan RetiredPoolAge = TimeSpan.FromSeconds(20);
    private Direct3D11CaptureFramePool? _deliveredPool;
    private long _deliveredAt;

    // A replaced pool is free only once a newer one has supplied the held picture
    // and every encoder that could contain the older frames has had time to finish.
    private async Task ReleaseRetiredLaterAsync()
    {
        try { await Task.Delay(RetiredPoolAge + TimeSpan.FromSeconds(2), _stopResuming.Token); }
        catch (OperationCanceledException) { return; }
        Direct3D11CaptureFramePool[] pools = [];
        lock (_sourceGate)
            if (Volatile.Read(ref _state) == Running && ReferenceEquals(_deliveredPool, _pool) && Stopwatch.GetElapsedTime(_deliveredAt) >= RetiredPoolAge)
            { pools = _retired.ToArray(); _retired.Clear(); }
        DisposePools(pools);
    }

    private void ReleaseRetired()
    {
        Direct3D11CaptureFramePool[] pools;
        lock (_sourceGate) { pools = _retired.Where(pool => !ReferenceEquals(pool, _pool)).ToArray(); _retired.Clear(); }
        DisposePools(pools);
    }

    private void DisposePools(Direct3D11CaptureFramePool[] pools)
    {
        foreach (var pool in pools)
            try { pool.Dispose(); } catch (Exception error) { _log.Error("capture_pool_release_failed", error); }
    }
}
