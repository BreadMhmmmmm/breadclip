using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using Windows.Graphics.Capture;

internal static class CaptureCadenceSmoke
{
    public static async Task RunAsync(string directory)
    {
        directory = Path.GetFullPath(directory);
        if (Directory.Exists(directory)) throw new IOException("Use a new evidence directory.");
        Directory.CreateDirectory(directory);
        var display = Displays.Enumerate().First(item => item.IsPrimary);
        var results = new List<object>();
        foreach (var mode in new[] { "production144", "legacy16ms", "production30", "production144-repeat" })
        {
            using var device = new CaptureDevice();
            using var log = File.CreateText(Path.Combine(directory, mode + ".jsonl"));
            var stats = new RecorderStats();
            var cap = mode == "production30" ? 30 : 144;
            using var capture = new WgcDisplayCapture(device.Device, display, stats, new JsonLog(log), cap);
            var session = (GraphicsCaptureSession)typeof(WgcDisplayCapture)
                .GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(capture)!;
            var before = CaptureSessionInterop.GetUpdateInterval(session);
            if (before is null) throw new PlatformNotSupportedException("MinUpdateInterval is unavailable on this Windows version.");
            var effective = mode == "legacy16ms"
                ? CaptureSessionInterop.SetUpdateInterval(session, TimeSpan.FromMilliseconds(16)) : before;
            if (mode.StartsWith("production144", StringComparison.Ordinal) &&
                effective!.Value.Ticks > TimeSpan.TicksPerSecond / cap)
                throw new InvalidOperationException("High-rate capture retained the native update throttle.");
            var clock = Stopwatch.StartNew();
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            var count = 0;
            TimeSpan? first = null;
            TimeSpan last = default;
            capture.Start();
            try
            {
                await foreach (var frame in capture.Frames.ReadAllAsync(stop.Token))
                {
                    using (frame)
                    {
                        first ??= frame.Timestamp;
                        last = frame.Timestamp;
                        count++;
                    }
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            finally { capture.Stop(); }
            if (count < 2 || first is null || last <= first.Value) throw new IOException("Insufficient live capture frames.");
            var rate = (count - 1) / (last - first.Value).TotalSeconds;
            if (rate > cap * 1.01) throw new InvalidOperationException("Capture admission exceeded its frame-rate cap.");
            var delivered = (long)typeof(RecorderStats).GetField("_captured",
                BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(stats)!;
            results.Add(new { mode, display.Name, beforeMs = before.Value.TotalMilliseconds,
                effectiveMs = effective?.TotalMilliseconds, cap, delivered, frames = count, rate, elapsedSeconds = clock.Elapsed.TotalSeconds });
            File.WriteAllText(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(results,
                new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"{mode}: update interval {before.Value.TotalMilliseconds:F3} -> {effective?.TotalMilliseconds:F3} ms; {delivered} delivered, {count} admitted frames; {rate:F1} admitted FPS. No encoding or audio.");
        }
    }
}
