using System.Reflection;
using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;

internal static class EncoderRotationChecks
{
    public static void Timeout() => Check(timeout: true);
    public static void ClosedEncoderFailure() => Check(timeout: false);
    public static void CompletedAtTimeout() => Check(timeout: false, lateFault: true);
    public static void RecordingFailureAtTimeout() => Check(timeout: false, lateFault: true, completedSlot: true);
    public static void TimerDeferral() => CheckTimer(prolonged: false);
    public static void TimerStallLimit() => CheckTimer(prolonged: true);
    public static void RotationWhileWaiting()
    {
        using var device = new CaptureDevice();
        using var capture = new EmptyCapture();
        using var source = new SegmentFrameSource(TimeSpan.Zero);
        using var replacement = new SegmentFrameSource(TimeSpan.FromSeconds(2));
        var recorder = new RollingRecorder(device, capture, new Display(0, "test", 1920, 1080),
            new JsonLog(), new RecorderStats());
        var previous = new TaskCompletionSource<Segment>(TaskCreationOptions.RunContinuationsAsynchronously);
        var current = new TaskCompletionSource<Segment>(TaskCreationOptions.RunContinuationsAsynchronously);
        var next = new TaskCompletionSource<Segment>(TaskCreationOptions.RunContinuationsAsynchronously);
        var encodes = (List<Task<Segment>>)Field(recorder, "_encodes");
        encodes.Add(previous.Task);
        encodes.Add(current.Task);
        SetField(recorder, "_current", source);
        SetField(recorder, "_currentEncode", current.Task);
        Task<Task<Segment>?>? rotation = null;
        var segment = new Segment("unused", TimeSpan.Zero, TimeSpan.FromSeconds(2));
        var gate = (SemaphoreSlim)Field(recorder, "_gate");
        try
        {
            rotation = (Task<Task<Segment>?>)typeof(RollingRecorder)
                .GetMethod("RotateAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(recorder, [TimeSpan.FromSeconds(1), true, false])!;
            if (!gate.Wait(0))
            {
                // End the pending rotation safely before reporting the lock failure.
                previous.SetException(new IOException("Injected encoder failure for test cleanup."));
                try { rotation.GetAwaiter().GetResult(); } catch (IOException) { }
                throw new InvalidOperationException("A waiting save blocked frame forwarding and timer rotation.");
            }
            try
            {
                // Complete the old encoder, then let a timer/another save win the
                // forwarding gate before this save's continuation can reacquire it.
                previous.SetResult(segment);
                source.Complete(TimeSpan.FromSeconds(2));
                encodes.Remove(previous.Task);
                encodes.Add(next.Task);
                SetField(recorder, "_current", replacement);
                SetField(recorder, "_currentEncode", next.Task);
            }
            finally { gate.Release(); }
            if (rotation.WaitAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult() is not null ||
                !ReferenceEquals(Field(recorder, "_current"), replacement) ||
                replacement.Frames.Completion.IsCompleted || replacement.EndTimestamp != TimeSpan.Zero ||
                recorder.Failure.IsCompleted || encodes.Count != 2)
                throw new InvalidOperationException("A waiting save rotated a newer source after its boundary was already closed.");
        }
        finally
        {
            previous.TrySetResult(segment);
            current.TrySetResult(segment);
            next.TrySetResult(segment);
            try { recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); }
            catch (IOException error) when (recorder.Failure.IsFaulted && ReferenceEquals(error.InnerException, recorder.Failure.Exception!.InnerException)) { }
        }
        if (Directory.Exists(recorder.BufferDirectory)) throw new InvalidOperationException("Competing rotation left its buffer behind.");
    }

    private static void CheckTimer(bool prolonged)
    {
        using var device = new CaptureDevice();
        using var capture = new EmptyCapture();
        using var events = new StringWriter();
        using var source = new SegmentFrameSource(TimeSpan.Zero);
        var recorder = new RollingRecorder(device, capture, new Display(0, "test", 1920, 1080),
            new JsonLog(events), new RecorderStats());
        var previous = new TaskCompletionSource<Segment>(TaskCreationOptions.RunContinuationsAsynchronously);
        var current = new TaskCompletionSource<Segment>(TaskCreationOptions.RunContinuationsAsynchronously);
        var encodes = (List<Task<Segment>>)Field(recorder, "_encodes");
        encodes.Add(previous.Task);
        encodes.Add(current.Task);
        SetField(recorder, "_current", source);
        SetField(recorder, "_currentEncode", current.Task);
        Exception? expected = null;
        try
        {
            var rotate = (Task<Task<Segment>?>)typeof(RollingRecorder)
                .GetMethod("RotateAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(recorder, [TimeSpan.FromSeconds(prolonged ? 15 : 3), true, true])!;
            if (prolonged)
            {
                try
                {
                    rotate.WaitAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
                    throw new InvalidOperationException("An indefinitely busy encoder bypassed the segment age bound.");
                }
                catch (IOException error) { expected = error; }
                if (!recorder.Failure.IsFaulted || capture.StopCount != 1)
                    throw new InvalidOperationException("A prolonged rotation stall did not stop recording.");
            }
            else
            {
                if (rotate.WaitAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult() is not null ||
                    recorder.Failure.IsCompleted || capture.StopCount != 0)
                    throw new InvalidOperationException("Busy timer rotation waited or stopped a healthy active encoder.");
                var gate = (SemaphoreSlim)Field(recorder, "_gate");
                if (!gate.Wait(0)) throw new InvalidOperationException("Deferred rotation blocked frame forwarding.");
                gate.Release();
                if (!events.ToString().Contains("segment_rotation_deferred"))
                    throw new InvalidOperationException("The deferred rotation was not logged.");
            }
            if (!ReferenceEquals(Field(recorder, "_current"), source) || source.EndTimestamp != TimeSpan.Zero ||
                source.Frames.Completion.IsCompleted || encodes.Count != 2)
                throw new InvalidOperationException("Busy rotation closed the active source or changed the encoder bound.");
        }
        finally
        {
            var segment = new Segment("unused", TimeSpan.Zero, TimeSpan.FromSeconds(1));
            previous.TrySetResult(segment);
            current.TrySetResult(segment);
            try { recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); }
            catch (IOException error) when (expected is not null && ReferenceEquals(error.InnerException, expected)) { }
        }
        if (Directory.Exists(recorder.BufferDirectory)) throw new InvalidOperationException("Timer deferral check left its buffer behind.");
    }

