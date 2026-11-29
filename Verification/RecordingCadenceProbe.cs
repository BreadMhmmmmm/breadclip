using System.Text.Json;
using InstantReplay.Poc.Platform;
using Vortice.MediaFoundation;

internal static class RecordingCadenceProbe
{
    internal static void Run(string path, string evidence)
    {
        using var runtime = new MediaFoundationRuntime();
        using var reader = MediaFactory.MFCreateSourceReaderFromURL(Path.GetFullPath(path), null);
        reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
        reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);
        using var type = reader.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0);
        var dimensions = type.GetUInt64(MediaTypeAttributeKeys.FrameSize);
        var fps = type.GetUInt64(MediaTypeAttributeKeys.FrameRate);
        var times = new List<long>(); var durations = new List<long>();
        while (true)
        {
            using var sample = reader.ReadSample(SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None, out _, out var flags, out _);
            if ((flags & SourceReaderFlag.Error) != 0) throw new InvalidDataException("Video sample read failed.");
            if (sample is not null) { times.Add(sample.SampleTime); durations.Add(sample.SampleDuration); }
            if ((flags & SourceReaderFlag.EndOfStream) != 0) break;
        }
        if (times.Count < 2) throw new InvalidDataException("Insufficient video samples.");
        var gaps = times.Zip(times.Skip(1), (a, b) => (b - a) / (double)TimeSpan.TicksPerMillisecond).ToArray();
        var ordered = gaps.Order().ToArray();
        var seconds = (times[^1] + durations[^1] - times[0]) / (double)TimeSpan.TicksPerSecond;
        var report = new
        {
            file = Path.GetFileName(path), width = dimensions >> 32, height = (uint)dimensions,
            declaredFps = (fps >> 32) / (double)(uint)fps, actualSamplesPerSecond = times.Count / seconds,
            samples = times.Count, seconds, p50GapMs = ordered[(int)(ordered.Length * .5)], p95GapMs = ordered[(int)(ordered.Length * .95)],
            p99GapMs = ordered[(int)(ordered.Length * .99)], maximumGapMs = ordered[^1],
            gapsOver25Ms = gaps.Count(gap => gap > 25), gapsOver50Ms = gaps.Count(gap => gap > 50), gapsOver100Ms = gaps.Count(gap => gap > 100),
            longestGaps = gaps.Select((gap, index) => new { seconds = times[index] / (double)TimeSpan.TicksPerSecond, gapMs = gap }).OrderByDescending(gap => gap.gapMs).Take(12),
            commonGaps = gaps.GroupBy(gap => Math.Round(gap, 1)).OrderByDescending(group => group.Count()).Take(10).Select(group => new { milliseconds = group.Key, count = group.Count() }),
            windows = times.GroupBy(time => (time - times[0]) / (10 * TimeSpan.TicksPerSecond)).Select(group => new { startSeconds = group.Key * 10, frames = group.Count(), samplesPerSecond = group.Count() / Math.Min(10, seconds - group.Key * 10) }),
            limits = "Compressed sample cadence; no playback or pixel decoding. Cannot distinguish static source content from skipped compositor frames."
        };
        Directory.CreateDirectory(evidence);
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(evidence, Path.GetFileNameWithoutExtension(path) + ".json"), json);
        Console.WriteLine($"{Path.GetFileName(path)}: {report.width}x{report.height}, declared {report.declaredFps:F2} FPS, actual {report.actualSamplesPerSecond:F2} samples/s; gaps p50/p95/p99/max {report.p50GapMs:F2}/{report.p95GapMs:F2}/{report.p99GapMs:F2}/{report.maximumGapMs:F2} ms; {report.gapsOver100Ms} gaps over 100 ms.");
    }
}
