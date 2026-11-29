using System.Diagnostics;
using System.Reflection;
using InstantReplay.Tray;

internal static class GamingModeChecks
{
    private static void Check(bool condition, string error)
    {
        if (!condition) throw new InvalidDataException(error);
    }

    internal static void State()
    {
        var state = new GamingMode();
        var game = new GameTarget(42, DateTime.UtcNow, "For Honor") { ExecutablePath = @"C:\Games\ForHonor.exe" };
        Check(GamingMode.IsEligible(game, []) && !GamingMode.IsEligible(game, ["forhonor.EXE"]) &&
            !GamingMode.IsEligible(game, ["For Honor"]) && !GamingMode.IsEligible(null, []), "Game exclusions did not match title and executable.");
        Check(!state.Update(GamingModePreference.Off, true, TimeSpan.Zero), "Off followed the foreground game.");
        Check(state.Update(GamingModePreference.Auto, true, TimeSpan.Zero) && state.Active, "A foreground game did not activate Auto.");
        Check(!state.Update(GamingModePreference.Auto, false, TimeSpan.FromSeconds(1)) && state.Active, "Alt-Tab caused a premature mode change.");
        Check(!state.Update(GamingModePreference.Auto, true, TimeSpan.FromSeconds(2)), "Returning from Alt-Tab changed the mode.");
        Check(state.Update(GamingModePreference.Auto, false, TimeSpan.FromSeconds(5)) && !state.Active, "Auto stayed on after the game closed.");
        Check(state.Update(GamingModePreference.On, false, TimeSpan.FromSeconds(6)) && state.Active, "Manual On requires a detected game.");
        Check(state.Update(GamingModePreference.Off, true, TimeSpan.FromSeconds(7)) && !state.Active, "Manual Off did not override activation.");
        using var fixture = new Fixture();
        new CreatorSettings(GamingMode: GamingModePreference.Auto, GamingExclusions: ["forhonor.exe"]).Save(fixture.Root);
        var restored = CreatorSettings.Load(fixture.Root);
        Check(restored.GamingMode == GamingModePreference.Auto && restored.GamingExclusions!.SequenceEqual(["forhonor.exe"]),
            "Gaming Mode preferences did not survive reload.");
        Console.WriteLine("PASS Gaming Mode policy, exclusions, Alt-Tab grace, manual override and persistence.");
    }

    internal static void ForegroundFixture()
    {
        using var form = new Form { Text = "Bread Clip performance fixture", Size = new Size(230, 120), TopMost = true };
        using var timer = new System.Windows.Forms.Timer { Interval = 90000 };
        timer.Tick += (_, _) => form.Close();
        form.Shown += (_, _) => { form.Activate(); timer.Start(); };
        Application.Run(form);
    }

