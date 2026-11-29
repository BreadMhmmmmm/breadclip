using System.Reflection;
using System.Text.Json;
using InstantReplay.Poc;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using Windows.Graphics.Capture;
using Wpf = System.Windows;
using Media = System.Windows.Media;
using Controls = System.Windows.Controls;
using Animation = System.Windows.Media.Animation;

internal static class CaptureCadenceChecks
{
    internal static Task RunAsync(string directory, bool highRefresh = false)
    {
        directory = Path.GetFullPath(directory);
        if (Directory.Exists(directory)) throw new IOException("Choose a fresh evidence directory.");
        Directory.CreateDirectory(directory);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Exception? failure = null;
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles();
                using var form = new Form { Text = "Bread Clip capture timing check", TopMost = true, ClientSize = new(640,360), StartPosition = FormStartPosition.Manual };
                var canvas = new Controls.Canvas { Background = Media.Brushes.Black };
                var bar = new System.Windows.Shapes.Rectangle { Width = 160, Height = 360, Fill = Media.Brushes.Coral };
                var position = new Media.TranslateTransform(); bar.RenderTransform = position; canvas.Children.Add(bar);
                using var host = new System.Windows.Forms.Integration.ElementHost { Dock = DockStyle.Fill, Child = canvas }; form.Controls.Add(host);
                position.BeginAnimation(Media.TranslateTransform.XProperty, new Animation.DoubleAnimation(0,480,TimeSpan.FromSeconds(.75))
                { AutoReverse = true, RepeatBehavior = Animation.RepeatBehavior.Forever });
                form.Shown += async (_, _) =>
                {
                    try
                    {
                        var results = new List<object>();
                        foreach (var display in Displays.Enumerate().Where(display => !highRefresh || !display.IsPrimary).Take(highRefresh ? 1 : int.MaxValue))
                        {
                            var screen = Screen.AllScreens.Single(screen => screen.DeviceName == display.Name);
                            form.Location = new Point(screen.WorkingArea.X + 40, screen.WorkingArea.Y + 40);
                            await Task.Delay(400);
                            foreach (var legacy in highRefresh ? Array.Empty<bool>() : new[] { true, false })
                            {
                                using var device = new CaptureDevice(); var stats = new RecorderStats();
                                using var capture = new WgcDisplayCapture(device.Device, display, stats, new JsonLog(TextWriter.Null), 60);
                                var session = (GraphicsCaptureSession)typeof(WgcDisplayCapture).GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(capture)!;
                                var interval = legacy ? CaptureSessionInterop.SetUpdateInterval(session, TimeSpan.FromMilliseconds(16)) : CaptureSessionInterop.GetUpdateInterval(session);
                                if (interval is null) throw new NotSupportedException("This proof requires native update-interval support.");
                                if (!legacy && interval.Value.TotalMilliseconds > 8.334) throw new InvalidDataException("60 FPS capture still uses the conflicting native throttle.");
                                var times = new List<long>(); using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(4)); capture.Start();
                                try { await foreach (var frame in capture.Frames.ReadAllAsync(stop.Token)) using (frame) times.Add(frame.Timestamp.Ticks); }
                                catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
                                finally { capture.Stop(); }
                                if (times.Count < 30) throw new InvalidDataException("Insufficient animated-source frames.");
                                var fps = (times.Count - 1) * (double)TimeSpan.TicksPerSecond / (times[^1] - times[0]);
                                if (fps > 60.6) throw new InvalidDataException("Capture exceeded its configured FPS cap.");
                                var gaps = times.Zip(times.Skip(1),(a,b)=>(b-a)/(double)TimeSpan.TicksPerMillisecond).Order().ToArray();
                                results.Add(new { display.Name, legacy, nativeIntervalMs = interval.Value.TotalMilliseconds, frames = times.Count, fps, gapP95Ms = gaps[(int)(gaps.Length*.95)], maxGapMs = gaps[^1] });
                                Console.WriteLine($"{display.Name}: {(legacy ? "legacy" : "updated")} native {interval.Value.TotalMilliseconds:F3} ms, {fps:F2} admitted FPS, gap p95 {gaps[(int)(gaps.Length*.95)]:F2} ms.");
                            }
                            var clips = Directory.CreateDirectory(Path.Combine(directory, new string(display.Name.Where(char.IsLetterOrDigit).ToArray()))).FullName;
                            if (highRefresh)
                            {
                                foreach (var rate in new[] { 144, 240, 240, 144 })
                                {
                                    var run = Directory.CreateDirectory(Path.Combine(clips, $"run-{results.Count}-{rate}")).FullName;
                                    var logPath = Path.Combine(run, "capture.jsonl");
                                    var stats = new RecorderStats();
                                    using var events = File.CreateText(logPath);
                                    await using var session = await RollingSession.StartAsync(display, run, new JsonLog(events), stats, rate);
                                    await Task.Delay(6000);
                                    var replay = await session.SaveAsync(TimeSpan.FromSeconds(30));
                                    await session.StopAsync();
                                    stats.Print(replay.Path, session.EncoderDescription);
                                    RecordingCadenceProbe.Run(replay.Path, run);
                                    Mp4Inspector.Inspect(replay.Path, session.CapturesAudio);
                                    results.Add(new { display.Name, rate, run });
                                }
                                continue;
                            }

                            await using var recording = await RollingSession.StartAsync(display, clips, new JsonLog(TextWriter.Null), frameRate: 60, quality: RecordingQuality.Balanced);
                            await Task.Delay(5500);
                            var saved = await recording.SaveAsync(TimeSpan.FromSeconds(30)); await recording.StopAsync();
                            RecordingCadenceProbe.Run(saved.Path, clips);
                            using var cadence = JsonDocument.Parse(File.ReadAllText(Path.Combine(clips, Path.GetFileNameWithoutExtension(saved.Path) + ".json")));
                            var savedFps = cadence.RootElement.GetProperty("actualSamplesPerSecond").GetDouble();
                            if (savedFps < 58 || savedFps > 61.5 || cadence.RootElement.GetProperty("maximumGapMs").GetDouble() > 100)
                                throw new InvalidDataException("Generated-motion recording did not maintain its expected 60 FPS cadence.");
                            Console.WriteLine("PASS generated-motion Balanced 60 FPS recording and saved MP4 cadence. This is not an uncapped-game GPU stress test.");
                        }
                        if (results.Count == 0) throw new InvalidOperationException("No suitable display was available.");
                        File.WriteAllText(Path.Combine(directory,"results.json"),JsonSerializer.Serialize(results,new JsonSerializerOptions { WriteIndented=true }));
                    }
                    catch (Exception error) { failure = error; }
                    finally { form.Close(); }
                };
                Application.Run(form);
            }
            catch (Exception error) { failure = error; }
            finally { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
            if (failure is null) done.TrySetResult(); else done.TrySetException(failure);
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        return done.Task.WaitAsync(TimeSpan.FromSeconds(highRefresh ? 90 : 50));
    }
}
