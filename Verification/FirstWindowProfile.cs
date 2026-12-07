using System.Diagnostics;
using InstantReplay.Tray;

// Times the first window in a fresh process with an isolated profile. Development build, not the packaged app.
internal static class FirstWindowProfile
{
    internal static void Run()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                using var fixture = new Fixture();
                RecorderPreferences.Save(Path.Combine(fixture.Root, "settings.json"), 60, false, shortcut: new InstantReplay.Poc.Platform.ReplayShortcut((uint)Keys.F12, 7));
                using var context = new TrayApplicationContext(fixture.Root, enableEdgeTab: false, startRecording: false);
                var ready = (TaskCompletionSource)typeof(TrayApplicationContext).GetField("_startupReady", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(context)!;
                using var start = new System.Windows.Forms.Timer { Interval = 1 };
                start.Tick += async (_, _) =>
                {
                    start.Stop();
                    try
                    {
                        await ready.Task; await Task.Delay(500);
                        // Posted from another thread, so each wait is time the window could not respond.
                        var gaps = new System.Collections.Concurrent.ConcurrentQueue<(double At, double Wait)>(); using var post = new Control(); _ = post.Handle; var origin = Stopwatch.GetTimestamp(); using var stop = new CancellationTokenSource();
                        _ = Task.Run(() => { while (!stop.IsCancellationRequested) { var sent = Stopwatch.GetTimestamp(); try { post.Invoke(() => gaps.Enqueue((Stopwatch.GetElapsedTime(origin, sent).TotalMilliseconds, Stopwatch.GetElapsedTime(sent).TotalMilliseconds))); } catch (Exception) { return; } Thread.Sleep(5); } });
                        double[] calls = new double[2], settled = new double[2];
                        for (var i = 0; i < 2; i++)
                        {
                            var clock = Stopwatch.GetTimestamp(); context.ShowWindow(); calls[i] = Stopwatch.GetElapsedTime(clock).TotalMilliseconds;
                            var idle = new TaskCompletionSource(); void Idle(object? s, EventArgs e) { Application.Idle -= Idle; idle.TrySetResult(); }
                            Application.Idle += Idle; await idle.Task.WaitAsync(TimeSpan.FromSeconds(30)); settled[i] = Stopwatch.GetElapsedTime(clock).TotalMilliseconds;
                            await Task.Delay(i == 0 ? 4000 : 1500); Application.OpenForms.OfType<RecorderWindow>().Single().Hide(); await Task.Delay(500);
                        }
                        stop.Cancel();
                        Console.WriteLine("unresponsive over 50 ms (at+length): " + string.Join(" ", gaps.Where(gap => gap.Wait > 50).Select(gap => $"{gap.At:0}+{gap.Wait:0}")));
                        Console.WriteLine($"first show {calls[0]:0} ms, first idle {settled[0]:0} ms; reopen {calls[1]:0} ms, idle {settled[1]:0} ms");
                    }
                    catch (Exception error) { failure = error; }
                    finally { await context.ExitAsync(); }
                };
                start.Start(); Application.Run(context);
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) throw failure;
    }
}
