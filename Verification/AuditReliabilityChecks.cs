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

        // A log from before the bound keeps only its newest whole entries.
        var inherited = Path.Combine(fixture.Root, "inherited.jsonl");
        File.WriteAllLines(inherited, Enumerable.Range(0, 5000).Select(i => $"entry {i:0000}"));
        using (var writer = new RotatingLogWriter(inherited, 4096))
        {
            var kept = File.ReadAllLines(writer.PreviousPath);
            Require(new FileInfo(writer.PreviousPath).Length <= 4096 && kept.Length > 300 && kept[^1] == "entry 4999" && kept.All(line => line.Length == 10),
                "An oversized inherited log was not trimmed to its newest entries.");
            Require(Directory.GetFiles(fixture.Root, "*.trim").Length == 0, "Trimming left a temporary file.");
        }

        // A reader that blocks renaming must not stop logging.
        var locked = Path.Combine(fixture.Root, "locked.jsonl");
        using var blocked = new RotatingLogWriter(locked, 64);
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            for (var i = 0; i < 10; i++) blocked.WriteLine(new string('a', 40));
        Require(new FileInfo(locked).Length == 10 * (40 + Environment.NewLine.Length), "A locked log dropped entries.");
    }

    // Listing reuses unchanged notes but must follow every kind of change.
    internal static void LibraryNotes()
    {
        using var fixture = new Fixture();
        string Clip(string name) { var path = Path.Combine(fixture.Root, name + ".mp4"); File.WriteAllBytes(path, [1, 2, 3]); return path; }
        var a = Clip("a"); var b = Clip("b"); var library = new InstantReplay.Tray.ClipLibrary(fixture.Root);
        string Game(string path) => library.Read().Single(clip => clip.Path == path).Game;
        new InstantReplay.Tray.ClipNotes("Game 1").Write(a);
        Require(Game(a) == "Game 1" && Game(a) == "Game 1" && Game(b) == "", "Notes were not listed.");
        new InstantReplay.Tray.ClipNotes("Game 2").Write(a);
        Require(Game(a) == "Game 2", "A new tag of the same length was missed.");
        var renamed = library.Rename(a, "c"); Require(Game(renamed) == "Game 2", "Renaming lost the tag.");
        File.WriteAllBytes(renamed, [1, 2, 3, 4]); Require(Game(renamed) == "", "Notes stayed with a replaced video.");
        new InstantReplay.Tray.ClipNotes("Game 3").Write(renamed); Require(Game(renamed) == "Game 3", "Rewritten notes were missed.");
        File.WriteAllText(InstantReplay.Tray.ClipNotes.PathFor(renamed), "{broken"); Require(Game(renamed) == "", "Damaged notes were listed.");
        new InstantReplay.Tray.ClipNotes("Game 4").Write(renamed);
        using (new FileStream(InstantReplay.Tray.ClipNotes.PathFor(renamed), FileMode.Open, FileAccess.Read, FileShare.None)) Require(Game(renamed) == "", "Locked notes were read.");
        Require(Game(renamed) == "Game 4", "Notes that were briefly locked stayed missing.");
        File.Delete(InstantReplay.Tray.ClipNotes.PathFor(renamed)); Require(Game(renamed) == "" && library.Read().Count == 2, "Deleted notes were still listed.");
    }

    internal static void SurroundFormat()
    {
        var stereo = NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        var kept = WasapiPcmBuffer.CaptureFormat(stereo);
        Require(!kept.Converted && ReferenceEquals(kept.Requested, stereo), "A stereo device was converted needlessly.");
        foreach (var mix in new[] { NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(48000, 8), NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(192000, 2) })
        {
            var result = WasapiPcmBuffer.CaptureFormat(mix);
            Require(result.Converted && result.Input is { Channels: 2, SampleRate: 48000 }, $"{mix} would record no game sound.");
        }
    }

    // Records the default output with a tone at 0.1% volume. PCM stays in a temporary fixture and is deleted.
    internal static async Task PlaybackReconnectAsync()
    {
        using var fixture = new Fixture();
        using var speaker = new NAudio.Wave.WasapiOut(NAudio.CoreAudioApi.AudioClientShareMode.Shared, 50);
        speaker.Init(new NAudio.Wave.SampleProviders.SampleToWaveProvider(new NAudio.Wave.SampleProviders.SignalGenerator(48000, 2) { Gain = 0.001, Frequency = 440 }));
        speaker.Play();

        // Windows must convert loopback audio, as it would for a surround device.
        using (var devices = new NAudio.CoreAudioApi.MMDeviceEnumerator())
        using (var output = devices.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.Role.Multimedia))
        using (var client = output.AudioClient)
        {
            client.Initialize(NAudio.CoreAudioApi.AudioClientShareMode.Shared,
                NAudio.CoreAudioApi.AudioClientStreamFlags.Loopback | unchecked((NAudio.CoreAudioApi.AudioClientStreamFlags)0x88000000),
                1_000_000, 0, NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(44100, 1), Guid.Empty);
            client.Start();
            await Task.Delay(300);
            Require(client.AudioCaptureClient.GetNextPacketSize() > 0, "Converted loopback delivered no audio.");
            client.Stop();
        }

        var clock = new CaptureClock(); clock.Start();
        using var events = new StringWriter();
        await using var capture = new WasapiPcmBuffer(fixture.Root, clock, new JsonLog(events));
        capture.Start();
        await Task.Delay(1500);
        int Reopened() => events.ToString().Split("playback_reconnected").Length - 1;

        // The default output moves while the old device stays connected.
        capture.NotifyOutputChanged();
        await Task.Delay(1000);
        Require(Reopened() == 1 && capture.Interruption is null && !capture.Failure.IsCompleted, "A default output change was not followed.");

        // A single failed read, as when a headset is unplugged and speakers take over.
        var once = 1;
        capture.FaultInjection = () => Interlocked.Exchange(ref once, 0) == 1 ? new COMException("Injected unplug", unchecked((int)0x88890004)) : null;
        await Task.Delay(1500);
        Require(Reopened() == 2 && capture.Interruption is null && !capture.Failure.IsCompleted, "Playback did not move to the remaining output.");

        // No output at all for a while.
        var missing = true;
        var changed = capture.AvailabilityChanged;
        capture.FaultInjection = () => Volatile.Read(ref missing) ? new COMException("Injected loss", unchecked((int)0x88890004)) : null;
        await changed.WaitAsync(TimeSpan.FromSeconds(3));
        Require(capture.Interruption is not null && !capture.Failure.IsCompleted, "Losing playback still ends the recording.");
        using (var during = await capture.SnapshotAsync(clock.Now, clock.Now).WaitAsync(TimeSpan.FromSeconds(3)))
            Require(during.Segments.Sum(segment => segment.ByteCount) > 0, "Saving while disconnected lost the earlier game sound.");
        changed = capture.AvailabilityChanged;
        Volatile.Write(ref missing, false);
        await changed.WaitAsync(WasapiPcmBuffer.ReconnectInterval + TimeSpan.FromSeconds(3));
        var returnedAt = clock.Now;
        await Task.Delay(2000);
        using (var after = await capture.SnapshotAsync(clock.Now, clock.Now).WaitAsync(TimeSpan.FromSeconds(3)))
        {
            Require(after.Segments.Min(segment => segment.Start) < TimeSpan.FromSeconds(1), "Reconnecting discarded the earlier game sound.");
            var end = after.Segments.Max(segment => segment.End);
            Require(end > returnedAt + TimeSpan.FromSeconds(1) && end <= clock.Now + TimeSpan.FromMilliseconds(250),
                $"Game sound after reconnecting is misplaced: ends {end}, returned {returnedAt}, now {clock.Now}.");
        }
        changed = capture.AvailabilityChanged;
        Volatile.Write(ref missing, true);
        await changed.WaitAsync(TimeSpan.FromSeconds(3));
        var stop = System.Diagnostics.Stopwatch.StartNew();
        await capture.StopAsync().WaitAsync(TimeSpan.FromSeconds(3));
        Require(stop.ElapsedMilliseconds < 1000, $"Stopping while disconnected took {stop.ElapsedMilliseconds} ms.");
        Console.WriteLine($"PASS playback reconnect: output change, unplug and full loss all kept history; stopped in {stop.ElapsedMilliseconds} ms while disconnected.");
    }

    // Recording starts with nothing connected, then the device arrives.
    internal static async Task MissingAtStartAsync(bool microphone)
    {
        using var fixture = new Fixture();
        using var speaker = new NAudio.Wave.WasapiOut(NAudio.CoreAudioApi.AudioClientShareMode.Shared, 50);
        speaker.Init(new NAudio.Wave.SampleProviders.SampleToWaveProvider(new NAudio.Wave.SampleProviders.SignalGenerator(48000, 2) { Gain = 0.001, Frequency = 440 }));
        speaker.Play();
        var clock = new CaptureClock(); clock.Start();
        var missing = true;
        using var events = new StringWriter();
        await using var capture = new WasapiPcmBuffer(fixture.Root, clock, new JsonLog(events), microphone,
            fault: () => Volatile.Read(ref missing) ? new COMException("Element not found", unchecked((int)0x80070490)) : null);
        Require(!capture.HasOpened && capture.Interruption is not null, "A missing device was not waited for.");
        var changed = capture.AvailabilityChanged;
        capture.Start();
        await Task.Delay(2500);
        Require(!capture.HasOpened && !capture.Failure.IsCompleted, "Waiting for a device failed.");
        Volatile.Write(ref missing, false);
        await changed.WaitAsync(WasapiPcmBuffer.ReconnectInterval + TimeSpan.FromSeconds(3));
        var arrived = clock.Now;
        Require(capture.HasOpened && capture.Interruption is null, "The device was not picked up.");
        await Task.Delay(2000);
        using (var audio = await capture.SnapshotAsync(clock.Now, clock.Now).WaitAsync(TimeSpan.FromSeconds(3)))
        {
            var end = audio.Segments.Max(segment => segment.End);
            Require(end > arrived + TimeSpan.FromSeconds(1) && end <= clock.Now + TimeSpan.FromMilliseconds(250), $"Its sound is misplaced: ends {end}, arrived {arrived}, now {clock.Now}.");
        }
        await capture.StopAsync().WaitAsync(TimeSpan.FromSeconds(3));

        // Stopping while still waiting is prompt, and a refusal is not waited for.
        var second = Path.Combine(fixture.Root, "second"); Directory.CreateDirectory(second);
        await using var waiting = new WasapiPcmBuffer(second, clock, new JsonLog(TextWriter.Null), microphone, fault: () => new COMException("Element not found", unchecked((int)0x80070490)));
        waiting.Start(); await Task.Delay(300);
        var stop = System.Diagnostics.Stopwatch.StartNew(); await waiting.StopAsync().WaitAsync(TimeSpan.FromSeconds(3));
        Require(stop.ElapsedMilliseconds < 1000, $"Stopping while waiting took {stop.ElapsedMilliseconds} ms.");
        try { _ = new WasapiPcmBuffer(second, clock, new JsonLog(TextWriter.Null), microphone, fault: () => new UnauthorizedAccessException()); throw new InvalidDataException("A refused device would be retried forever."); }
        catch (UnauthorizedAccessException) { }
        Console.WriteLine($"PASS {(microphone ? "microphone" : "playback")} missing at start: picked up at {arrived.TotalSeconds:F2}s, stopped in {stop.ElapsedMilliseconds} ms while waiting.");
    }

    internal static void DeviceLoss()
    {
        foreach (var code in new[] { 0x88890004, 0x88890010, 0x88890026 })
            Require(WasapiPcmBuffer.IsDeviceLoss(new COMException("lost", unchecked((int)code))), $"0x{code:X} was not treated as a reconnectable loss.");
        Require(!WasapiPcmBuffer.IsDeviceLoss(new COMException("denied", unchecked((int)0x80070005))) &&
            !WasapiPcmBuffer.IsDeviceLoss(new IOException("disk full")), "An unrelated failure would be retried forever.");
        Require(WasapiPcmBuffer.IsDeviceMissing(new COMException("none", unchecked((int)0x80070490))) && !WasapiPcmBuffer.IsDeviceMissing(new UnauthorizedAccessException()), "A missing device is not told apart from a refused one.");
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
