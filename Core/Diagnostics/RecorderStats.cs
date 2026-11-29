using System.Diagnostics;

namespace InstantReplay.Poc.Diagnostics;

internal sealed class RecorderStats
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private long _captured;
    private long _dropped;
    private long _rateDrops;
    private long _queueDrops;
    private long _segmentBoundaryDrops;
    private long _submitted;
    private long _submissionTicks;
    internal long CaptureBacklogDrops => Interlocked.Read(ref _queueDrops) + Interlocked.Read(ref _segmentBoundaryDrops);

    public void Captured() => Interlocked.Increment(ref _captured);
    public void DroppedForRate() { Interlocked.Increment(ref _dropped); Interlocked.Increment(ref _rateDrops); }
    public void DroppedForBackpressure() { Interlocked.Increment(ref _dropped); Interlocked.Increment(ref _queueDrops); }
    public void DroppedForSegmentBoundary()
    {
        Interlocked.Increment(ref _dropped);
        Interlocked.Increment(ref _segmentBoundaryDrops);
    }
    public void Submitted(TimeSpan submissionTime)
    {
        Interlocked.Increment(ref _submitted);
        Interlocked.Add(ref _submissionTicks, submissionTime.Ticks);
    }

    public void Print(string? output, string encoder)
    {
        var captured = Interlocked.Read(ref _captured);
        var submitted = Interlocked.Read(ref _submitted);
        var duration = _clock.Elapsed.TotalSeconds;
        using var process = Process.GetCurrentProcess();
        var memory = process.WorkingSet64 / 1024.0 / 1024;
        Console.WriteLine($"Frames captured: {captured}");
        Console.WriteLine($"Frames dropped: {Interlocked.Read(ref _dropped)}");
        Console.WriteLine($"  Rate limit: {Interlocked.Read(ref _rateDrops)}, encoder backlog: {Interlocked.Read(ref _queueDrops)}, late at segment boundary: {Interlocked.Read(ref _segmentBoundaryDrops)}");
        Console.WriteLine($"Frames submitted to encoder: {submitted}");
        Console.WriteLine($"Capture frame rate: {captured / duration:F1} FPS");
        Console.WriteLine($"Encoder submission rate: {submitted / duration:F1} FPS");
        Console.WriteLine($"Average sink submission time: {(submitted == 0 ? 0 : TimeSpan.FromTicks(Interlocked.Read(ref _submissionTicks) / submitted).TotalMilliseconds):F2} ms");
        Console.WriteLine($"CPU use: {process.TotalProcessorTime.TotalSeconds / duration * 100:F1}% of one core");
        Console.WriteLine($"Process working set: {memory:F1} MiB");
        Console.WriteLine($"Encoder: {encoder}");
        if (output is not null) Console.WriteLine($"MP4 size: {new FileInfo(output).Length / 1024.0 / 1024:F1} MiB");
    }
}
