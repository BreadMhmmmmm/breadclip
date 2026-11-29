using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using Vortice.MediaFoundation;

internal static class EncoderSetupProfile
{
    private sealed record Trial(int Index, bool Warmup, long StartedQpc, long EndedQpc, string Encoder, double SetupMs, double FinalizeMs,
        double ReleaseMs, double WallMs, Dictionary<string, double> StagesMs, long Bytes, int Samples);

    public static async Task RunAsync(string directory)
    {
        using var mediaFoundation = new MediaFoundationRuntime();
        var progress = new JsonLog();
        directory = Path.GetFullPath(directory);
        if (Directory.Exists(directory) || File.Exists(directory)) throw new IOException("Use a new evidence directory.");
        Directory.CreateDirectory(directory);
        var display = Displays.Enumerate().First(item => item.IsPrimary);
        var core = typeof(MediaFoundationSinkWriterEncoder).Assembly.Location;
        using (var input = File.OpenRead(core))
            Write(directory, "run.json", new { startedUtc = DateTimeOffset.UtcNow,
                display = new { display.Name, display.Width, display.Height },
                core, sha256 = Convert.ToHexString(SHA256.HashData(input)), processId = Environment.ProcessId,
                qpcFrequency = Stopwatch.Frequency, cap = 144,
                mediaFoundationLifetime = "Whole profile run, matching the rolling recorder's platform reference",
                pairs = 40, sessionsPerPair = 2, framesPerSession = 6,
                limits = "Repeated frozen GPU frame with synthetic timestamps; initialization/drain stress, not live gameplay, image quality, or hardware encode latency." });
        using var device = new CaptureDevice();
        using var capture = new WgcDisplayCapture(device.Device, display, new RecorderStats(), new JsonLog());
        capture.Start();
        using var seed = await capture.Frames.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        capture.Stop();
        var results = new List<Trial>();
        using var events = new StreamWriter(Path.Combine(directory, "trials.jsonl")) { AutoFlush = true };
        for (var pair = 0; pair < 40; pair++)
        {
            var first = pair * 2;
            // Match the recorder's two-session bound; isolate native setup/drain from live capture.
            var trials = await Task.WhenAll(Task.Run(() => EncodeAsync(first)), Task.Run(() => EncodeAsync(first + 1)));
            foreach (var trial in trials)
            {
                results.Add(trial);
                events.WriteLine(JsonSerializer.Serialize(trial));
            }
            if (pair % 10 == 9) Console.WriteLine($"Encoder setup/drain profile: {results.Count}/80 sessions complete.");
        }
        var measured = results.Where(trial => !trial.Warmup).ToArray();
        if (measured.Select(trial => trial.Encoder).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 1)
            throw new InvalidOperationException("The profile mixed encoder implementations.");
        Write(directory, "summary.json", new
        {
            sessions = measured.Length, warmupSessions = 2, encoder = measured[0].Encoder,
            setup = Distribution(measured.Select(trial => trial.SetupMs)),
            finalize = Distribution(measured.Select(trial => trial.FinalizeMs)),
            release = Distribution(measured.Select(trial => trial.ReleaseMs)),
            wall = Distribution(measured.Select(trial => trial.WallMs)),
            bytes = Distribution(measured.Select(trial => (double)trial.Bytes)),
            setupsOverOneSecond = measured.Count(trial => trial.SetupMs >= 1000),
            finalizationsOverOneSecond = measured.Count(trial => trial.FinalizeMs >= 1000)
        });
        // Compressed packet invariants are checked for every clip; fully decode representative ends.
        foreach (var index in new[] { 2, 79 })
            Mp4Inspector.Inspect(Path.Combine(directory, $"{index:D3}.mp4"), expectAudio: false, maximumFrameRate: 144);
        Console.WriteLine("PASS 80 hardware-encoder sessions; six positive-duration samples per clip; representative clips fully decoded.");

        async Task<Trial> EncodeAsync(int index)
        {
            using var source = new FrozenSource(seed);
            var encoder = VideoEncoders.Create(device, new RecorderStats(), 144);
            var path = Path.Combine(directory, $"{index:D3}.mp4");
            var startedQpc = Stopwatch.GetTimestamp();
            progress.Info("encoder_trial_started", new { trial = index });
            await encoder.EncodeAsync(source, display, path);
            var endedQpc = Stopwatch.GetTimestamp();
            progress.Info("encoder_trial_completed", new { trial = index,
                setupMs = encoder.SetupTime.TotalMilliseconds,
                finalizationMs = encoder.FinalizationTime.TotalMilliseconds,
                releaseMs = encoder.WriterReleaseTime.TotalMilliseconds });
            var wall = Stopwatch.GetElapsedTime(startedQpc, endedQpc).TotalMilliseconds;
            var samples = CountSamples(path);
            if (samples != FrozenSource.FrameCount) throw new InvalidDataException("Profiling lost or duplicated an input frame.");
            return new Trial(index, index < 2, startedQpc, endedQpc, encoder.Description, encoder.SetupTime.TotalMilliseconds,
                encoder.FinalizationTime.TotalMilliseconds, encoder.WriterReleaseTime.TotalMilliseconds, wall,
                new Dictionary<string, double>(encoder.SetupStagesMs), new FileInfo(path).Length, samples);
        }
    }

    private static object Distribution(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return new { mean = sorted.Average(), median = sorted[sorted.Length / 2],
            p95 = sorted[(int)Math.Ceiling(sorted.Length * .95) - 1], maximum = sorted[^1] };
    }

    private static int CountSamples(string path)
    {
        MediaFactory.MFStartup().CheckError();
        try
        {
            using var reader = MediaFactory.MFCreateSourceReaderFromURL(path, null);
            reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
            reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);
            var count = 0;
            while (true)
            {
                using var sample = reader.ReadSample(SourceReaderIndex.FirstVideoStream,
                    SourceReaderControlFlag.None, out _, out var flags, out _);
                if ((flags & SourceReaderFlag.Error) != 0) throw new InvalidDataException("Profile video read failed.");
                if (sample is not null)
                {
                    if (sample.SampleDuration <= 0) throw new InvalidDataException("Profile video contains a nonpositive sample duration.");
                    count++;
                }
                if ((flags & SourceReaderFlag.EndOfStream) != 0) return count;
            }
        }
        finally { MediaFactory.MFShutdown().CheckError(); }
    }

    private static void Write(string directory, string name, object value) => File.WriteAllText(Path.Combine(directory, name),
        JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));

    private sealed class FrozenSource : IFrameSource, IDisposable
    {
        public const int FrameCount = 6;
        private readonly Channel<CapturedFrame> _frames = Channel.CreateBounded<CapturedFrame>(FrameCount);
        public FrozenSource(CapturedFrame seed)
        {
            for (var index = 0; index < FrameCount; index++)
                _frames.Writer.TryWrite(seed.DuplicateAt(TimeSpan.FromSeconds(index / 30.0)));
            _frames.Writer.TryComplete();
        }
        public ChannelReader<CapturedFrame> Frames => _frames.Reader;
        public TimeSpan StartTimestamp => TimeSpan.Zero;
        public TimeSpan EndTimestamp => TimeSpan.FromSeconds(FrameCount / 30.0);
        public void Dispose() { while (_frames.Reader.TryRead(out var frame)) frame.Dispose(); }
    }
}
