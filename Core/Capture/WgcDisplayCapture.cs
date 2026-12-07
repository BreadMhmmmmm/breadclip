using System.Runtime.InteropServices;
using System.Threading.Channels;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

namespace InstantReplay.Poc.Capture;

internal sealed partial class WgcDisplayCapture : ICaptureSource
{
    private const int Running = 0;
    private const int Stopping = 1;
    private const int Failed = 2;
    private static readonly Guid CaptureItemId = new("79c3f95b-31f7-4ec2-a464-632ef5d30760");
    private static readonly Guid CaptureItemInteropId = new("3628e81b-3cac-4c60-b7f4-23ce0e0c3356");
    private readonly Channel<CapturedFrame> _frames = Channel.CreateBounded<CapturedFrame>(new BoundedChannelOptions(3)
    {
        SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait
    });
    private GraphicsCaptureItem _item;
    private Direct3D11CaptureFramePool _pool;
    private GraphicsCaptureSession _session;
    private Display _display;
    private readonly nint _window;
    internal int Width { get; private set; }
    internal int Height { get; private set; }
    private readonly RecorderStats _stats;
    private readonly JsonLog _log;
    private readonly int _frameRate;
    private TimeSpan? _originalUpdateInterval;
    private TimeSpan? _effectiveUpdateInterval;
    private DisplayChangeWatcher? _displayWatcher;
    public CaptureClock Clock { get; } = new();
    private readonly FrameRateGate _rateGate;
    private long _timestampAgeTicksTotal;
    private long _timestampAgeSamples;
    private long _minimumTimestampAgeTicks = long.MaxValue;
    private long _maximumTimestampAgeTicks = long.MinValue;
    private int _state;
    public TimeSpan StartTimestamp => TimeSpan.Zero;
    public TimeSpan EndTimestamp { get; private set; }
    public TimeSpan CurrentTimestamp => Clock.Now;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateForMonitor(nint self, nint monitor, ref Guid iid, out nint item);

    public ChannelReader<CapturedFrame> Frames => _frames.Reader;

    internal static int FramePoolBufferCount(int frameRate) => VideoFrameRate.Validate(frameRate) > 60 ? 8 : 6;

