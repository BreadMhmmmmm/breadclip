using System.Reflection;
using System.Text.Json;
using System.Threading.Channels;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Muxing;
using InstantReplay.Poc.Platform;
using Vortice.MediaFoundation;

internal static class RollingTimingSmoke
{
    public static async Task RunAsync(string directory)
    {
        directory = Path.GetFullPath(directory);
        if (Directory.Exists(directory) || File.Exists(directory)) throw new IOException("Use a new evidence directory.");
        Directory.CreateDirectory(directory);
        using var writer = new StreamWriter(Path.Combine(directory, "recorder.jsonl")) { AutoFlush = true };
        var log = new JsonLog(writer);
        var display = Displays.Enumerate().First(item => item.IsPrimary);
        using var device = new CaptureDevice();
        using var live = new WgcDisplayCapture(device.Device, display, new RecorderStats(), log);
        live.Start();
        using var seed = await live.Frames.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        live.Stop();
        using var capture = new TimedCapture(seed);
        var recorder = new RollingRecorder(device, capture, display, log, new RecorderStats(), 144);
        var bufferDirectory = recorder.BufferDirectory;
        try
        {
            recorder.Start();
            // Wait for the finite fixture to reach the real segment source before stopping.
            var forward = (Task)typeof(RollingRecorder).GetField("_forward", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(recorder)!;
            await forward.WaitAsync(TimeSpan.FromSeconds(10));
            // Rotate deterministically instead of depending on wall-clock scheduling.
            var timer = (CancellationTokenSource)typeof(RollingRecorder)
                .GetField("_stopTimer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(recorder)!;
            timer.Cancel();
            var rotate = typeof(RollingRecorder).GetMethod("RotateAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
            foreach (var boundary in new[] { 3, 6 })
            {
                var rotation = (Task<Task<Segment>?>)rotate.Invoke(recorder, [TimeSpan.FromSeconds(boundary), true, false])!;
                var completed = await rotation.WaitAsync(TimeSpan.FromSeconds(15));
                if (completed is null) throw new InvalidDataException("A scripted rotation did not close a segment.");
                await completed.WaitAsync(TimeSpan.FromSeconds(15));
            }
            await recorder.StopAsync().WaitAsync(TimeSpan.FromSeconds(15));
            var buffer = (SegmentBuffer)typeof(RollingRecorder).GetField("_buffer", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(recorder)!;
            using var lease = buffer.Snapshot(capture.EndTimestamp, TimeSpan.FromSeconds(30));
            var segments = lease.Segments.ToArray();
            if (segments.Length != 3 || segments[0].End != TimeSpan.FromSeconds(3) ||
                segments[1].Start != segments[0].End || segments[1].End != TimeSpan.FromSeconds(6) ||
                segments[2].Start != segments[1].End || segments[2].End != capture.EndTimestamp)
                throw new InvalidDataException("Scripted segment boundaries contain a gap or overlap.");
            var sources = Directory.CreateDirectory(Path.Combine(directory, "sources")).FullName;
            for (var index = 0; index < segments.Length; index++)
            {
                var copy = Path.Combine(sources, $"{index:D6}.mp4");
                File.Copy(segments[index].Path, copy);
                segments[index] = segments[index] with { Path = copy };
            }
            var actual = segments.SelectMany(segment => ReadTimes(segment.Path)
                .Select(time => (segment.Start + time).TotalSeconds)).ToArray();
            var expectedFrames = TimedCapture.Times.Select(time => time.TotalSeconds).Concat([3.0, 6.0]).ToArray();
            File.WriteAllText(Path.Combine(directory, "source-timing.json"), JsonSerializer.Serialize(new
            {
                startSeconds = segments[0].Start.TotalSeconds, endSeconds = segments[^1].End.TotalSeconds,
                expectedSeconds = expectedFrames, actualSeconds = actual
            }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"Recording origin: {segments[0].Start.TotalSeconds:F3} s; reconstructed frame times: {string.Join(", ", actual.Select(time => time.ToString("F3")))} s");
            if (actual.Length != expectedFrames.Length || actual.Where((time, index) =>
                Math.Abs(time - expectedFrames[index]) > 0.001).Any())
                throw new InvalidDataException("Rolling segment metadata shifted a frame at startup or handoff.");

            // Synthetic tones in all three segments must move with the video origin.
            // Nothing is played through the user's speakers.
            var format = new AudioPcmFormat(48000, 2);
            var pcm = new byte[format.AverageBytesPerSecond * 9];
            foreach (var second in new[] { 1, 4, 7 })
                AudioLoopbackSmoke.CreateTone(350).CopyTo(pcm, format.AverageBytesPerSecond * second);
            var pcmPath = Path.Combine(directory, "tone.pcm");
            File.WriteAllBytes(pcmPath, pcm);
            var audio = new AudioSegment(pcmPath, TimeSpan.Zero, capture.EndTimestamp, pcm.Length);
            var replay = Path.Combine(directory, "replay.mp4");
            await Mp4Remuxer.SaveAsync(segments, [audio], format, replay);
            var exported = ReadTimes(replay).Select(time => (time + segments[0].Start).TotalSeconds).ToArray();
            if (exported.Length != expectedFrames.Length || exported.Where((time, index) =>
                Math.Abs(time - expectedFrames[index]) > 0.001).Any())
                throw new InvalidDataException("Export shifted a video timestamp across a handoff.");
            MediaFactory.MFStartup().CheckError();
            double[] onsets;
            try { onsets = AvMarkerInspector.FindOnsets(replay, audio: true).ToArray(); }
            finally { MediaFactory.MFShutdown().CheckError(); }
            var expectedAudio = new[] { 1, 4, 7 }.Select(second => second - segments[0].Start.TotalSeconds).ToArray();
            if (onsets.Length != expectedAudio.Length || onsets.Where((time, index) =>
                Math.Abs(time - expectedAudio[index]) > 0.05).Any())
                throw new InvalidDataException("Export audio shifted across a segment handoff.");
            File.WriteAllText(Path.Combine(directory, "export-timing.json"), JsonSerializer.Serialize(new
            {
                expectedRecordingVideoSeconds = expectedFrames, actualRecordingVideoSeconds = exported,
                expectedClipAudioSeconds = expectedAudio, actualClipAudioSeconds = onsets
            }, new JsonSerializerOptions { WriteIndented = true }));
            Mp4Inspector.Inspect(replay, expectAudio: true, maximumFrameRate: 144);
            await RemuxChecks.RunAsync(sources);
            await CheckSaveAudioSpanAsync(device, display, seed, segments[0].Path, directory, log);
            await CheckSaveRetentionAsync(device, display, seed, segments[0].Path, directory, log);
            Console.WriteLine($"PASS delayed origin and two segment handoffs preserve video timestamps; synthetic AAC onsets {string.Join(", ", onsets.Select(time => time.ToString("F4")))} s. No audio playback.");
        }
        finally
        {
            await recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(15));
            if (Directory.Exists(bufferDirectory)) throw new IOException("Timing check left its rolling buffer behind.");
        }
    }

    private static async Task CheckSaveAudioSpanAsync(CaptureDevice device, Display display, CapturedFrame seed,
        string segmentPath, string directory, JsonLog log)
    {
        using var capture = new TimedCapture(seed, TimeSpan.FromSeconds(2.9));
        await using var recorder = new RollingRecorder(device, capture, display, log, new RecorderStats(), 144);
        var buffer = (SegmentBuffer)typeof(RollingRecorder).GetField("_buffer", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(recorder)!;
        var audio = (WasapiPcmBuffer?)typeof(RollingRecorder).GetField("_audio", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(recorder) ?? throw new InvalidOperationException("Audio-span fixture needs an available playback endpoint.");
        var audioBuffer = (AudioSegmentBuffer)typeof(WasapiPcmBuffer)
            .GetField("_buffer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(audio)!;
        // Run only the existing audio write/barrier worker. No loopback or playback.
        var worker = (Task)typeof(WasapiPcmBuffer).GetMethod("ProcessAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(audio, null)!;
        typeof(WasapiPcmBuffer).GetField("_writer", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(audio, worker);
        var owned = Path.Combine(buffer.DirectoryPath, "extended.mp4");
        File.Copy(segmentPath, owned);
        // The source packet span is 2.75 seconds. Its shifted metadata models a
        // save at 2.9 seconds whose rotation finishes at 5.5 seconds.
        buffer.Add(new Segment(owned, TimeSpan.FromSeconds(2.75), TimeSpan.FromSeconds(5.5)));
        var pcm = new byte[audio.Format.AverageBytesPerSecond * 6];
        AudioLoopbackSmoke.CreateTone(350, audio.Format).CopyTo(pcm, audio.Format.AverageBytesPerSecond * 4);
        audioBuffer.Append(new AudioPacket(TimeSpan.Zero, pcm));
        var replay = Path.Combine(directory, "save-audio-span.mp4");
        var saved = await recorder.SaveAsync(TimeSpan.FromSeconds(30), replay);
        MediaFactory.MFStartup().CheckError();
        double[] onsets;
        try { onsets = AvMarkerInspector.FindOnsets(replay, audio: true).ToArray(); }
        finally { MediaFactory.MFShutdown().CheckError(); }
        const double expected = 1.25; // Tone at 4.0, saved video starts at 2.75.
        File.WriteAllText(Path.Combine(directory, "save-audio-span.json"), JsonSerializer.Serialize(new
        {
            requestedEndSeconds = 2.9, videoStartSeconds = 2.75, videoEndSeconds = 5.5,
            expectedAudioOnsetSeconds = expected, actualAudioOnsetsSeconds = onsets,
            saved.VideoDuration, saved.AudioDuration, saved.SynthesizedAudioSilence
        }, new JsonSerializerOptions { WriteIndented = true }));
        if (onsets.Length != 1 || Math.Abs(onsets[0] - expected) > 0.05 ||
            Math.Abs(saved.VideoDuration.TotalSeconds - 2.75) > 0.001)
            throw new InvalidDataException("Save audio did not cover the selected video span across an audio segment boundary.");
        Mp4Inspector.Inspect(replay, expectAudio: true, maximumFrameRate: 144);
        await recorder.DisposeAsync();
        if (Directory.Exists(buffer.DirectoryPath)) throw new IOException("Audio-span check left its buffer behind.");
        Console.WriteLine($"PASS save audio covers extended video span; AAC onset {onsets[0]:F4} s; no audio playback.");
    }

    private static async Task CheckSaveRetentionAsync(CaptureDevice device, Display display, CapturedFrame seed,
        string segmentPath, string directory, JsonLog log)
    {
        using var capture = new TimedCapture(seed, TimeSpan.FromSeconds(600));
        await using var recorder = new RollingRecorder(device, capture, display, log, new RecorderStats(), 144);
        object Field(object owner, string name) => owner.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)!;
        var buffer = (SegmentBuffer)Field(recorder, "_buffer");
        var audio = (WasapiPcmBuffer)Field(recorder, "_audio");
        var audioBuffer = (AudioSegmentBuffer)Field(audio, "_buffer");
        var worker = (Task)typeof(WasapiPcmBuffer).GetMethod("ProcessAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(audio, null)!;
        typeof(WasapiPcmBuffer).GetField("_writer", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(audio, worker);
        var owned = Path.Combine(buffer.DirectoryPath, "retained.mp4");
        File.Copy(segmentPath, owned);
        var retained = new Segment(owned, TimeSpan.FromSeconds(303), TimeSpan.FromSeconds(305.75));
        buffer.Add(retained);
        audioBuffer.Append(new AudioPacket(TimeSpan.FromSeconds(303), new byte[audio.Format.AverageBytesPerSecond / 2]));
        var pending = new TaskCompletionSource<Segment>(TaskCreationOptions.RunContinuationsAsynchronously);
        ((List<Task<Segment>>)Field(recorder, "_encodes")).Add(pending.Task);
        var output = Path.Combine(directory, "save-retention.mp4");
        Task<RemuxResult>? save = null;
        try
        {
            save = recorder.SaveAsync(TimeSpan.FromMinutes(5), output);
            if (save.IsCompleted) throw new InvalidOperationException("Save did not wait for the pending encoder.");
            // The leased PCM file keeps growing before it expires. The save must
            // include this later tone, not just the initially leased silent prefix.
            audioBuffer.Append(new AudioPacket(TimeSpan.FromSeconds(303.5), AudioLoopbackSmoke.CreateTone(350, audio.Format)));
            var newer = Path.Combine(buffer.DirectoryPath, "newer.mp4");
            File.WriteAllText(newer, "retention fixture; outside the selected window");
            buffer.Add(new Segment(newer, TimeSpan.FromSeconds(609), TimeSpan.FromSeconds(612)));
            audioBuffer.Append(new AudioPacket(TimeSpan.FromSeconds(609), new byte[audio.Format.BlockAlign * 480]));
            if (!File.Exists(owned) || !File.Exists(Path.Combine(buffer.DirectoryPath, "audio-000101.pcm")))
                throw new InvalidOperationException("Retention deleted a pending save's source files.");
            pending.SetResult(retained);
            var saved = await save.WaitAsync(TimeSpan.FromSeconds(15));
            MediaFactory.MFStartup().CheckError();
            double[] onsets;
            try { onsets = AvMarkerInspector.FindOnsets(output, audio: true).ToArray(); }
            finally { MediaFactory.MFShutdown().CheckError(); }
            File.WriteAllText(Path.Combine(directory, "save-retention.json"), JsonSerializer.Serialize(new
            {
                expectedAudioOnsetSeconds = 0.5, actualAudioOnsetsSeconds = onsets,
                saved.VideoDuration, saved.AudioDuration, saved.SynthesizedAudioSilence
            }, new JsonSerializerOptions { WriteIndented = true }));
            if (Math.Abs(saved.VideoDuration.TotalSeconds - 2.75) > 0.001 ||
                onsets.Length != 1 || Math.Abs(onsets[0] - 0.5) > 0.05)
                throw new InvalidDataException("Pending save lost video or audio appended after its initial retention pin.");
            Mp4Inspector.Inspect(output, expectAudio: true, maximumFrameRate: 144);
            if (File.Exists(owned) || File.Exists(Path.Combine(buffer.DirectoryPath, "audio-000101.pcm")))
                throw new InvalidOperationException("Completed save retained expired source files.");
        }
        finally
        {
            pending.TrySetResult(retained);
            if (save is not null) await save.WaitAsync(TimeSpan.FromSeconds(15));
            await recorder.DisposeAsync();
        }
        if (Directory.Exists(buffer.DirectoryPath)) throw new IOException("Retention check left its buffer behind.");
        Console.WriteLine("PASS pending save survives video/audio expiry and includes audio appended after pinning; no playback.");
    }

    private static TimeSpan[] ReadTimes(string path)
    {
        MediaFactory.MFStartup().CheckError();
        try
        {
            using var reader = MediaFactory.MFCreateSourceReaderFromURL(path, null);
            var times = new List<TimeSpan>();
            while (true)
            {
                using var sample = reader.ReadSample(SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None,
                    out _, out var flags, out _);
                if ((flags & SourceReaderFlag.Error) != 0) throw new InvalidDataException("Video packet read failed.");
                if (sample is not null) times.Add(TimeSpan.FromTicks(sample.SampleTime));
                if ((flags & SourceReaderFlag.EndOfStream) != 0) break;
            }
            return times.ToArray();
        }
        finally { MediaFactory.MFShutdown().CheckError(); }
    }

    private sealed class TimedCapture : ICaptureSource
    {
        public static readonly TimeSpan[] Times = [TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)];
        private readonly Channel<CapturedFrame> _frames = Channel.CreateBounded<CapturedFrame>(Times.Length);
        private readonly TimeSpan? _fixedCurrent;
        public TimedCapture(CapturedFrame seed, TimeSpan? fixedCurrent = null)
        {
            _fixedCurrent = fixedCurrent;
            foreach (var time in Times) _frames.Writer.TryWrite(seed.DuplicateAt(time));
            _frames.Writer.TryComplete();
        }
        public ChannelReader<CapturedFrame> Frames => _frames.Reader;
        public CaptureClock Clock { get; } = new();
        public TimeSpan StartTimestamp => TimeSpan.Zero;
        public TimeSpan EndTimestamp => TimeSpan.FromSeconds(9);
        public TimeSpan CurrentTimestamp => _fixedCurrent ?? Clock.Now;
        public void Start() => Clock.Start();
        public void Stop() { }
        public void Dispose() { while (_frames.Reader.TryRead(out var frame)) frame.Dispose(); }
    }
}
