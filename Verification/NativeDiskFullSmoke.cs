using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;

internal static class NativeDiskFullSmoke
{
    public static async Task RunAsync(string phase, string mount, string evidence, int displayNumber)
    {
        if (phase is not ("video" or "export")) throw new ArgumentException("Unknown disk-full phase.");
        mount = Path.GetFullPath(mount).TrimEnd(Path.DirectorySeparatorChar);
        evidence = Path.GetFullPath(evidence);
        if (evidence.TrimEnd(Path.DirectorySeparatorChar).Equals(mount, StringComparison.OrdinalIgnoreCase) || Inside(evidence, mount))
            throw new ArgumentException("Evidence must be outside the exhausted filesystem.");
        var displays = Displays.Enumerate();
        if (displayNumber < 1 || displayNumber > displays.Count) throw new ArgumentOutOfRangeException(nameof(displayNumber));
        Directory.CreateDirectory(evidence);
        using var events = new StreamWriter(Path.Combine(evidence, "recorder.jsonl")) { AutoFlush = true };
        var log = new JsonLog(events);
        try
        {
            if (phase == "video") await VideoAsync(displays[displayNumber - 1], mount, evidence, log);
            else await ExportAsync(displays[displayNumber - 1], mount, evidence, log);
            if (log.WriteFailure is not null) throw new IOException("Test diagnostics could not be written.", log.WriteFailure);
            WriteResult(evidence, new { state = "Complete", phase });
        }
        catch (Exception error)
        {
            WriteResult(evidence, new { state = "Failed", phase, error = error.ToString() });
            throw;
        }
    }

    private static async Task VideoAsync(Display display, string mount, string evidence, JsonLog log)
    {
        var preserved = Path.Combine(evidence, "before-disk-full.mp4");
        string bufferDirectory;
        Exception? expected = null;
        CapturedFrame? held = null;
        using (var device = new CaptureDevice())
        using (var capture = new WgcDisplayCapture(device.Device, display, new RecorderStats(), log))
        {
            var recorder = new RollingRecorder(device, capture, display, log, new RecorderStats());
            bufferDirectory = recorder.BufferDirectory;
            try
            {
                if (!Inside(bufferDirectory, mount)) throw new InvalidOperationException("Video test buffer is not on the isolated volume.");
                // Test-only isolation: prevent a PCM failure from winning this race.
                var audioField = typeof(RollingRecorder).GetField("_audio", BindingFlags.Instance | BindingFlags.NonPublic)!;
                if (audioField.GetValue(recorder) is WasapiPcmBuffer audio) await audio.DisposeAsync();
                audioField.SetValue(recorder, null);
                recorder.Start();
                var deadline = System.Diagnostics.Stopwatch.StartNew();
                string? completed = null;
                while (deadline.Elapsed < TimeSpan.FromSeconds(35) && completed is null)
                {
                    ExportFailureSmoke.RequireHealthy(recorder);
                    completed = Directory.EnumerateFiles(bufferDirectory, "*.mp4")
                        .FirstOrDefault(path => Path.GetFileNameWithoutExtension(path).All(char.IsAsciiDigit));
                    if (completed is null) await Task.Delay(100);
                }
                if (completed is null) throw new TimeoutException("Video test did not complete its first segment.");
                File.Copy(completed, preserved);
                log.Info("native_disk_full_ready", new { phase = "video", bufferDirectory, audio = false });
                Signal(evidence, "ready.signal");
                await WaitSignalAsync(evidence, "full.signal");
                try { await recorder.Failure.WaitAsync(TimeSpan.FromSeconds(30)); }
                catch (Exception error) when (DiskFullCode(error) is not null) { expected = error; }
                if (expected is null) throw new InvalidOperationException("Video encoding did not report native disk full.");
                log.Error("native_video_disk_full", expected);
                log.Info("native_disk_full_cause", new { phase = "video", hresult = $"0x{DiskFullCode(expected):X8}" });
                held = (CapturedFrame?)typeof(RollingRecorder).GetField("_heldFrame", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(recorder);
                try
                {
                    await recorder.SaveAsync(TimeSpan.FromSeconds(30), Path.Combine(evidence, "rejected.mp4"));
                    throw new InvalidOperationException("A failed video recorder accepted another save.");
                }
                catch (Exception error) when (ReferenceEquals(error, expected)) { }
            }
            finally
            {
                try { await recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(20)); }
                catch (Exception error) when (expected is not null && Contains(error, expected)) { }
            }
        }
        if (Directory.Exists(bufferDirectory)) throw new IOException("Video failure retained its rolling buffer.");
        if (held is null) throw new InvalidOperationException("Video check did not exercise a held GPU frame.");
        try
        {
            using var duplicate = held.DuplicateAt(held.Timestamp);
            throw new InvalidOperationException("Video failure retained its held GPU frame.");
        }
        catch (ObjectDisposedException) { }
        Mp4Inspector.Inspect(preserved, expectAudio: false);
        Console.WriteLine($"PASS native video disk full (0x{DiskFullCode(expected!):X8}); saves rejected, held GPU frame and buffer released, earlier segment decoded.");
    }