    public WgcDisplayCapture(IDirect3DDevice device, Display display, RecorderStats stats, JsonLog log,
        int frameRate = VideoFrameRate.Default, bool borderlessCapture = false, nint window = default, bool resume = false)
    {
        _frameRate = VideoFrameRate.Validate(frameRate);
        _rateGate = new FrameRateGate(_frameRate);
        _display = display;
        _window = window;
        _stats = stats;
        _log = log;
        _device = device;
        _borderless = borderlessCapture;
        _resume = resume;
        Open(display);
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_item), nameof(_pool), nameof(_session))]
    private void Open(Display display)
    {
        GraphicsCaptureItem? item = null;
        Direct3D11CaptureFramePool? pool = null;
        GraphicsCaptureSession? session = null;
        try
        {
            using var factory = WinRT.ActivationFactory.Get("Windows.Graphics.Capture.GraphicsCaptureItem", CaptureItemInteropId);
            // IGraphicsCaptureItemInterop: IUnknown's three slots, CreateForWindow, then CreateForMonitor.
            var method = Marshal.GetDelegateForFunctionPointer<CreateForMonitor>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(factory.ThisPtr), (_window==0?4:3) * nint.Size));
            var itemId = CaptureItemId;
            Marshal.ThrowExceptionForHR(method(factory.ThisPtr, _window==0?display.Handle:_window, ref itemId, out var itemPtr));
            try { item = WinRT.MarshalInterface<GraphicsCaptureItem>.FromAbi(itemPtr); }
            finally { Marshal.Release(itemPtr); }

            var size = item.Size;
            if(size.Width<2||size.Height<2)throw new IOException("The selected capture surface is unavailable.");
            // Keep headroom above the 3 frames simultaneously pinned by RollingRecorder._heldFrame
            // and VideoFramePump (current + pending lookahead), preventing silent WGC pool starvation.
            pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_device, DirectXPixelFormat.B8G8R8A8UIntNormalized,
                FramePoolBufferCount(_frameRate), size);
            session = pool.CreateCaptureSession(item);
            session.IsCursorCaptureEnabled = true;
            if (Volatile.Read(ref _borderless)) session.IsBorderRequired = false;
            _originalUpdateInterval = CaptureSessionInterop.GetUpdateInterval(session);
            _effectiveUpdateInterval = _originalUpdateInterval;
            if (_originalUpdateInterval is { } interval && interval.Ticks > TimeSpan.TicksPerSecond / (_frameRate * 3L))
            {
                // Leave three source opportunities per output slot so 240 Hz / mixed-refresh alignment
                // never rounds up past the 60 FPS pacing gate.
                _effectiveUpdateInterval = CaptureSessionInterop.SetUpdateInterval(session,
                    TimeSpan.FromTicks(Math.Max(TimeSpan.TicksPerMillisecond, TimeSpan.TicksPerSecond / (_frameRate * 3L))));
            }
            item.Closed += OnClosed;
            pool.FrameArrived += OnFrameArrived;
            lock (_sourceGate)
            {
                _item = item;
                _pool = pool;
                _session = session;
                _display = display;
                Width = size.Width;
                Height = size.Height;
            }
        }
        catch
        {
            try { session?.Dispose(); } catch { }
            if (pool is not null)
            {
                try { pool.FrameArrived -= OnFrameArrived; } catch { }
                try { pool.Dispose(); } catch { }
            }
            if (item is not null)
            {
                try { item.Closed -= OnClosed; } catch { }
            }
            throw;
        }
    }

    public void Start()
    {
        Clock.Start();
        if(_window==0)
        {
            _displayWatcher=new DisplayChangeWatcher(OnDisplaySettingsChanged,Fail);
            OnDisplaySettingsChanged();
        }
        if (Volatile.Read(ref _state) != Running) return;
        _log.Info("capture_started", new { _display.Name, Width, Height, source = _window==0?"display":"game window", frameRate = _frameRate,
            framePoolBuffers = FramePoolBufferCount(_frameRate),
            borderRequired = _session.IsBorderRequired,
            updateIntervalSupported = _originalUpdateInterval.HasValue,
            originalUpdateIntervalMs = _originalUpdateInterval?.TotalMilliseconds,
            effectiveUpdateIntervalMs = _effectiveUpdateInterval?.TotalMilliseconds });
        _session.StartCapture();
    }

    internal void RequireBorder()
    {
        Volatile.Write(ref _borderless, false);
        lock (_sourceGate) if (Volatile.Read(ref _state) == Running) _session.IsBorderRequired = true;
    }

    private void OnDisplaySettingsChanged()
    {
        if (Volatile.Read(ref _state) != Running) return;
        try
        {
            var current = Displays.Enumerate().FirstOrDefault(item => item.Name == _display.Name);
            if (current is null || current.Handle != _display.Handle)
                Interrupt(new IOException("Selected display disconnected or capture was closed."));
            else if (current.Width != _display.Width || current.Height != _display.Height)
                Interrupt(new IOException("Display resolution changed during recording."));
        }
        catch (Exception error) { Fail(error); }
    }

    private void OnClosed(GraphicsCaptureItem sender, object args)
    {
        if (Volatile.Read(ref _state) != Running) return;
        if (_window != 0) Fail(new IOException("The captured game window closed."));
        else Interrupt(new IOException("Selected display disconnected or capture was closed."));
    }

    private void OnFrameArrived(Direct3D11CaptureFramePool sender, object args)
    {
        // Uncontended except while a lost display is being replaced.
        lock (_sourceGate) ReadFrame(_pool);
    }

    private void ReadFrame(Direct3D11CaptureFramePool sender)
    {
        if (Volatile.Read(ref _state) != Running) return;
        Direct3D11CaptureFrame? frame = null;
        try
        {
            frame = sender.TryGetNextFrame();
            if (frame is null) return;
            _stats.Captured();
            if (Volatile.Read(ref _state) != Running) return;
            if (frame.ContentSize.Width != Width || frame.ContentSize.Height != Height)
            {
                Interrupt(new IOException(_window!=0?"Game window size changed. Restart recording to use its new size.":"Display resolution changed during recording."));
                return;
            }

            var timestamp = Clock.FromSystemRelativeTime(frame.SystemRelativeTime);
            RecordTimestampAge((Clock.Now - timestamp).Ticks);
            if (!_rateGate.ShouldAdmit(timestamp.Ticks))
            {
                _stats.DroppedForRate();
                return;
            }
            if (_frames.Writer.TryWrite(new CapturedFrame(frame, timestamp)))
            {
                _rateGate.MarkAdmitted(timestamp.Ticks);
                if (!ReferenceEquals(_deliveredPool, sender)) { _deliveredPool = sender; _deliveredAt = System.Diagnostics.Stopwatch.GetTimestamp(); }
                frame = null;
            }
            else _stats.DroppedForBackpressure();
        }
        catch (Exception ex) { Fail(ex); }
        finally { frame?.Dispose(); }
    }

    private void Fail(Exception ex)
    {
        if (Interlocked.CompareExchange(ref _state, Failed, Running) != Running) return;
        FinishFailure(ex);
    }

    private void FinishFailure(Exception ex)
    {
        SetEndTimestamp();
        _log.Error("capture_failed", ex);
        _frames.Writer.TryComplete(ex);
    }

    private void SetEndTimestamp()
    {
        if (EndTimestamp == TimeSpan.Zero) EndTimestamp = Clock.Now;
    }

    private void RecordTimestampAge(long ticks)
    {
        Interlocked.Add(ref _timestampAgeTicksTotal, ticks);
        Interlocked.Increment(ref _timestampAgeSamples);
        UpdateMinimum(ref _minimumTimestampAgeTicks, ticks);
        UpdateMaximum(ref _maximumTimestampAgeTicks, ticks);
    }

    private static void UpdateMinimum(ref long target, long value)
    {
        var current = Interlocked.Read(ref target);
        while (value < current)
        {
            var previous = Interlocked.CompareExchange(ref target, value, current);
            if (previous == current) return;
            current = previous;
        }
    }

    private static void UpdateMaximum(ref long target, long value)
    {
        var current = Interlocked.Read(ref target);
        while (value > current)
        {
            var previous = Interlocked.CompareExchange(ref target, value, current);
            if (previous == current) return;
            current = previous;
        }
    }

    private void LogCaptureStopped()
    {
        var samples = Interlocked.Read(ref _timestampAgeSamples);
        if (samples == 0)
        {
            _log.Info("capture_stopped", new { });
            return;
        }

        var total = Interlocked.Read(ref _timestampAgeTicksTotal);
        var minimum = Interlocked.Read(ref _minimumTimestampAgeTicks);
        var maximum = Interlocked.Read(ref _maximumTimestampAgeTicks);
        _log.Info("capture_stopped", new
        {
            timestampAgeSamples = samples,
            averageTimestampAgeMs = total / (double)samples / TimeSpan.TicksPerMillisecond,
            minimumTimestampAgeMs = minimum / (double)TimeSpan.TicksPerMillisecond,
            maximumTimestampAgeMs = maximum / (double)TimeSpan.TicksPerMillisecond
        });
    }

    public void Stop()
    {
        var previousState = Interlocked.Exchange(ref _state, Stopping);
        if (previousState == Stopping) return;
        StopResuming();
        SetEndTimestamp();
        try
        {
            try { _displayWatcher?.Dispose(); }
            finally { _session.Dispose(); }
        }
        finally
        {
            if (previousState != Failed) _frames.Writer.TryComplete();
            LogCaptureStopped();
        }
    }

    public void Dispose()
    {
        try { Stop(); }
        finally
        {
            try { _pool.FrameArrived -= OnFrameArrived; }
            finally
            {
                try { _pool.Dispose(); ReleaseRetired(); }
                finally
                {
                    try { _item.Closed -= OnClosed; }
                    finally
                    {
                        while (_frames.Reader.TryRead(out var frame)) frame.Dispose();
                    }
                }
            }
        }
    }
}

