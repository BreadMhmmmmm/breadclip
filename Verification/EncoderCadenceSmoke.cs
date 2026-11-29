using System.Threading.Channels;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using Vortice.MediaFoundation;

internal static class EncoderCadenceSmoke
{
    public static async Task RunAsync(string directory)
    {
        directory = Path.GetFullPath(directory);
        if (Directory.Exists(directory)) throw new IOException("Use a new evidence directory.");
        Directory.CreateDirectory(directory);
        var display = Displays.Enumerate().First(item => item.IsPrimary);
        using var device = new CaptureDevice();
        using var capture = new WgcDisplayCapture(device.Device, display, new RecorderStats(), new JsonLog());
        capture.Start();
        using var seed = await capture.Frames.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        capture.Stop();
        using var source = new SparseSource(seed);
        var encoder = VideoEncoders.Create(device, new RecorderStats(), 144);
        var path = Path.Combine(directory, "sparse.mp4");
        await encoder.EncodeAsync(source, display, path);
        MediaFactory.MFStartup().CheckError();
        try
        {
            var actual = new List<(long Time, long Duration)>();
            using var reader = MediaFactory.MFCreateSourceReaderFromURL(path, null);
            reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
            reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);
            while (true)
            {
                using var sample = reader.ReadSample(SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None,
                    out _, out var flags, out _);
                if (sample is not null) actual.Add((sample.SampleTime, sample.SampleDuration));
                if ((flags & SourceReaderFlag.EndOfStream) != 0) break;
            }
            Console.WriteLine($"Encoder: {encoder.Description}; input: 4 irregularly timed frames plus a terminal frame at the 3-second endpoint; output: {actual.Count} samples.");
            if (actual.Count != SparseSource.Times.Length)
                throw new InvalidDataException("The encoder duplicated/dropped timed frames or retained the zero-duration terminal frame.");
            for (var index = 0; index < actual.Count; index++)
            {
                var start = SparseSource.Times[index];
                var end = index + 1 < actual.Count ? SparseSource.Times[index + 1] : source.EndTimestamp;
                if (Math.Abs(actual[index].Time - start.Ticks) > TimeSpan.TicksPerMillisecond ||
                    Math.Abs(actual[index].Duration - (end - start).Ticks) > TimeSpan.TicksPerMillisecond)
                    throw new InvalidDataException($"Frame {index} lost its original timestamp or duration.");
            }
            Console.WriteLine("PASS sparse input sample count, timestamps, and durations without frame-rate padding.");
        }
        finally { MediaFactory.MFShutdown().CheckError(); }
        Mp4Inspector.Inspect(path, false, maximumFrameRate: 144);
        try
        {
            // The fixture averages 4/3 FPS: valid below 144, invalid above a 1 FPS cap.
            Mp4Inspector.Inspect(path, false, maximumFrameRate: 1);
            throw new InvalidOperationException("The verifier ignored its maximum frame-rate bound.");
        }
        catch (InvalidDataException) { }
        var segments = Path.Combine(directory, "segments");
        Directory.CreateDirectory(segments);
        for (var index = 0; index < 3; index++) File.Copy(path, Path.Combine(segments, $"{index:D3}.mp4"));
        await RemuxChecks.RunAsync(segments);
    }

    private sealed class SparseSource : IFrameSource, IDisposable
    {
        public static readonly TimeSpan[] Times =
            [TimeSpan.Zero, TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)];
        private readonly Channel<CapturedFrame> _frames = Channel.CreateBounded<CapturedFrame>(Times.Length + 1);
        public SparseSource(CapturedFrame seed)
        {
            foreach (var time in Times) _frames.Writer.TryWrite(seed.DuplicateAt(time));
            _frames.Writer.TryWrite(seed.DuplicateAt(EndTimestamp));
            _frames.Writer.TryComplete();
        }
        public ChannelReader<CapturedFrame> Frames => _frames.Reader;
        public TimeSpan StartTimestamp => TimeSpan.Zero;
        public TimeSpan EndTimestamp => TimeSpan.FromSeconds(3);
        public void Dispose()
        {
            while (_frames.Reader.TryRead(out var frame)) frame.Dispose();
        }
    }
}
