using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using InstantReplay.Poc;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Tray;

internal static class FrameRateChecks
{
    public static void Bounds()
    {
        if (!VideoFrameRate.Presets.SequenceEqual(new[] { 30, 60, 120, 144, 240 }))
            throw new InvalidOperationException("The user FPS preset list changed.");
        foreach (var value in VideoFrameRate.Presets) VideoFrameRate.ValidatePreset(value);
        foreach (var value in new[] { 1, 47, 90, 145, 241 })
        {
            try { VideoFrameRate.ValidatePreset(value); }
            catch (ArgumentOutOfRangeException) { continue; }
            throw new InvalidOperationException("A custom UI FPS preset was accepted.");
        }
        foreach (var value in new[] { 1, 30, 47, 60, 90, 120, 144, 240 })
            if (VideoFrameRate.Validate(value) != value) throw new InvalidOperationException("A valid cap changed.");
        foreach (var value in new[] { int.MinValue, -1, 0, 241, int.MaxValue })
        {
            try { VideoFrameRate.Validate(value); }
            catch (ArgumentOutOfRangeException) { continue; }
            throw new InvalidOperationException("An invalid recording cap was accepted.");
        }
    }

    public static void FramePoolHeadroom()
    {
        foreach (var fps in new[] { 1, 30, 60 })
            if (WgcDisplayCapture.FramePoolBufferCount(fps) != 6)
                throw new InvalidOperationException($"Expected 6 WGC pool buffers at {fps} FPS.");
        foreach (var fps in new[] { 61, 120, 144, 240 })
            if (WgcDisplayCapture.FramePoolBufferCount(fps) != 8)
                throw new InvalidOperationException($"Expected 8 WGC pool buffers at {fps} FPS.");
    }

    public static void JitterTolerantPacing()
    {
        // Jittery 60 FPS source (+/- 0.5 ms around 16.667 ms) must not drop to ~48 FPS.
        var gate = new FrameRateGate(60);
        var admitted = 0;
        long[] jitterMs = [0, -2000, 1500, -1800, 1200, -1500]; // ticks (+/- 0.2 ms)
        for (var i = 0; i < 120; i++)
        {
            var t = i * TimeSpan.TicksPerSecond / 60 + jitterMs[i % jitterMs.Length];
            if (t < 0) t = 0;
            if (gate.ShouldAdmit(t)) { gate.MarkAdmitted(t); admitted++; }
        }
        if (admitted < 118) throw new InvalidOperationException($"Jittery 60 FPS source dropped too many frames ({admitted}/120).");

        // 240 FPS source capped to 60 FPS must stay <= 60 FPS and must not burst after an idle gap.
        var cap = new FrameRateGate(60);
        var capped = 0;
        for (var i = 0; i < 480; i++)
        {
            var t = i * TimeSpan.TicksPerSecond / 240;
            if (cap.ShouldAdmit(t)) { cap.MarkAdmitted(t); capped++; }
        }
        if (capped is < 119 or > 121) throw new InvalidOperationException($"240->60 FPS cap admitted {capped} frames over 2s.");

        // 5-second idle gap followed by rapid frames must admit only 1 frame immediately, not a burst.
        var afterGap = TimeSpan.FromSeconds(7).Ticks;
        var burst = 0;
        for (var i = 0; i < 4; i++)
        {
            var t = afterGap + i * TimeSpan.TicksPerSecond / 240;
            if (cap.ShouldAdmit(t)) { cap.MarkAdmitted(t); burst++; }
        }
        if (burst != 1) throw new InvalidOperationException($"Idle gap caused a burst of {burst} frames.");
    }