// Phase-tracking rate gate: tolerates small DWM/QPC delivery jitter around the target frame
// interval so near-cadence frames are not dropped to half-rate gaps, while capping long-term
// admission at the selected frame rate without bursting after idle gaps.
internal sealed class FrameRateGate(int frameRate)
{
    private readonly int _frameRate = VideoFrameRate.Validate(frameRate);
    private readonly long _intervalTicks = TimeSpan.TicksPerSecond / VideoFrameRate.Validate(frameRate);
    private readonly long _jitterTicks = TimeSpan.TicksPerSecond / (VideoFrameRate.Validate(frameRate) * 8L);
    private long _originTicks;
    private long _index = -1;

    internal bool ShouldAdmit(long timestampTicks)
    {
        if (_index < 0) return true;
        var due = _originTicks + (_index + 1) * TimeSpan.TicksPerSecond / _frameRate;
        return timestampTicks >= due - _jitterTicks;
    }

    internal void MarkAdmitted(long timestampTicks)
    {
        if (_index < 0) { _originTicks = timestampTicks; _index = 0; return; }
        var due = _originTicks + (_index + 1) * TimeSpan.TicksPerSecond / _frameRate;
        if (timestampTicks >= due + _intervalTicks) { _originTicks = timestampTicks; _index = 0; }
        else _index++;
    }
}