    private static async Task ExportAsync(Display display, string mount, string evidence, JsonLog log)
    {
        var target = Path.Combine(mount, "export-output");
        Directory.CreateDirectory(target);
        var baseline = Path.Combine(evidence, "before-export.mp4");
        var failed = Path.Combine(target, "failed.mp4");
        var recovered = Path.Combine(target, "recovered.mp4");
        var preservedRetry = Path.Combine(evidence, "recovered.mp4");
        bool expectAudio;
        string bufferDirectory;
        using (var device = new CaptureDevice())
        using (var capture = new WgcDisplayCapture(device.Device, display, new RecorderStats(), log))
        {
            var recorder = new RollingRecorder(device, capture, display, log, new RecorderStats());
            bufferDirectory = recorder.BufferDirectory;
            expectAudio = recorder.CapturesAudio;
            try
            {
                if (Inside(bufferDirectory, mount)) throw new InvalidOperationException("Export test buffer must be outside the exhausted volume.");
                if (recorder.CapturesAudio)
                {
                    var audio = (WasapiPcmBuffer)ExportFailureSmoke.Field(recorder, "_audio");
                    var audioBuffer = (AudioSegmentBuffer)ExportFailureSmoke.Field(audio, "_buffer");
                    audioBuffer.Append(new AudioPacket(TimeSpan.Zero, new byte[audio.Format.BlockAlign * (audio.Format.SampleRate / 10)]));
                }
                recorder.Start();
                await Task.Delay(TimeSpan.FromSeconds(4));
                await recorder.SaveAsync(TimeSpan.FromSeconds(30), baseline).WaitAsync(TimeSpan.FromSeconds(15));
                // Parent leaves 64 KiB so output can open before running out during writing/finalization.
                if (new FileInfo(baseline).Length <= 128 * 1024)
                    throw new InvalidOperationException("Source replay is too small to prove exhaustion with the reserved 64 KiB.");
                var hash = Hash(baseline);
                log.Info("native_disk_full_ready", new { phase = "export", bufferDirectory, audio = expectAudio });
                Signal(evidence, "ready.signal");
                await WaitSignalAsync(evidence, "full.signal");
                Exception? observed = null;
                try { await recorder.SaveAsync(TimeSpan.FromSeconds(30), failed).WaitAsync(TimeSpan.FromSeconds(20)); }
                catch (Exception error) when (DiskFullCode(error) is not null) { observed = error; }
                if (observed is null) throw new InvalidOperationException("Replay export did not report native disk full.");
                log.Error("native_export_disk_full", observed);
                log.Info("native_disk_full_cause", new { phase = "export", hresult = $"0x{DiskFullCode(observed):X8}" });
                if (File.Exists(failed) || Directory.EnumerateFiles(target, "*.partial.mp4").Any())
                    throw new IOException("Failed export retained output or an incomplete MP4.");
                RequireExportHealthy(recorder);
                Signal(evidence, "export-failed.signal");
                await WaitSignalAsync(evidence, "retry.signal");
                RequireExportHealthy(recorder);
                var video = (SegmentBuffer)ExportFailureSmoke.Field(recorder, "_buffer");
                TimeSpan previousEnd;
                using (var before = video.Snapshot(capture.CurrentTimestamp, TimeSpan.FromSeconds(30)))
                    previousEnd = before.Segments.Max(segment => segment.End);
                await Task.Delay(TimeSpan.FromSeconds(3));
                await recorder.SaveAsync(TimeSpan.FromSeconds(30), recovered).WaitAsync(TimeSpan.FromSeconds(20));
                RequireExportHealthy(recorder);
                using (var after = video.Snapshot(capture.CurrentTimestamp, TimeSpan.FromSeconds(30)))
                    if (after.Segments.Max(segment => segment.End) <= previousEnd)
                        throw new InvalidOperationException("Recording did not advance after the failed export.");
                if (!Hash(baseline).AsSpan().SequenceEqual(hash)) throw new IOException("Earlier replay changed during failed export/retry.");
                File.Copy(recovered, preservedRetry);
            }
            finally { await recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(20)); }
        }
        if (Directory.Exists(bufferDirectory)) throw new IOException("Export retry left its rolling buffer behind.");
        Mp4Inspector.Inspect(baseline, expectAudio);
        Mp4Inspector.Inspect(preservedRetry, expectAudio);
        Console.WriteLine("PASS native export disk full; partial output removed, leases released, recording advanced, retry and earlier replay decoded, buffer removed.");
    }

    private static void RequireExportHealthy(RollingRecorder recorder)
    {
        ExportFailureSmoke.RequireHealthy(recorder);
        ExportFailureSmoke.RequireNoPins(ExportFailureSmoke.Field(recorder, "_buffer"));
        if (recorder.CapturesAudio)
            ExportFailureSmoke.RequireNoPins(ExportFailureSmoke.Field(ExportFailureSmoke.Field(recorder, "_audio"), "_buffer"));
    }

    private static byte[] Hash(string path)
    {
        using var file = File.OpenRead(path);
        return SHA256.HashData(file);
    }

    private static bool Inside(string path, string root) => Path.GetFullPath(path)
        .StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static bool Contains(Exception error, Exception expected) => ReferenceEquals(error, expected) ||
        (error is AggregateException aggregate ? aggregate.InnerExceptions.Any(inner => Contains(inner, expected)) :
            error.InnerException is not null && Contains(error.InnerException, expected));

    private static void Signal(string evidence, string name) => File.WriteAllText(Path.Combine(evidence, name), DateTimeOffset.UtcNow.ToString("O"));

    private static async Task WaitSignalAsync(string evidence, string name)
    {
        var deadline = System.Diagnostics.Stopwatch.StartNew();
        while (!File.Exists(Path.Combine(evidence, name)))
        {
            if (File.Exists(Path.Combine(evidence, "cancel.signal"))) throw new OperationCanceledException("Test parent stopped this phase.");
            if (deadline.Elapsed > TimeSpan.FromSeconds(60)) throw new TimeoutException($"Parent did not provide {name}.");
            await Task.Delay(100);
        }
    }

    private static void WriteResult(string evidence, object result) => File.WriteAllText(Path.Combine(evidence, "result.json"),
        JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));

    internal static int? DiskFullCode(Exception error)
    {
        static bool Full(int code) => code is unchecked((int)0x80070070) or unchecked((int)0x80070027) or unchecked((int)0x80030070);
        if (Full(error.HResult)) return error.HResult;
        if (error is SharpGen.Runtime.SharpGenException native && Full(native.ResultCode.Code)) return native.ResultCode.Code;
        if (error is AggregateException aggregate)
        {
            foreach (var inner in aggregate.InnerExceptions)
                if (DiskFullCode(inner) is { } code) return code;
        }
        else if (error.InnerException is not null) return DiskFullCode(error.InnerException);
        return null;
    }

    public static void ErrorChecks()
    {
        var native = new IOException("Native disk full", unchecked((int)0x80070070));
        var mf = new SharpGen.Runtime.SharpGenException((SharpGen.Runtime.Result)unchecked((int)0x80070070));
        if (DiskFullCode(new AggregateException(new IOException("Other"), new IOException("Wrapped", native))) != native.HResult ||
            DiskFullCode(mf) != unchecked((int)0x80070070) ||
            DiskFullCode(new COMException("Storage medium full", unchecked((int)0x80030070))) != unchecked((int)0x80030070) ||
            DiskFullCode(new COMException("Handle disk full", unchecked((int)0x80070027))) != unchecked((int)0x80070027) ||
            DiskFullCode(new IOException("Unrelated storage failure")) is not null)
            throw new InvalidOperationException("Native disk-full classification lost a cause or accepted an unrelated failure.");
    }
}