    public static void LongCustomDurationRetention()
    {
        if (ReplayDuration.Retention(5400) != TimeSpan.FromMinutes(90))
            throw new InvalidOperationException("Custom >5 minute duration did not expand retention.");
        var dir = Path.Combine(Path.GetTempPath(), "InstantReplay.Checks", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            using var buffer = new InstantReplay.Poc.Buffer.SegmentBuffer(dir);
            buffer.SetRetention(ReplayDuration.Retention(5400));
            for (var i = 0; i < 1500; i++)
            {
                var p = Path.Combine(dir, $"{i:D6}.mp4");
                File.WriteAllBytes(p, []);
                buffer.Add(new InstantReplay.Poc.Buffer.Segment(p, TimeSpan.FromSeconds(i * 3), TimeSpan.FromSeconds((i + 1) * 3)));
            }
            using var lease = buffer.Snapshot(TimeSpan.FromSeconds(4500), TimeSpan.FromMinutes(75));
            if (lease.Segments.Count != 1500)
                throw new InvalidOperationException($"Expected 1500 segments for 75-min custom replay, got {lease.Segments.Count}.");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    public static void Arguments()
    {
        string[] standard = ["rolling", "2", "clips"];
        if (FrameRateArgument.Parse(ref standard) != 30 || !standard.SequenceEqual(new[] { "rolling", "2", "clips" }))
            throw new InvalidOperationException("Default parsing changed existing console arguments.");
        string[] custom = ["rolling", "2", "clips", "--fps", "144"];
        if (FrameRateArgument.Parse(ref custom) != 144 || !custom.SequenceEqual(standard))
            throw new InvalidOperationException("The FPS option damaged positional arguments.");
        foreach (var invalid in new[]
        {
            new[] { "--fps" }, new[] { "--fps", "0" }, new[] { "--fps", "241" },
            new[] { "--fps", "144.5" }, new[] { "--fps", "60", "--fps", "120" }
        })
        {
            var candidate = invalid.ToArray();
            try { FrameRateArgument.Parse(ref candidate); }
            catch (ArgumentException)
            {
                if (!candidate.SequenceEqual(invalid)) throw new InvalidOperationException("Invalid parsing changed arguments.");
                continue;
            }
            throw new InvalidOperationException("Invalid FPS arguments were accepted.");
        }
    }

    public static void Preferences()
    {
        using var fixture = new Fixture();
        using var events = new StringWriter();
        var log = new JsonLog(events);
        var path = Path.Combine(fixture.Root, "settings.json");
        if (RecorderPreferences.LoadFrameRate(path, log) != 60) throw new InvalidOperationException("Missing settings did not default to 60 FPS.");
        RecorderPreferences.Save(path, 240);
        if (RecorderPreferences.LoadFrameRate(path, log) != 240) throw new InvalidOperationException("The maximum cap did not persist.");
        var original = File.ReadAllText(path);
        var rejected = false;
        try { RecorderPreferences.Save(path, 241); }
        catch (ArgumentOutOfRangeException) { rejected = true; }
        if (!rejected) throw new InvalidOperationException("An invalid preference was not rejected.");
        if (File.ReadAllText(path) != original) throw new InvalidOperationException("Invalid settings overwrote a valid preference.");
        RecorderPreferences.Save(path, 47);
        if (RecorderPreferences.LoadFrameRate(path, log) != 47 || Directory.EnumerateFiles(fixture.Root, "*.partial").Any())
            throw new InvalidOperationException("A custom preference did not replace the old setting cleanly.");
        foreach (var malformed in new[] { "{", "{}", "null", "[]", "{\"frameRate\":241}", "{\"frameRate\":0}", "{\"frameRate\":\"60\"}", new string(' ', 4097) })
        {
            File.WriteAllText(path, malformed);
            if (RecorderPreferences.LoadFrameRate(path, log) != 60 || File.ReadAllText(path) != malformed)
                throw new InvalidOperationException("Malformed preferences were not safely defaulted without rewriting them.");
        }
        if (!events.ToString().Contains("frame_rate_preference_load_failed", StringComparison.Ordinal))
            throw new InvalidOperationException("Malformed settings were not logged.");
    }

    public static void CorruptSettings()
    {
        using var fixture = new Fixture();
        var path = Path.Combine(fixture.Root, "settings.json");
        var log = new JsonLog(TextWriter.Null);
        foreach (var payload in new[] { "{\"quality\":\"unknown-preset\"}", new string('x', 4097) })
        {
            File.WriteAllText(path, payload);
            if (RecorderPreferences.LoadQuality(path, log) != RecordingQuality.Balanced ||
                RecorderPreferences.LoadFrameRate(path, log) != 60 ||
                RecorderPreferences.LoadReplaySeconds(path, log) != 60 ||
                RecorderPreferences.LoadClipsDirectory(path, log) is not null ||
                RecorderPreferences.LoadDisplayName(path, log) is not null ||
                RecorderPreferences.LoadDisplayNames(path, log).Length != 0 ||
                RecorderPreferences.LoadMicrophoneDevice(path, log) is not null ||
                RecorderPreferences.LoadShortcut(path, log) != ReplayShortcut.Default ||
                File.ReadAllText(path) != payload)
                throw new InvalidOperationException("Corrupt recording settings did not recover through existing defaults.");
        }
    }
    public static void AudioInputPreferences()
    {
        using var fixture = new Fixture(); var path = Path.Combine(fixture.Root, "settings.json"); var log = new JsonLog(TextWriter.Null);
        RecorderPreferences.Save(path, 30, true, microphoneDeviceId: "endpoint-a", updateMicrophoneDevice: true);
        RecorderPreferences.Save(path, 60);
        if (RecorderPreferences.LoadMicrophoneDevice(path, log) != "endpoint-a") throw new InvalidDataException("Changing FPS lost the selected microphone.");
        var original = File.ReadAllText(path);
        foreach (var invalid in new[] { "", "bad\0id", "bad\nid", new string('x',513) })
        {
            try { RecorderPreferences.Save(path, 30, microphoneDeviceId: invalid, updateMicrophoneDevice: true); throw new InvalidDataException("Invalid endpoint ID accepted."); }
            catch (ArgumentException) { }
            if (File.ReadAllText(path) != original) throw new InvalidDataException("Rejected microphone selection overwrote preferences.");
        }
        RecorderPreferences.Save(path, 60, microphoneDeviceId: null, updateMicrophoneDevice: true);
        if (RecorderPreferences.LoadMicrophoneDevice(path, log) is not null) throw new InvalidDataException("Default microphone selection did not persist.");
    }

    public static void FailedPreferenceSave()
    {
        using var fixture = new Fixture();
        var path = fixture.Child("settings.json");
        try
        {
            RecorderPreferences.Save(path, 240);
            throw new InvalidOperationException("An occupied settings destination accepted the write.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        if (!Directory.Exists(path) || Directory.EnumerateFiles(fixture.Root).Any())
            throw new InvalidOperationException("Failed settings publication changed the destination or left a temporary file.");
    }
}

