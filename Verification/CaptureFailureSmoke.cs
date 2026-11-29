using System.Reflection;
using InstantReplay.Poc;
using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using System.Text.Json;
using Windows.Graphics.Capture;

internal static class CaptureFailureSmoke
{
    public static async Task<int> PhysicalAsync(string directory)
    {
        const int timeoutSeconds = 600;
        directory = Path.GetFullPath(directory);
        if (Directory.Exists(directory) || File.Exists(directory)) throw new IOException("Use a new evidence directory.");
        Directory.CreateDirectory(directory);
        using var events = new StreamWriter(Path.Combine(directory, "recorder.jsonl")) { AutoFlush = true };
        var log = new JsonLog(events);
        var display = PrimaryDisplay();
        var output = Path.Combine(directory, "interrupted.mp4");
        var finishSignal = Path.Combine(directory, "finish.signal");
        Exception? observed = null;
        var noClosure = false;
        var topologyChanges = 0;
        var missingSnapshots = 0;
        EventHandler topology = (_, _) =>
        {
            try
            {
                var current = Displays.Enumerate();
                Interlocked.Increment(ref topologyChanges);
                var selectedPresent = current.Any(item => item.Name == display.Name &&
                    item.Width == display.Width && item.Height == display.Height);
                if (!selectedPresent) Interlocked.Increment(ref missingSnapshots);
                log.Info("physical_display_topology", new
                {
                    selectedPresent,
                    displays = current.Select(item => new { item.Name, item.Width, item.Height,
                        item.IsPrimary, handle = item.Handle.ToInt64() }).ToArray()
                });
            }
            catch (Exception error) { log.Error("physical_topology_query_failed", error); }
        };
        using (var device = new CaptureDevice())
        using (var capture = new WgcDisplayCapture(device.Device, display, new RecorderStats(), log))
        {
            var encoder = VideoEncoders.Create(device, new RecorderStats());
            capture.Start();
            var encode = Task.Run(() => encoder.EncodeAsync(capture, display, output));
            File.WriteAllText(Path.Combine(directory, "ready.json"), JsonSerializer.Serialize(new
            {
                state = "Recording", startedUtc = DateTimeOffset.UtcNow, display = display.Name,
                display.Width, display.Height, timeoutSeconds, audio = false, finishSignal
            }));
            Console.WriteLine($"READY video-only capture: {display.Name}, {display.Width}x{display.Height}. Waiting up to {timeoutSeconds} seconds for physical disconnection.");
            try
            {
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged += topology;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (!encode.IsCompleted && !File.Exists(finishSignal) && clock.Elapsed < TimeSpan.FromSeconds(timeoutSeconds))
                    await Task.WhenAny(encode, Task.Delay(200));
                if (!encode.IsCompleted)
                {
                    noClosure = true;
                    capture.Stop();
                }
                try { await encode; }
                catch (Exception error) { observed = error.GetBaseException(); }
                if (observed is not null)
                {
                    if (observed is not IOException || observed.Message is not
                        ("Selected display disconnected or capture was closed." or "Display resolution changed during recording."))
                        throw new InvalidOperationException("An unexpected capture failure occurred.", observed);
                    noClosure = false;
                    Console.WriteLine($"Observed: {observed.Message}");
                }
                else if (!noClosure)
                    throw new InvalidOperationException("The expected physical display-capture failure was not observed.", observed);
            }
            finally
            {
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= topology;
                capture.Stop();
                // Always drain native encoding before capture/device disposal.
                try { await encode; }
                catch when (encode.IsFaulted) { }
            }
        }
        if ((!noClosure && File.Exists(output)) || Directory.EnumerateFiles(directory, "*.partial.mp4").Any())
            throw new IOException("Interrupted encoding left an output or partial MP4.");
        if (log.WriteFailure is not null) throw new IOException("Capture diagnostics could not be written.", log.WriteFailure);
        File.WriteAllText(Path.Combine(directory, "result.json"), JsonSerializer.Serialize(new
        {
            state = noClosure ? "NoCaptureClosureObserved" : "Complete", error = observed?.Message, resourcesDisposed = true,
            incompleteOutputRemoved = true, audio = false, topologyChanges, missingSnapshots,
            limits = "Physical-action attribution requires user confirmation. This checks video capture/encoder disposal, not rolling-session restart or GPU reset."
        }, new JsonSerializerOptions { WriteIndented = true }));
        if (noClosure)
        {
            Mp4Inspector.Inspect(output, expectAudio: false, maximumFrameRate: 30);
            Console.WriteLine("INCONCLUSIVE capture-loss test: no capture closure was reported; recording finalized and decoded. Review topology evidence before classifying the physical action.");
            return 2;
        }
        Console.WriteLine("PASS physical capture failure reported; GPU/capture resources disposed and incomplete output removed.");
        return 0;
    }

