using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using InstantReplay.Poc;
using InstantReplay.Tray;

// Long isolated recording: one save a minute, pages switched while recording, then back to idle.
// Writes one CSV row every five seconds. Clips go to a temporary folder that is removed at the end.
internal static class RecordingSoak
{
    internal static Task RunAsync(string evidence, int minutes)
    {
        Directory.CreateDirectory(evidence);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                using var fixture = new Fixture();
                RecorderPreferences.Save(Path.Combine(fixture.Root, "settings.json"), 60, false, replaySeconds: 60,
                    shortcut: new InstantReplay.Poc.Platform.ReplayShortcut((uint)Keys.F12, 7));
                using var context = new TrayApplicationContext(fixture.Root, enableEdgeTab: false, startRecording: false);
                var ready = (TaskCompletionSource)typeof(TrayApplicationContext).GetField("_startupReady", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(context)!;
                Exception? failure = null;
                using var start = new System.Windows.Forms.Timer { Interval = 1 };
                start.Tick += async (_, _) => { start.Stop(); try { await ready.Task; await MeasureAsync(context, evidence, minutes); } catch (Exception error) { failure = error; } finally { await context.ExitAsync(); } };
                start.Start(); Application.Run(context);
                if (failure is not null) throw failure;
                done.SetResult();
            }
            catch (Exception error) { done.SetException(error); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        return done.Task;
    }

    private static async Task MeasureAsync(TrayApplicationContext context, string evidence, int minutes)
    {
        using var csv = new StreamWriter(Path.Combine(evidence, "soak.csv")) { AutoFlush = true };
        csv.WriteLine("utc,phase,cpuPercentOneCore,workingMiB,privateMiB,managedMiB,handles,threads,gdi,user");
        using var process = Process.GetCurrentProcess();
        var saves = new List<double>();
        async Task Phase(string name, int seconds, Func<int, Task>? step = null)
        {
            process.Refresh(); var cpu = process.TotalProcessorTime; var wall = Stopwatch.GetTimestamp();
            for (var at = 5; at <= seconds; at += 5)
            {
                if (step is not null) await step(at);
                var rest = 5000 - Stopwatch.GetElapsedTime(wall).TotalMilliseconds; if (rest > 0) await Task.Delay((int)rest);
                process.Refresh(); var used = process.TotalProcessorTime; var elapsed = Stopwatch.GetElapsedTime(wall).TotalMilliseconds;
                csv.WriteLine(string.Join(",", new object[] { DateTime.UtcNow.ToString("O"), name, ((used - cpu).TotalMilliseconds / elapsed * 100).ToString("0.00", CultureInfo.InvariantCulture), process.WorkingSet64 >> 20, process.PrivateMemorySize64 >> 20,
                    GC.GetTotalMemory(false) >> 20, process.HandleCount, process.Threads.Count, GetGuiResources(process.Handle, 0), GetGuiResources(process.Handle, 1) }));
                cpu = used; wall = Stopwatch.GetTimestamp();
            }
        }
        async Task SaveEachMinute(int at)
        {
            if (!context.IsRecording) throw new InvalidDataException("Recording stopped: " + context.LastErrorDetails);
            if (at % 60 != 0) return;
            var clock = Stopwatch.GetTimestamp();
            var saved = await context.SaveAsync(60) ?? throw new InvalidDataException("Save failed: " + context.LastErrorDetails);
            saves.Add(Stopwatch.GetElapsedTime(clock).TotalMilliseconds);
            if (new FileInfo(saved.Path).Length < 1000) throw new InvalidDataException("Empty clip.");
        }
        await Phase("idle-hidden", 60);
        if (!await context.SetRecordingAsync(true)) throw new InvalidDataException("Recording did not start: " + context.LastErrorDetails);
        await Phase("recording-hidden", minutes * 60, SaveEachMinute);
        context.ShowWindow(); var window = Application.OpenForms.OfType<RecorderWindow>().Single(); await Task.Delay(3000);
        await Phase("recording-window", 60, SaveEachMinute);
        string[] pages = ["Clips", "Settings", "Customisation", "Home"]; var page = 0;
        await Phase("recording-pages", Math.Max(120, minutes * 12), async at =>
        {
            for (var i = 0; i < 4; i++) { Go(window, pages[page++ % 4]); await Task.Delay(900); }
            await SaveEachMinute(at);
        });
        if (!await context.SetRecordingAsync(false)) throw new InvalidDataException("Recording did not stop.");
        await Phase("idle-window", 60);
        window.Hide(); await Phase("idle-after", 60);
        saves.Sort();
        Console.WriteLine($"PASS recording soak: {minutes} min hidden at 60 FPS, {page} page changes, {saves.Count} saves; median {saves[saves.Count / 2]:0} ms, worst {saves[^1]:0} ms.");
    }

    private static void Go(RecorderWindow window, string page)
    {
        static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(child => All(child).Prepend(child));
        All(window).OfType<NavigationSidebar>().First().Controls.OfType<Button>().Single(button => button.Text == page).PerformClick();
    }
    [DllImport("user32.dll")] private static extern int GetGuiResources(nint process, int kind);
}