    private static void Check(bool timeout, bool lateFault = false, bool completedSlot = false)
    {
        using var device = new CaptureDevice();
        using var capture = new EmptyCapture();
        using var events = new StringWriter();
        using var source = new SegmentFrameSource(TimeSpan.Zero);
        var recorder = new RollingRecorder(device, capture, new Display(0, "test", 1920, 1080),
            new JsonLog(events), new RecorderStats());
        var previous = new TaskCompletionSource<Segment>(TaskCreationOptions.RunContinuationsAsynchronously);
        var current = new TaskCompletionSource<Segment>(TaskCreationOptions.RunContinuationsAsynchronously);
        var encodes = (List<Task<Segment>>)Field(recorder, "_encodes");
        encodes.Add(previous.Task);
        encodes.Add(current.Task);
        SetField(recorder, "_current", source);
        SetField(recorder, "_currentEncode", current.Task);
        var injected = new IOException("Injected closed encoder failure while a rotation waits.");
        Exception? expected = null;
        using var delayed = new DelayedContext();
        try
        {
            Task<Task<Segment>?> rotate;
            var previousContext = SynchronizationContext.Current;
            try
            {
                if (lateFault) SynchronizationContext.SetSynchronizationContext(delayed);
                rotate = (Task<Task<Segment>?>)typeof(RollingRecorder)
                    .GetMethod("RotateAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(recorder, [TimeSpan.FromSeconds(1), true, false])!;
            }
            finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
            if (rotate.IsCompleted || source.EndTimestamp != TimeSpan.Zero || encodes.Count != 2)
                throw new InvalidOperationException("Rotation did not wait with its current source open and two encoder sessions.");
            var gate = (SemaphoreSlim)Field(recorder, "_gate");
            var forwardingAvailable = gate.Wait(0);
            if (forwardingAvailable) gate.Release();
            if (lateFault)
            {
                // Hold the timed-out continuation, then complete the encoder before it runs.
                delayed.WaitForCallback();
                if (completedSlot)
                {
                    previous.SetResult(new Segment("unused", TimeSpan.Zero, TimeSpan.FromSeconds(1)));
                    typeof(RollingRecorder).GetMethod("Fault", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .Invoke(recorder, [injected]);
                }
                else previous.SetException(injected);
                delayed.RunCallback();
            }
            else if (!timeout) previous.SetException(injected);
            try { rotate.WaitAsync(TimeSpan.FromSeconds(4)).GetAwaiter().GetResult(); }
            catch (IOException error) { expected = error; }
            if (expected is not IOException failure ||
                !(timeout ? failure.InnerException is TimeoutException : ReferenceEquals(failure, injected)) ||
                source.EndTimestamp != TimeSpan.Zero || encodes.Count != 2)
                throw new InvalidOperationException("Failed admission changed the active source or encoder bound.");
            try { recorder.Failure.GetAwaiter().GetResult(); }
            catch (IOException error) when (ReferenceEquals(error, expected)) { }
            if (!recorder.Failure.IsFaulted || capture.StopCount != 1)
                throw new InvalidOperationException("Rotation failure did not report the original error and stop capture.");
            if (!forwardingAvailable)
                throw new InvalidOperationException("Encoder admission held the frame-forwarding gate while waiting.");
            try
            {
                recorder.SaveAsync(TimeSpan.FromSeconds(30), Path.Combine(recorder.BufferDirectory, "rejected.mp4"))
                    .GetAwaiter().GetResult();
                throw new InvalidOperationException("Recording accepted a save after encoder admission failed.");
            }
            catch (IOException error) when (ReferenceEquals(error, expected)) { }
        }
        finally
        {
            // These injected tasks have no native encoder resources or output files.
            var segment = new Segment("unused", TimeSpan.Zero, TimeSpan.FromSeconds(1));
            previous.TrySetResult(segment);
            current.TrySetResult(segment);
            try { recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); }
            catch (IOException error) when (expected is not null && ReferenceEquals(error.InnerException, expected)) { }
        }
        if (Directory.Exists(recorder.BufferDirectory))
            throw new InvalidOperationException("Encoder admission failure retained its buffer.");
    }

    private static object Field(object owner, string name) =>
        owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)!;

    private static void SetField(object owner, string name, object value) =>
        owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(owner, value);

    private sealed class DelayedContext : SynchronizationContext, IDisposable
    {
        private readonly ManualResetEventSlim _ready = new();
        private SendOrPostCallback? _callback;
        private object? _state;

        public override void Post(SendOrPostCallback callback, object? state)
        {
            _callback = callback;
            _state = state;
            _ready.Set();
        }

        public void WaitForCallback()
        {
            if (!_ready.Wait(TimeSpan.FromSeconds(4)))
                throw new TimeoutException("The rotation timeout did not schedule its continuation.");
        }

        public void RunCallback() => _callback!(_state);
        public void Dispose() => _ready.Dispose();
    }
}
