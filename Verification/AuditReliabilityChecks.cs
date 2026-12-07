using System.Runtime.InteropServices;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;

internal static class AuditReliabilityChecks
{
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }

    internal static void LogRotation()
    {
        using var fixture = new Fixture();
        var path = Path.Combine(fixture.Root, "recorder.jsonl");
        File.WriteAllText(path, new string('x', 5000) + "\n");
        using (var writer = new RotatingLogWriter(path, 4096))
        {
            Require(new FileInfo(path).Length == 0 && new FileInfo(writer.PreviousPath).Length == 5001, "An oversized log was not rotated intact at startup.");
            var log = new JsonLog(writer);
            for (var i = 0; i < 400; i++) log.Info("entry", new { i, text = "é" });
            Require(log.WriteFailure is null, "Rotation surfaced a write failure.");
            Require(new FileInfo(path).Length < 4096 + 256 && new FileInfo(writer.PreviousPath).Length < 4096 + 256, "The log exceeded its bound.");
        }
        var numbers = File.ReadLines(RotatingLogWriter.PreviousPathFor(path)).Concat(File.ReadLines(path))
            .Select(line => System.Text.Json.JsonDocument.Parse(line).RootElement.GetProperty("data").GetProperty("i").GetInt32()).ToArray();
        Require(numbers[^1] == 399 && numbers.Zip(numbers.Skip(1)).All(pair => pair.Second == pair.First + 1), "Rotation lost, split or reordered entries.");

        // A reader that blocks renaming must not stop logging.
        var locked = Path.Combine(fixture.Root, "locked.jsonl");
        using var blocked = new RotatingLogWriter(locked, 64);
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            for (var i = 0; i < 10; i++) blocked.WriteLine(new string('a', 40));
        Require(new FileInfo(locked).Length == 10 * (40 + Environment.NewLine.Length), "A locked log dropped entries.");
    }

    internal static void DeviceLoss()
    {
        foreach (var code in new[] { 0x88890004, 0x88890010, 0x88890026 })
            Require(WasapiPcmBuffer.IsDeviceLoss(new COMException("lost", unchecked((int)code))), $"0x{code:X} was not treated as a reconnectable loss.");
        Require(!WasapiPcmBuffer.IsDeviceLoss(new COMException("denied", unchecked((int)0x80070005))) &&
            !WasapiPcmBuffer.IsDeviceLoss(new IOException("disk full")), "An unrelated failure would be retried forever.");
    }

    // Opens the default microphone briefly. PCM stays in a temporary fixture and is deleted.
    internal static async Task MicrophoneReconnectAsync()
    {
        using var fixture = new Fixture();
        var clock = new CaptureClock(); clock.Start();
        await using var capture = new WasapiPcmBuffer(fixture.Root, clock, new JsonLog(TextWriter.Null), microphone: true);
        capture.Start();
        await Task.Delay(1500);
        var unplugged = true;
        var changed = capture.AvailabilityChanged;
        var lostAt = clock.Now;
        capture.FaultInjection = () => Volatile.Read(ref unplugged) ? new COMException("Injected disconnect", unchecked((int)0x88890004)) : null;
        await changed.WaitAsync(TimeSpan.FromSeconds(3));
        Require(capture.Interruption is not null && !capture.Failure.IsCompleted, "A disconnect became a permanent failure.");
        using (var during = await capture.SnapshotAsync(clock.Now, clock.Now).WaitAsync(TimeSpan.FromSeconds(3)))
            Require(during.Segments.Sum(segment => segment.ByteCount) > 0, "Saving while disconnected lost the earlier microphone audio.");
        await Task.Delay(2500);
        changed = capture.AvailabilityChanged;
        Volatile.Write(ref unplugged, false);
        await changed.WaitAsync(WasapiPcmBuffer.ReconnectInterval + TimeSpan.FromSeconds(3));
        var returnedAt = clock.Now;
        Require(capture.Interruption is null, "The microphone did not report its return.");
        await Task.Delay(2000);
        using (var after = await capture.SnapshotAsync(clock.Now, clock.Now).WaitAsync(TimeSpan.FromSeconds(3)))
        {
            Require(after.Segments[0].Start == TimeSpan.Zero, "Reconnecting discarded the earlier microphone audio.");
            var end = after.Segments.Max(segment => segment.End);
            Require(end > returnedAt + TimeSpan.FromSeconds(1) && end <= clock.Now + TimeSpan.FromMilliseconds(250),
                $"Audio after reconnecting is misplaced: ends {end}, returned {returnedAt}, now {clock.Now}.");
        }
        // Stopping while disconnected must be prompt and clean.
        changed = capture.AvailabilityChanged;
        Volatile.Write(ref unplugged, true);
        await changed.WaitAsync(TimeSpan.FromSeconds(3));
        var stop = System.Diagnostics.Stopwatch.StartNew();
        await capture.StopAsync().WaitAsync(TimeSpan.FromSeconds(3));
        Require(stop.ElapsedMilliseconds < 1000, $"Stopping while disconnected took {stop.ElapsedMilliseconds} ms.");
        Console.WriteLine($"PASS microphone reconnect: lost at {lostAt.TotalSeconds:F2}s, returned at {returnedAt.TotalSeconds:F2}s, history kept, stopped in {stop.ElapsedMilliseconds} ms while disconnected.");
    }
}