    internal static async Task RunAsync(TrayApplicationContext context, RecorderWindow window, string evidence)
    {
        State();
        var original = context.Creator;
        var startup = (TaskCompletionSource)typeof(TrayApplicationContext)
            .GetField("_startupReady", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(context)!;
        await startup.Task.WaitAsync(TimeSpan.FromSeconds(15));
        var recording = await context.SetRecordingAsync(true);
        Check(recording && context.RecordingSessions.Count > 0, "The recording fixture could not start hardware capture.");
        var session = context.RecordingSessions[0];
        // The first encoder opens asynchronously after StartAsync returns.
        await Task.Delay(3800);
        Check(!session.Failure.IsCompleted && session.CurrentTimestamp > TimeSpan.Zero, "Capture did not warm up.");
        var settings = (session.FrameRate, session.Quality, session.EncoderDescription, session.CapturesAudio,
            session.CapturesMicrophone, session.CapturesDiscord, context.ReplaySeconds);
        var metrics = (System.Windows.Forms.Timer)typeof(RecorderWindow).GetField("_metricsTimer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        var toolbar = window.Controls.Find("CaptureToolbar", true).OfType<RecordingToolbar>().Single();
        var decorations = (System.Windows.Forms.Timer)typeof(RecordingToolbar).GetField("_selectionClock", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(toolbar)!;
        var ticks = 0; var decorationTicks = 0;
        metrics.Tick += CountMetrics;
        decorations.Tick += CountDecoration;
        var launch = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        if (Path.GetFileNameWithoutExtension(launch.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            launch.ArgumentList.Add(Assembly.GetEntryAssembly()!.Location);
        launch.ArgumentList.Add("gaming-mode-foreground-fixture");
        using var foreground = Process.Start(launch) ?? throw new InvalidOperationException("Could not open the foreground fixture.");
        using var self = Process.GetCurrentProcess();
        var samples = new List<object>();
        try
        {
            for (var i = 0; i < 40 && UiFrameClock.Foreground; i++) await Task.Delay(100);
            Check(!UiFrameClock.Foreground && window.Visible, "The external fixture did not take focus.");
            foreach (var mode in new[] { GamingModePreference.Off, GamingModePreference.On, GamingModePreference.Off, GamingModePreference.On })
            {
                context.SetCreatorSettings(original with { GamingMode = mode });
                await Task.Delay(300);
                var active = mode == GamingModePreference.On;
                Check(context.GamingModeActive == active && context.GamingUiPaused == active && metrics.Enabled != active &&
                    decorations.Enabled != active, "The native window did not apply the Gaming Mode work policy.");
                ticks = decorationTicks = 0;
                self.Refresh(); var cpu = self.TotalProcessorTime;
                var drops = session.CaptureBacklogDrops;
                var clock = Stopwatch.StartNew();
                await Task.Delay(4000);
                self.Refresh();
                Check(!UiFrameClock.Foreground && (active ? ticks == 0 && decorationTicks == 0 : ticks > 0 && decorationTicks > 0),
                    "The measured timer work did not follow the Gaming Mode state.");
                Check(context.RecordingSessions.Contains(session) && !session.Failure.IsCompleted &&
                    settings == (session.FrameRate, session.Quality, session.EncoderDescription, session.CapturesAudio,
                        session.CapturesMicrophone, session.CapturesDiscord, context.ReplaySeconds),
                    "Switching Gaming Mode changed or stopped recording.");
                samples.Add(new { mode = mode.ToString(), seconds = clock.Elapsed.TotalSeconds, metricsTicks = ticks, decorationTicks,
                    cpuPercentOneCore = (self.TotalProcessorTime - cpu).TotalSeconds / clock.Elapsed.TotalSeconds * 100,
                    self.WorkingSet64, self.PrivateMemorySize64, backlogDrops = session.CaptureBacklogDrops - drops });
            }
            var saveClock = Stopwatch.StartNew();
            var saved = await context.SaveAsync(10);
            Check(saved is not null && File.Exists(saved.Path) && new FileInfo(saved.Path).Length > 0 && saved.Result.Duration.TotalSeconds > 1 &&
                saved.Result.AudioSamples > 0 && context.RecordingSessions.Contains(session), "Saving a replay in Gaming Mode did not preserve video and audio.");
            File.WriteAllText(Path.Combine(evidence, "gaming-mode-profile.json"),
                System.Text.Json.JsonSerializer.Serialize(new { samples, saveMilliseconds = saveClock.Elapsed.TotalMilliseconds,
                    clipSeconds = saved!.Result.Duration.TotalSeconds, saved.Result.AudioSamples, session.FrameRate, session.EncoderDescription },
                    new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            foreground.CloseMainWindow();
            await foreground.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            window.Activate();
            if (UiFrameClock.Foreground)
            {
                for (var i = 0; i < 20 && context.GamingUiPaused; i++) await Task.Delay(100);
                Check(context.GamingModeActive && !context.GamingUiPaused && metrics.Enabled && decorations.Enabled,
                    "Returning foreground focus did not resume the interface.");
            }
            else Console.WriteLine("SKIP native focus return: Windows did not transfer foreground focus to the recorder fixture.");
            context.SetCreatorSettings(original with { GamingMode = GamingModePreference.Off });
            Check(!context.GamingUiPaused && metrics.Enabled && decorations.Enabled, "Manual Off did not resume the interface.");
            Console.WriteLine("PASS native Gaming Mode timer profile, uninterrupted hardware recording, replay save with audio, and manual UI resume.");
        }
        finally
        {
            if (!foreground.HasExited) foreground.Kill();
            metrics.Tick -= CountMetrics;
            decorations.Tick -= CountDecoration;
            context.SetCreatorSettings(original);
        }
        void CountMetrics(object? sender, EventArgs args) => ticks++;
        void CountDecoration(object? sender, EventArgs args) => decorationTicks++;
    }
}
