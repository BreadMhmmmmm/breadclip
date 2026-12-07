using System.Diagnostics;
using InstantReplay.Poc.Buffer;
using InstantReplay.Tray;

internal static class AuditPerformanceChecks
{
    internal static void Run()
    {
        using var fixture = new Fixture();
        foreach (var count in new[] { 10, 100, 1_000, 5_000 })
        {
            var directory = fixture.Child("clips-" + count);
            for (var i = 0; i < count; i++)
            {
                var path = Path.Combine(directory, $"Clip-{i:D5}.mp4");
                File.WriteAllBytes(path, [1]);
                new ClipNotes("Sample game").Write(path);
            }
            var library = new ClipLibrary(directory);
            void List()
            {
                var clips = library.Read();
                if (clips.Count != count || clips.Any(clip => clip.Game != "Sample game"))
                    throw new InvalidDataException("The library inventory lost clips or valid tags.");
            }
            var first = Stopwatch.StartNew(); List();
            Console.WriteLine(FormattableString.Invariant($"First listing ({count}): {first.Elapsed.TotalMilliseconds:F2} ms"));
            Measure($"Tagged clip listing ({count})", List);
        }

        var sequence = Enumerable.Range(0, 1200)
            .Select(i => new Segment(Path.Combine(fixture.Root, $"synthetic-{i}.mp4"), TimeSpan.FromSeconds(i * 3), TimeSpan.FromSeconds((i + 1) * 3)))
            .ToArray();
        void Append()
        {
            using var buffer = new SegmentBuffer(fixture.Child("buffer"));
            buffer.SetRetention(TimeSpan.FromHours(2));
            foreach (var segment in sequence) buffer.Add(segment);
            using var lease = buffer.Snapshot(sequence[^1].End, TimeSpan.FromHours(2));
            if (lease.Segments.Count != sequence.Length) throw new InvalidDataException("Replay retention changed.");
        }
        Measure("Segment publication (1200, no encoding)", Append);
    }

    internal static Task IdleTrayAsync()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                Application.EnableVisualStyles();
                using var fixture = new Fixture();
                var path = Path.Combine(fixture.Root, "settings.json");
                var binding = new InstantReplay.Poc.Platform.ReplayShortcut((uint)Keys.F12, 7);
                RecorderPreferences.Save(path, 60, false, shortcut: binding);
                using var process = Process.GetCurrentProcess();
                var launch = Stopwatch.GetTimestamp();
                using var context = new TrayApplicationContext(fixture.Root, startRecording: false);
                var ready = (TaskCompletionSource)typeof(TrayApplicationContext)
                    .GetField("_startupReady", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .GetValue(context)!;
                Exception? failure = null;
                using var sample = new System.Windows.Forms.Timer { Interval = 1 };
                sample.Tick += async (_, _) =>
                {
                    sample.Stop();
                    try
                    {
                        await ready.Task.WaitAsync(TimeSpan.FromSeconds(15));
                        var startupMs = Stopwatch.GetElapsedTime(launch).TotalMilliseconds;
                        if (context.IsRecording || context.RecordingRequested)
                            throw new InvalidDataException("The idle fixture started recording.");
                        await Task.Delay(2000);
                        process.Refresh();
                        var cpuBefore = process.TotalProcessorTime;
                        var wall = Stopwatch.GetTimestamp();
                        var working = new List<double>();
                        var privateBytes = new List<double>();
                        for (var i = 0; i < 15; i++)
                        {
                            await Task.Delay(1000);
                            process.Refresh();
                            working.Add(process.WorkingSet64 / 1048576d);
                            privateBytes.Add(process.PrivateMemorySize64 / 1048576d);
                        }
                        working.Sort();
                        privateBytes.Sort();
                        var cpuMs = (process.TotalProcessorTime - cpuBefore).TotalMilliseconds;
                        var elapsedMs = Stopwatch.GetElapsedTime(wall).TotalMilliseconds;
                        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
                        {
                            startupMs, elapsedMs, cpuMs,
                            cpuPercentOneCore = cpuMs / elapsedMs * 100,
                            workingMiBMedian = working[7], privateMiBMedian = privateBytes[7],
                            workingMiBPeak = working[^1], privateMiBPeak = privateBytes[^1]
                        }));
                    }
                    catch (Exception error) { failure = error; }
                    finally { await context.ExitAsync(); }
                };
                sample.Start();
                Application.Run(context);
                if (failure is not null) throw failure;
                done.SetResult();
            }
            catch (Exception error) { done.SetException(error); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task.WaitAsync(TimeSpan.FromSeconds(45));
    }
    internal static async Task ReplaySaveAsync()
    {
        using var fixture = new Fixture();
        var display = InstantReplay.Poc.RollingSession.AvailableDisplays().FirstOrDefault(item => !item.IsPrimary)
            ?? throw new PlatformNotSupportedException("Replay save profiling requires a secondary display.");
        await using var recorder = await InstantReplay.Poc.RollingSession.StartAsync(display, fixture.Root,
            new InstantReplay.Poc.Diagnostics.JsonLog(Console.Error), frameRate: 30);
        await Task.Delay(TimeSpan.FromSeconds(12));
        var samples = new List<object>();
        for (var i = 0; i < 4; i++)
        {
            var start = Stopwatch.GetTimestamp();
            var saved = await recorder.SaveAsync(TimeSpan.FromSeconds(10)).WaitAsync(TimeSpan.FromSeconds(15));
            var elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var bytes = new FileInfo(saved.Path).Length;
            if (bytes <= 0 || saved.Result.VideoDuration <= TimeSpan.Zero)
                throw new InvalidDataException("Replay save created no playable media samples.");
            samples.Add(new { elapsedMs, bytes, seconds = saved.Result.Duration.TotalSeconds });
            await Task.Delay(TimeSpan.FromSeconds(3));
        }
        await recorder.StopAsync();
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(samples));
    }
    private static void Measure(string name, Action action)
    {
        action();
        var times = new double[7];
        var bytes = new long[7];
        for (var i = 0; i < times.Length; i++)
        {
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            action();
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            bytes[i] = GC.GetAllocatedBytesForCurrentThread() - allocated;
        }
        Array.Sort(times);
        Array.Sort(bytes);
        Console.WriteLine(FormattableString.Invariant($"{name}: median {times[3]:F2} ms, max {times[^1]:F2} ms, median {bytes[3]} B allocated"));
    }
}