    public static async Task RunAsync()
    {
        using var fixture = new Fixture();
        foreach (var mode in new[] { "WGC size mismatch", "capture closed callback", "missing display", "replaced monitor handle" })
            await CheckFailureAsync(fixture.Root, mode);

        using var events = new StringWriter();
        var recovery = await RollingSession.StartAsync(PrimaryDisplay(), fixture.Root, new JsonLog(events));
        var recorder = (RollingRecorder)Field(recovery, "_recorder");
        var expectAudio = recovery.CapturesAudio;
        SavedReplay saved;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3));
            saved = await recovery.SaveAsync(TimeSpan.FromSeconds(30)).WaitAsync(TimeSpan.FromSeconds(15));
            // Repeated saves also exercise admission while a prior rotation is finalizing.
            for (var index = 0; index < 3; index++)
                saved = await recovery.SaveAsync(TimeSpan.FromSeconds(30)).WaitAsync(TimeSpan.FromSeconds(15));
            if (recovery.Failure.IsCompleted)
                throw new InvalidOperationException("The fresh session failed after capture cleanup.");
        }
        finally { await recovery.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(15)); }
        if (Directory.Exists(recorder.BufferDirectory))
            throw new InvalidOperationException("The fresh session left its buffer behind.");
        Mp4Inspector.Inspect(saved.Path, expectAudio);
        Console.WriteLine("PASS a fresh session records and saves after capture failure cleanup");
    }

    private static async Task CheckFailureAsync(string outputDirectory, string mode)
    {
        using var events = new StringWriter();
        var display = PrimaryDisplay();
        var session = await RollingSession.StartAsync(display, outputDirectory, new JsonLog(events));
        var capture = (WgcDisplayCapture)Field(session, "_capture");
        var recorder = (RollingRecorder)Field(session, "_recorder");
        var expectedMessage = mode == "WGC size mismatch"
            ? "Display resolution changed during recording."
            : "Selected display disconnected or capture was closed.";
        IOException? expected = null;
        CapturedFrame? held = null;
        SavedReplay? saved = null;
        var expectAudio = session.CapturesAudio;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5));
            saved = await session.SaveAsync(TimeSpan.FromSeconds(30)).WaitAsync(TimeSpan.FromSeconds(15));
            if (mode == "WGC size mismatch")
            {
                // A real WGC frame must encounter mismatched dimensions in the production callback.
                // Keep the encoder's actual display dimensions and Windows display settings intact.
                var width = capture.Width;
                typeof(WgcDisplayCapture).GetField("<Width>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(capture, width + 2);
            }
            else if (mode == "capture closed callback") InvokeClosed(capture);
            else
            {
                // Change only capture's expected identity. Windows topology stays intact.
                typeof(WgcDisplayCapture).GetField("_display", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(capture, mode == "missing display"
                        ? display with { Name = "Injected missing display" }
                        : display with { Handle = 0 });
                DisplayChangeChecks.SendChange((DisplayChangeWatcher)Field(capture, "_displayWatcher"));
            }

            try { await session.Failure.WaitAsync(TimeSpan.FromSeconds(10)); }
            catch (IOException error) when (error.Message == expectedMessage) { expected = error; }
            if (expected is null) throw new InvalidOperationException("The intended capture error was not reported.");
            held = (CapturedFrame?)typeof(RollingRecorder)
                .GetField("_heldFrame", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(recorder);
            if (held is null || capture.EndTimestamp <= TimeSpan.Zero)
                throw new InvalidOperationException("The check did not exercise an active capture and encoder.");
            // Repeated close notifications must preserve the original error and stop boundary.
            var end = capture.EndTimestamp;
            InvokeClosed(capture);
            InvokeClosed(capture);
            if (capture.EndTimestamp != end)
                throw new InvalidOperationException("Repeated closure moved the capture stop boundary.");
            try
            {
                await session.SaveAsync(TimeSpan.FromSeconds(30));
                throw new InvalidOperationException("A failed capture accepted another save.");
            }
            catch (IOException error) when (ReferenceEquals(error, expected)) { }
        }
        finally
        {
            try { await session.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(15)); }
            catch (IOException error) when (expected is not null && ReferenceEquals(error.InnerException, expected)) { }
        }

        if (Directory.Exists(recorder.BufferDirectory) || capture.Frames.TryPeek(out _))
            throw new InvalidOperationException("Capture failure left its buffer or queued frame behind.");
        try
        {
            using var duplicate = held!.DuplicateAt(held.Timestamp);
            throw new InvalidOperationException("Capture failure retained the recorder's held GPU frame.");
        }
        catch (ObjectDisposedException) { }
        var names = events.ToString().Split('\n');
        foreach (var name in new[] { "capture_failed", "capture_stopped", "rolling_failed" })
            if (names.Count(line => line.Contains($"\"name\":\"{name}\"", StringComparison.Ordinal)) != 1)
                throw new InvalidOperationException($"Capture failure did not log {name} exactly once.");
        Mp4Inspector.Inspect(saved!.Path, expectAudio);
        Console.WriteLine($"PASS {mode} preserves the saved replay, original error and stop boundary; releases GPU frame and buffer");
    }

    private static Display PrimaryDisplay() => Displays.Enumerate().FirstOrDefault(display => display.IsPrimary)
        ?? throw new InvalidOperationException("No primary display is available.");

    private static object Field(object owner, string name) =>
        owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)!;

    private static void InvokeClosed(WgcDisplayCapture capture) =>
        typeof(WgcDisplayCapture).GetMethod("OnClosed", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(capture, [(GraphicsCaptureItem)Field(capture, "_item"), new object()]);
}
