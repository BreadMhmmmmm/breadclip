using System.Reflection;
using System.Threading.Channels;
using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;

internal static class EncoderFailureSmoke
{
    public static async Task RunAsync()
    {
        var display = Displays.Enumerate().FirstOrDefault(item => item.IsPrimary)
            ?? throw new InvalidOperationException("No primary display is available.");
        var directory = Path.Combine(Path.GetTempPath(), "InstantReplay-encoder-failure-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        CapturedFrame? first = null;
        CapturedFrame? second = null;
        CapturedFrame? queued = null;
        try
        {
            using var device = new CaptureDevice();
            var stats = new RecorderStats();
            using var capture = new WgcDisplayCapture(device.Device, display, stats, new JsonLog());
            capture.Start();
            first = await capture.Frames.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
            second = await capture.Frames.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
            queued = await capture.Frames.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
            capture.Stop();

            var source = new FaultFrameSource(first, second);
            first.Dispose(); // Force submission to fail after the encoder has read ahead.
            var encoder = VideoEncoders.Create(device, stats);
            var output = Path.Combine(directory, "failed.mp4");
            Exception? failure = null;
            try { await encoder.EncodeAsync(source, display, output); }
            catch (Exception error) { failure = error; }
            if (failure is null || source.Frames.Count != 0)
                throw new InvalidOperationException("The check did not reach frame submission failure.", failure);
            if (Directory.EnumerateFiles(directory).Any())
                throw new InvalidOperationException("Failed encoding left an output or partial file.");

            try
            {
                using var duplicate = second.DuplicateAt(second.Timestamp);
                throw new InvalidOperationException("Failed submission left the read-ahead frame owned by the encoder.");
            }
            catch (ObjectDisposedException) { }
            Console.WriteLine("PASS failed submission releases the read-ahead GPU frame and incomplete output");
            using var events = new StringWriter();
            using var queuedCapture = new QueuedFrameCapture(queued);
            var recorder = new RollingRecorder(device, queuedCapture, display, new JsonLog(events), stats);
            var injected = new IOException("Injected capture failure with a queued GPU frame.");
            try
            {
                typeof(RollingRecorder).GetMethod("Fault", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(recorder, [injected]);
                var forward = (Task)typeof(RollingRecorder).GetMethod("ForwardFramesAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(recorder, null)!;
                typeof(RollingRecorder).GetField("_forward", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(recorder, forward);
                try
                {
                    await forward.WaitAsync(TimeSpan.FromSeconds(3));
                    throw new InvalidOperationException("Frame forwarding ignored recording failure.");
                }
                catch (IOException error) when (ReferenceEquals(error, injected)) { }
                if (typeof(RollingRecorder).GetField("_nextSegment", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(recorder) is not 0)
                    throw new InvalidOperationException("Frame forwarding started an encoder after recording failed.");
                try
                {
                    using var duplicate = queued.DuplicateAt(queued.Timestamp);
                    throw new InvalidOperationException("Failed forwarding retained its queued capture frame.");
                }
                catch (ObjectDisposedException) { }
            }
            finally
            {
                try { await recorder.DisposeAsync(); }
                catch (IOException error) when (ReferenceEquals(error.InnerException, injected)) { }
            }
            if (Directory.Exists(recorder.BufferDirectory)) throw new InvalidOperationException("Failed forwarding retained its buffer.");
            Console.WriteLine("PASS recording failure releases queued GPU frames without opening another encoder");
        }
        finally
        {
            first?.Dispose();
            second?.Dispose();
            queued?.Dispose();
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class QueuedFrameCapture : ICaptureSource
    {
        private readonly Channel<CapturedFrame> _frames = Channel.CreateBounded<CapturedFrame>(1);
        public QueuedFrameCapture(CapturedFrame frame)
        {
            _frames.Writer.TryWrite(frame);
            EndTimestamp = frame.Timestamp + TimeSpan.FromSeconds(1.0 / 30);
        }
        public CaptureClock Clock { get; } = new();
        public ChannelReader<CapturedFrame> Frames => _frames.Reader;
        public TimeSpan StartTimestamp => TimeSpan.Zero;
        public TimeSpan EndTimestamp { get; }
        public TimeSpan CurrentTimestamp => EndTimestamp;
        public void Start() => Clock.Start();
        public void Stop() => _frames.Writer.TryComplete();
        public void Dispose()
        {
            Stop();
            while (_frames.Reader.TryRead(out var frame)) frame.Dispose();
        }
    }

    private sealed class FaultFrameSource : IFrameSource
    {
        private readonly Channel<CapturedFrame> _frames = Channel.CreateBounded<CapturedFrame>(2);
        public FaultFrameSource(CapturedFrame first, CapturedFrame second)
        {
            StartTimestamp = first.Timestamp;
            EndTimestamp = second.Timestamp + TimeSpan.FromSeconds(1.0 / 30);
            _frames.Writer.TryWrite(first);
            _frames.Writer.TryWrite(second);
            _frames.Writer.TryComplete();
        }

        public ChannelReader<CapturedFrame> Frames => _frames.Reader;
        public TimeSpan StartTimestamp { get; }
        public TimeSpan EndTimestamp { get; }
    }
}
