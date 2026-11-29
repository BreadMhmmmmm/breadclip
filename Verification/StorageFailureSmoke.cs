using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;

internal static class StorageFailureSmoke
{
    public static async Task RunAsync()
    {
        var display = Displays.Enumerate().FirstOrDefault(item => item.IsPrimary)
            ?? throw new InvalidOperationException("No primary display is available.");
        using var events = new StringWriter();
        var log = new JsonLog(events);
        var stats = new RecorderStats();
        using var device = new CaptureDevice();
        using var capture = new WgcDisplayCapture(device.Device, display, stats, log);
        var recorder = new RollingRecorder(device, capture, display, log, stats);
        var directory = recorder.BufferDirectory;
        // File.Exists ignores directories: the second encoder can write its partial MP4,
        // but publishing the completed segment must fail against this occupied name.
        var blockedDestination = Path.Combine(directory, "000001.mp4");
        Directory.CreateDirectory(blockedDestination);
        IOException? expected = null;
        try
        {
            recorder.Start();
            try { await recorder.Failure.WaitAsync(TimeSpan.FromSeconds(15)); }
            catch (IOException error) { expected = error; }
            if (expected is null) throw new InvalidOperationException("The occupied segment destination did not stop recording.");
            if (!File.Exists(Path.Combine(directory, "000000.mp4")) || !Directory.Exists(blockedDestination))
                throw new InvalidOperationException("The check failed before its intended publication error.", expected);
            if (Directory.EnumerateFiles(directory, "000001.mp4.*.partial.mp4").Any())
                throw new InvalidOperationException("Publication failure left its incomplete MP4 behind.");
            try
            {
                await recorder.SaveAsync(TimeSpan.FromSeconds(30), Path.Combine(directory, "after-failure.mp4"));
                throw new InvalidOperationException("Recording accepted a save after publication failed.");
            }
            catch (IOException error) when (ReferenceEquals(error, expected)) { }
        }
        finally
        {
            try { await recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10)); }
            catch (IOException) when (expected is not null) { /* Stop reports the original encoding failure. */ }
        }
        if (Directory.Exists(directory)) throw new InvalidOperationException("Storage failure left the temporary buffer behind.");
        var entries = events.ToString();
        if (!entries.Contains("\"name\":\"rolling_failed\"", StringComparison.Ordinal) ||
            !entries.Contains("\"name\":\"capture_stopped\"", StringComparison.Ordinal))
            throw new InvalidOperationException("Storage failure was not logged with capture shutdown.");
        Console.WriteLine($"PASS segment publication failure ({expected!.HResult:X8}) stops capture and removes partial output and buffer");
    }
}
