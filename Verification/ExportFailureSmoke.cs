using System.Reflection;
using System.Security.Cryptography;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;

internal static class ExportFailureSmoke
{
    public static async Task RunAsync()
    {
        var display = Displays.Enumerate().FirstOrDefault(item => item.IsPrimary)
            ?? throw new InvalidOperationException("No primary display is available.");
        using var fixture = new Fixture();
        using var events = new StringWriter();
        var log = new JsonLog(events);
        var stats = new RecorderStats();
        using var device = new CaptureDevice();
        using var capture = new WgcDisplayCapture(device.Device, display, stats, log);
        var recorder = new RollingRecorder(device, capture, display, log, stats);
        var bufferDirectory = recorder.BufferDirectory;
        var output = Path.Combine(fixture.Root, "replay.mp4");
        var blocked = fixture.Child("blocked.mp4");
        try
        {
            var video = (SegmentBuffer)Field(recorder, "_buffer");
            var audioCapture = (WasapiPcmBuffer)Field(recorder, "_audio");
            var audio = (AudioSegmentBuffer)Field(audioCapture, "_buffer");
            // Exercise a nonempty audio lease even if the playback endpoint is idle.
            audio.Append(new AudioPacket(TimeSpan.Zero,
                new byte[audioCapture.Format.BlockAlign * (audioCapture.Format.SampleRate / 10)]));
            recorder.Start();
            await Task.Delay(TimeSpan.FromSeconds(5));

            IOException? publicationError = null;
            try
            {
                await recorder.SaveAsync(TimeSpan.FromSeconds(30), blocked)
                    .WaitAsync(TimeSpan.FromSeconds(15));
            }
            catch (IOException error) when (error.HResult == unchecked((int)0x800700B7))
            {
                publicationError = error;
            }
            if (publicationError is null)
                throw new InvalidOperationException("The occupied output did not fail at MP4 publication.");
            if (!Directory.Exists(blocked) || Directory.EnumerateFiles(fixture.Root, "*.partial.mp4").Any())
                throw new InvalidOperationException("Failed export changed its destination or left a partial MP4.");
            RequireHealthy(recorder);
            RequireNoPins(video);
            RequireNoPins(audio);
            TimeSpan previousEnd;
            using (var before = video.Snapshot(capture.CurrentTimestamp, TimeSpan.FromSeconds(30)))
                previousEnd = before.Segments.Max(segment => segment.End);

            await Task.Delay(TimeSpan.FromSeconds(3));
            var saved = await recorder.SaveAsync(TimeSpan.FromSeconds(30), output)
                .WaitAsync(TimeSpan.FromSeconds(15));
            RequireHealthy(recorder);
            RequireNoPins(video);
            RequireNoPins(audio);
            using (var after = video.Snapshot(capture.CurrentTimestamp, TimeSpan.FromSeconds(30)))
                if (after.Segments.Max(segment => segment.End) <= previousEnd || saved.AudioSamples == 0)
                    throw new InvalidOperationException("Recording did not advance with audio after the failed export.");
            Mp4Inspector.Inspect(output, expectAudio: true);

            var originalHash = SHA256.HashData(File.ReadAllBytes(output));
            try
            {
                await recorder.SaveAsync(TimeSpan.FromSeconds(30), output)
                    .WaitAsync(TimeSpan.FromSeconds(15));
                throw new InvalidOperationException("An export overwrote an existing replay.");
            }
            catch (IOException error) when (error.Message.StartsWith("Output already exists:", StringComparison.Ordinal)) { }
            if (!SHA256.HashData(File.ReadAllBytes(output)).AsSpan().SequenceEqual(originalHash))
                throw new InvalidOperationException("The existing replay changed after a rejected save.");
            RequireHealthy(recorder);
            RequireNoPins(video);
            RequireNoPins(audio);
        }
        finally
        {
            await recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(15));
        }
        if (Directory.Exists(bufferDirectory))
            throw new InvalidOperationException("Export failure recovery left its rolling buffer behind.");
        if (events.ToString().Contains("\"name\":\"rolling_failed\"", StringComparison.Ordinal))
            throw new InvalidOperationException("An export error incorrectly faulted recording.");
        Console.WriteLine("PASS failed MP4 publication releases video/audio leases; recording advances, retry decodes, existing replay is preserved, and shutdown removes the buffer");
    }

    internal static void RequireHealthy(RollingRecorder recorder)
    {
        if (recorder.Failure.IsCompleted)
            throw new InvalidOperationException("Recording stopped after an export failure.", recorder.Failure.Exception);
    }

    internal static void RequireNoPins(object buffer)
    {
        lock (Field(buffer, "_gate"))
        {
            var entries = ((System.Collections.IEnumerable)Field(buffer, "_segments")).Cast<object>().ToArray();
            if (entries.Length == 0 || entries.Any(entry => (int)entry.GetType().GetField("Pins")!.GetValue(entry)! != 0))
                throw new InvalidOperationException("The export did not release a nonempty buffer's leases.");
        }
    }

    internal static object Field(object owner, string name) =>
        owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)
        ?? throw new InvalidOperationException($"The check requires {name}.");
}
