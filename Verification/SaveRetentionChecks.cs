using System.Diagnostics;
using System.Reflection;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;

internal static class SaveRetentionChecks
{
    public static void PendingSave() => Check(blockCleanup: false);

    public static void PendingSaveCleanupFailure() => Check(blockCleanup: true);

    private static void Check(bool blockCleanup)
    {
        using var device = new CaptureDevice();
        using var capture = new EmptyCapture();
        capture.Clock.Start();
        typeof(CaptureClock).GetField("_origin", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(capture.Clock, Stopwatch.GetTimestamp() - 600 * Stopwatch.Frequency);
        using var source = new SegmentFrameSource(TimeSpan.FromSeconds(598));
        using var events = new StringWriter();
        var recorder = new RollingRecorder(device, capture, new Display(0, "test", 1920, 1080),
            new JsonLog(events), new RecorderStats());
        var buffer = (SegmentBuffer)Field(recorder, "_buffer");
        var encodes = (List<Task<Segment>>)Field(recorder, "_encodes");
        var previous = new TaskCompletionSource<Segment>(TaskCreationOptions.RunContinuationsAsynchronously);
        var current = new TaskCompletionSource<Segment>(TaskCreationOptions.RunContinuationsAsynchronously);
        var injected = new IOException("Injected pending encoder failure after retention advanced.");
        var oldVideo = Path.Combine(buffer.DirectoryPath, "old.mp4");
        var oldAudio = Path.Combine(buffer.DirectoryPath, "audio-000101.pcm");
        var placeholder = new Segment("unused", TimeSpan.FromSeconds(598), TimeSpan.FromSeconds(600));
        Task? save = null;
        FileStream? videoLock = null;
        FileStream? audioLock = null;
        try
        {
            var audio = (WasapiPcmBuffer)Field(recorder, "_audio");
            var audioBuffer = (AudioSegmentBuffer)Field(audio, "_buffer");
            File.WriteAllText(oldVideo, "encoded fixture; export is never reached");
            buffer.Add(new Segment(oldVideo, TimeSpan.FromSeconds(303), TimeSpan.FromSeconds(306)));
            audioBuffer.Append(new AudioPacket(TimeSpan.FromSeconds(303), new byte[audio.Format.BlockAlign * 480]));
            encodes.Add(previous.Task);
            encodes.Add(current.Task);
            typeof(RollingRecorder).GetField("_current", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(recorder, source);
            typeof(RollingRecorder).GetField("_currentEncode", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(recorder, current.Task);
            save = recorder.SaveAsync(TimeSpan.FromMinutes(5), Path.Combine(buffer.DirectoryPath, "unused-output.mp4"));
            if (save.IsCompleted) throw new InvalidOperationException("Save did not wait for encoder capacity.");
            if (blockCleanup)
            {
                videoLock = new FileStream(oldVideo, FileMode.Open, FileAccess.Read, FileShare.Read);
                audioLock = new FileStream(oldAudio, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            }

            var newer = Path.Combine(buffer.DirectoryPath, "newer.mp4");
            File.WriteAllText(newer, "new completed segment fixture");
            buffer.Add(new Segment(newer, TimeSpan.FromSeconds(609), TimeSpan.FromSeconds(612)));
            audioBuffer.Append(new AudioPacket(TimeSpan.FromSeconds(609), new byte[audio.Format.BlockAlign * 480]));
            var videoKept = File.Exists(oldVideo);
            var audioKept = File.Exists(oldAudio);
            if (!videoKept || !audioKept)
                throw new InvalidOperationException($"Pending save lost requested files to retention: videoKept={videoKept}, audioKept={audioKept}.");

            previous.SetException(injected);
            ExpectFailure(save, injected, blockCleanup);
            foreach (var owner in new object[] { buffer, audioBuffer })
                foreach (var entry in (System.Collections.IEnumerable)Field(owner, "_segments"))
                    if ((int)Field(entry, "Pins") != 0)
                        throw new InvalidOperationException("Failed save left video/audio pinned after cleanup errors.");
            if (!blockCleanup && (File.Exists(oldVideo) || File.Exists(oldAudio)))
                throw new InvalidOperationException("Failed save left expired video/audio files pinned.");
            if (blockCleanup && (!File.Exists(oldVideo) || !File.Exists(oldAudio)))
                throw new InvalidOperationException("Locked fixture files did not exercise both deletion failures.");
        }
        finally
        {
            previous.TrySetException(injected);
            current.TrySetResult(placeholder);
            // Observe the save without allowing an assertion to skip fixture cleanup.
            try { save?.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); }
            catch { }
            audioLock?.Dispose();
            videoLock?.Dispose();
            try { recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); }
            catch (IOException error) when (ReferenceEquals(error.InnerException, injected)) { }
        }
        if (Directory.Exists(buffer.DirectoryPath)) throw new InvalidOperationException("Pending save cleanup left its buffer behind.");
    }

    private static object Field(object owner, string name) =>
        owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(owner)
        ?? throw new InvalidOperationException($"Required fixture field is unavailable: {name}.");

    private static void ExpectFailure(Task save, IOException expected, bool cleanupFails)
    {
        try { save.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); }
        catch (IOException error) when (!cleanupFails && ReferenceEquals(error, expected)) { return; }
        catch (AggregateException error) when (cleanupFails && error.InnerExceptions.Count == 3 &&
            ReferenceEquals(error.InnerExceptions[0], expected) &&
            error.InnerExceptions.Skip(1).All(cause => cause is IOException)) { return; }
        throw new InvalidOperationException("Pending save did not preserve the injected encoder failure.");
    }
}
