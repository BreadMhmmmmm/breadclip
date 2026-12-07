using System.Diagnostics;
using System.Reflection;
using InstantReplay.Poc;
using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;

// Interrupts real capture without changing Windows display settings.
internal static class CaptureResumeSmoke
{
    public static async Task RunAsync(string directory)
    {
        directory = Path.GetFullPath(directory);
        if (Directory.Exists(directory) || File.Exists(directory)) throw new IOException("Use a new evidence directory.");
        Directory.CreateDirectory(directory);
        var displays = Displays.Enumerate();
        var primary = displays.First(display => display.IsPrimary);
        var other = displays.FirstOrDefault(display => display.Width != primary.Width || display.Height != primary.Height);

        await ResumeAsync(directory, "same screen", primary, primary, 1);
        await ResumeAsync(directory, "three interruptions", primary, primary, 3);
        if (other is null) Console.WriteLine("SKIP different size: needs two screens of different sizes");
        else await ResumeAsync(directory, "different size", primary, other, 1);
        await StopWhileInterruptedAsync(directory, primary);
        await ExpireAsync(directory, primary);
    }

    private static async Task ResumeAsync(string directory, string name, Display first, Display second, int interruptions)
    {
        using var events = new StringWriter();
        var session = await RollingSession.StartAsync(first, directory, new JsonLog(events), resumeCapture: true);
        SavedReplay during, saved;
        bool audio;
        double recorded;
        var clock = Stopwatch.StartNew();
        try
        {
            audio = session.CapturesAudio;
            var capture = Capture(session);
            await Task.Delay(5000);
            during = null!;
            for (var index = 0; index < interruptions; index++)
            {
                var available = false;
                capture.FindDisplay = _ => Volatile.Read(ref available) ? second : null;
                Interrupt(capture);
                Require(session.DisplayInterruption is not null, "the interruption was not reported");
                await Task.Delay(3000);
                Require(!session.Failure.IsCompleted, "the interruption ended the recording");
                if (index == 0) during = await session.SaveAsync(TimeSpan.FromSeconds(60)).WaitAsync(TimeSpan.FromSeconds(20));
                Volatile.Write(ref available, true);
                var wait = Stopwatch.StartNew();
                while (session.DisplayInterruption is not null)
                {
                    Require(wait.Elapsed < TimeSpan.FromSeconds(10), "capture did not resume: " + events);
                    await Task.Delay(50);
                }
                Require(session.Display == second, "the session did not follow the returned screen");
                await Task.Delay(interruptions > 1 ? 1500 : 5000);
            }
            recorded = clock.Elapsed.TotalSeconds;
            saved = await session.SaveAsync(TimeSpan.FromSeconds(60)).WaitAsync(TimeSpan.FromSeconds(20));
            Require(!session.Failure.IsCompleted, "the resumed recording failed");
        }
        finally { await session.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(20)); }
        var log = events.ToString();
        Require(Count(log, "capture_interrupted") == interruptions && Count(log, "capture_resumed") == interruptions && Count(log, "capture_failed") == 0,
            "unexpected capture events: " + log);
        // The clip must cover the time before, during and after the gap.
        Require(Math.Abs(saved.Result.VideoDuration.TotalSeconds - recorded) < 1, $"recorded {recorded:0.0}s but saved {saved.Result.VideoDuration.TotalSeconds:0.0}s");
        Require(during.Result.VideoDuration.TotalSeconds > 7, "saving while interrupted lost the earlier replay");
        Mp4Inspector.Inspect(during.Path, audio);
        Mp4Inspector.Inspect(saved.Path, audio);
        Console.WriteLine($"PASS {name}: recorded {recorded:0.0}s; clip {saved.Path}");
    }

    private static async Task StopWhileInterruptedAsync(string directory, Display display)
    {
        using var events = new StringWriter();
        var session = await RollingSession.StartAsync(display, directory, new JsonLog(events), resumeCapture: true);
        var recorder = (RollingRecorder)Field(session, "_recorder");
        var capture = Capture(session);
        capture.FindDisplay = _ => null;
        await Task.Delay(2000);
        Interrupt(capture);
        await Task.Delay(700);
        var clock = Stopwatch.StartNew();
        await session.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(20));
        Require(!Directory.Exists(recorder.BufferDirectory), "stopping left the replay buffer behind");
        Require(Count(events.ToString(), "capture_failed") == 0, "stopping was reported as a failure: " + events);
        Console.WriteLine($"PASS stopping while the screen is missing takes {clock.ElapsedMilliseconds} ms and cleans up");
    }

    private static async Task ExpireAsync(string directory, Display display)
    {
        using var events = new StringWriter();
        var session = await RollingSession.StartAsync(display, directory, new JsonLog(events), resumeCapture: true);
        IOException? failure = null;
        try
        {
            var capture = Capture(session);
            capture.FindDisplay = _ => null;
            capture.SetMaximumInterruption(TimeSpan.FromSeconds(2));
            await Task.Delay(1500);
            Interrupt(capture);
            try { await session.Failure.WaitAsync(TimeSpan.FromSeconds(10)); }
            catch (IOException error) { failure = error; }
        }
        finally
        {
            try { await session.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(20)); }
            catch (IOException error) when (failure is not null && ReferenceEquals(error.InnerException, failure)) { }
        }
        Require(failure?.Message == "Selected display disconnected or capture was closed.", "a screen that never returned did not end the recording");
        Console.WriteLine("PASS a screen missing for longer than the replay ends the recording with the original error");
    }

    private static void Interrupt(WgcDisplayCapture capture) =>
        typeof(WgcDisplayCapture).GetMethod("OnClosed", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(capture, [Field(capture, "_item"), new object()]);
    private static WgcDisplayCapture Capture(RollingSession session) => (WgcDisplayCapture)Field(session, "_capture");
    private static object Field(object owner, string name) =>
        owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)!;
    private static int Count(string log, string name) => log.Split('\n').Count(line => line.Contains($"\"name\":\"{name}\"", StringComparison.Ordinal));
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
