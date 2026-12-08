using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using InstantReplay.Tray;

// Measures resize layout/paint latency, animation frame intervals, and stationary layout
// preservation across all pages: Maximize/Restore, Windows Snap, manual drag, and reversal.
internal static class WindowResizeChecks
{
    private const int WmSysCommand = 0x0112, ScMaximize = 0xF030, ScRestore = 0xF120;
    private const int WmEnterSizeMove = 0x0231, WmExitSizeMove = 0x0232;

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint hWnd, int msg, nint wParam, nint lParam);

    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidDataException(reason);
    }

    private static IEnumerable<Control> All(Control root) =>
        root.Controls.Cast<Control>().SelectMany(child => All(child).Prepend(child));

    private static Dictionary<string, Rectangle> CaptureBounds(RecorderWindow window)
    {
        var map = new Dictionary<string, Rectangle>(StringComparer.Ordinal);
        foreach (var c in All(window))
        {
            if (!c.Visible || string.IsNullOrEmpty(c.Name)) continue;
            map[c.Name] = c.Bounds;
        }
        return map;
    }

    private static void AssertSameStationaryBounds(string label, Dictionary<string, Rectangle> expected, Dictionary<string, Rectangle> actual, List<string> faults)
    {
        foreach (var (name, exp) in expected)
        {
            if (name == "WindowResizeOverlay") continue;
            if (!actual.TryGetValue(name, out var got)) continue;
            var dx = Math.Abs(exp.X - got.X);
            var dy = Math.Abs(exp.Y - got.Y);
            var dw = Math.Abs(exp.Width - got.Width);
            var dh = Math.Abs(exp.Height - got.Height);
            if (dx > 2 || dy > 2 || dw > 2 || dh > 2)
                faults.Add($"{label}: stationary layout drift on {name}: expected {exp}, got {got}");
        }
    }

    private static async Task WaitSettledAsync(RecorderWindow window)
    {
        var clock = Stopwatch.StartNew(); await Task.Delay(20); while (window.Morphing && clock.ElapsedMilliseconds < 4000) await Task.Delay(10);
        Require(!window.Morphing, "The moving picture never gave way to the window.");
        var overlay = window.Controls.Find("WindowResizeOverlay", false).FirstOrDefault();
        if (overlay is not null)
        {
            var prop = overlay.GetType().GetProperty("Completion", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (prop?.GetValue(overlay) is Task task)
                await Task.WhenAny(task, Task.Delay(1200));
        }
        var transitions = window.Controls.OfType<UiTransition>().ToArray();
        foreach (var t in transitions)
            await Task.WhenAny(t.Completion, Task.Delay(1200));
        await Task.Delay(80);
    }

    private static string ReadOverlayMetrics(RecorderWindow window)
    {
        return window.MorphMetrics;
    }

    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        Directory.CreateDirectory(evidence);
        var area = Screen.FromControl(window).WorkingArea;
        var halfW = Math.Min(960, area.Width / 2);
        var fullW = Math.Min(1920, area.Width);
        var fullH = Math.Min(1040, area.Height);
        var quarterH = Math.Max(680, area.Height / 2);

        window.WindowState = FormWindowState.Normal;
        window.Bounds = new Rectangle(area.Left + 40, area.Top + 40, Math.Min(1280, area.Width - 80), Math.Min(800, area.Height - 80));
        window.Activate();
        await Task.Delay(400);

        var sidebar = All(window).OfType<NavigationSidebar>().Single(m => m.Name == "Sidebar");
        Button PageButton(string name) => sidebar.Controls.OfType<Button>().Single(b => b.Text == name);

        var report = new List<string>();
        var faults = new List<string>();
        void Log(string line) { Console.WriteLine(line); report.Add(line); }

        async Task GoToPageAsync(string page)
        {
            if (page == "Edit Clip")
            {
                window.OpenClip(window.Gallery.Clips.First());
                await window.PreviewLoad;
                await WaitSettledAsync(window);
                if (!window.InspectorExpanded) { window.ToggleInspector(); await window.InspectorMotion; }
                for (var w = 0; w < 30 && window.Editor.Timeline.AnalyzingAudio; w++) await Task.Delay(50);
                await WaitSettledAsync(window);
                window.Preview.Pause();
            }
            else
            {
                PageButton(page).PerformClick();
                await WaitSettledAsync(window);
            }
            await Task.Delay(250);
        }

        async Task<double> MeasureActionAsync(Action action)
        {
            var ticks = new List<double>();
            var sw = Stopwatch.StartNew();
            void OnTick() => ticks.Add(sw.Elapsed.TotalMilliseconds);
            UiFrameClock.PassiveTick += OnTick;
            try
            {
                var start = sw.Elapsed.TotalMilliseconds;
                action();
                var commitMs = sw.Elapsed.TotalMilliseconds - start;
                await WaitSettledAsync(window);
                return commitMs;
            }
            finally
            {
                UiFrameClock.PassiveTick -= OnTick;
            }
        }

        foreach (var page in new[] { "Home", "Clips", "Edit Clip", "Settings", "Customisation" })
        {
            await GoToPageAsync(page);

            // Reset to standard restored baseline (1280x800).
            UiMotion.ForceReduced = true;
            window.WindowState = FormWindowState.Normal;
            window.Bounds = new Rectangle(area.Left + 40, area.Top + 40, Math.Min(1280, area.Width - 80), Math.Min(800, area.Height - 80));
            Application.DoEvents();
            await WaitSettledAsync(window);

            // Warm up one Maximize -> Restore pass while reduced so dynamic layout
            // caches (such as WaveformTimeline automatic height and header fit) settle
            // identically before recording expected stationary bounds.
            SendMessage(window.Handle, WmSysCommand, ScMaximize, 0);
            Application.DoEvents();
            await WaitSettledAsync(window);
            await Task.Delay(120);
            SendMessage(window.Handle, WmSysCommand, ScRestore, 0);
            Application.DoEvents();
            await WaitSettledAsync(window);
            await Task.Delay(120);

            SendMessage(window.Handle, WmSysCommand, ScMaximize, 0);
            Application.DoEvents();
            await WaitSettledAsync(window);
            await Task.Delay(160);
            Application.DoEvents();
            var expectedMaximized = CaptureBounds(window);

            SendMessage(window.Handle, WmSysCommand, ScRestore, 0);
            Application.DoEvents();
            await WaitSettledAsync(window);
            await Task.Delay(160);
            Application.DoEvents();
            var expectedRestored = CaptureBounds(window);
            UiMotion.ForceReduced = false;

            // 1. Maximize
            var maxCommit = await MeasureActionAsync(() => SendMessage(window.Handle, WmSysCommand, ScMaximize, 0));
            var maxOverlay = ReadOverlayMetrics(window);
            Require(maxOverlay.StartsWith("Morph:", StringComparison.Ordinal), $"{page} Maximize did not run the window motion ({maxOverlay}).");
            AssertSameStationaryBounds($"{page} Max", expectedMaximized, CaptureBounds(window), faults);

            // 2. Restore
            var restCommit = await MeasureActionAsync(() => SendMessage(window.Handle, WmSysCommand, ScRestore, 0));
            var restOverlay = ReadOverlayMetrics(window);
            Require(restOverlay.StartsWith("Morph:", StringComparison.Ordinal), $"{page} Restore did not run the window motion ({restOverlay}).");
            AssertSameStationaryBounds($"{page} Restore", expectedRestored, CaptureBounds(window), faults);

            // 3. Snap: Full -> Half-screen -> Quarter-screen -> Full
            window.Bounds = new Rectangle(area.Left, area.Top, fullW, fullH);
            Application.DoEvents();
            await WaitSettledAsync(window);

            var halfCommit = await MeasureActionAsync(() => { window.Bounds = new Rectangle(area.Left, area.Top, halfW, fullH); window.Update(); });
            var halfOverlay = ReadOverlayMetrics(window);
            Require(halfOverlay.StartsWith("Morph:", StringComparison.Ordinal), $"{page} HalfSnap did not run the window motion ({halfOverlay}).");

            var quarterCommit = await MeasureActionAsync(() => { window.Bounds = new Rectangle(area.Left, area.Top, halfW, quarterH); window.Update(); });
            var quarterOverlay = ReadOverlayMetrics(window);
            Require(quarterOverlay.StartsWith("Morph:", StringComparison.Ordinal), $"{page} QuarterSnap did not run the window motion ({quarterOverlay}).");

            // 4. Continuous Manual Drag (horizontal, vertical, diagonal)
            var baseW = Math.Min(1100, area.Width - 100);
            var baseH = Math.Min(760, area.Height - 100);
            window.Bounds = new Rectangle(area.Left + 20, area.Top + 20, baseW, baseH);
            Application.DoEvents();
            await WaitSettledAsync(window);

            var stepTimes = new List<double>(24);
            var setSizeTimes = new List<double>(24);
            var doEventsTimes = new List<double>(24);
            var updateTimes = new List<double>(24);
            var baseTimes = new List<double>(24);
            var syncTimes = new List<double>(24);
            var regTimes = new List<double>(24);
            var snapTimes = new List<double>(24);
            RecorderWindow.DragStepTrace = (b, sy, r, sn) =>
            {
                baseTimes.Add(b);
                syncTimes.Add(sy);
                regTimes.Add(r);
                snapTimes.Add(sn);
            };
            SendMessage(window.Handle, WmEnterSizeMove, 0, 0);
            var stepClock = new Stopwatch();
            var phaseClock = new Stopwatch();
            try
            {
                for (var i = 1; i <= 24; i++)
                {
                    var w = i <= 8 ? baseW + i * 32 : i <= 16 ? baseW + 256 : baseW + 256 - (i - 16) * 28;
                    var h = i <= 8 ? baseH : i <= 16 ? baseH + (i - 8) * 24 : baseH + 192 - (i - 16) * 20;
                    stepClock.Restart();
                    phaseClock.Restart();
                    window.Size = new Size(Math.Min(w, area.Width - 40), Math.Min(h, area.Height - 40));
                    phaseClock.Stop();
                    setSizeTimes.Add(phaseClock.Elapsed.TotalMilliseconds);

                    phaseClock.Restart();
                    Application.DoEvents();
                    phaseClock.Stop();
                    doEventsTimes.Add(phaseClock.Elapsed.TotalMilliseconds);

                    phaseClock.Restart();
                    window.Update();
                    phaseClock.Stop();
                    updateTimes.Add(phaseClock.Elapsed.TotalMilliseconds);

                    stepClock.Stop();
                    stepTimes.Add(stepClock.Elapsed.TotalMilliseconds);
                }
            }
            finally
            {
                RecorderWindow.DragStepTrace = null;
            }
            var endSw = Stopwatch.StartNew();
            SendMessage(window.Handle, WmExitSizeMove, 0, 0);
            await WaitSettledAsync(window);
            var endMs = endSw.Elapsed.TotalMilliseconds;

            static double Pct(List<double> values, double q)
            {
                if (values.Count == 0) return 0;
                var s = values.Order().ToArray();
                return s[Math.Clamp((int)(s.Length * q), 0, s.Length - 1)];
            }

            stepTimes.Sort();
            var p50 = stepTimes[stepTimes.Count / 2];
            var p95 = stepTimes[(int)(stepTimes.Count * 0.95)];
            var maxStep = stepTimes[^1];
            var snapCount = snapTimes.Count(v => v > 0.1);

            Log($"PAGE {page,-14} | Max {maxCommit,5:0.0}ms ({maxOverlay}) | Rest {restCommit,5:0.0}ms ({restOverlay}) | HalfSnap {halfCommit,5:0.0}ms ({halfOverlay}) | QSnap {quarterCommit,5:0.0}ms ({quarterOverlay}) | Drag p50={p50:0.0}ms p95={p95:0.0}ms max={maxStep:0.0}ms end={endMs:0.0}ms");
            Log($"DRAG-PROFILE {page,-14} | tot p50={p50:0.0} p95={p95:0.0} | setSize p50={Pct(setSizeTimes, 0.5):0.0} p95={Pct(setSizeTimes, 0.95):0.0} (base={Pct(baseTimes, 0.5):0.0} sync={Pct(syncTimes, 0.5):0.0} reg={Pct(regTimes, 0.5):0.0} snap={Pct(snapTimes, 0.5):0.0} p95={Pct(snapTimes, 0.95):0.0} [{snapCount}s]) | doEvents p50={Pct(doEventsTimes, 0.5):0.0} p95={Pct(doEventsTimes, 0.95):0.0} | update p50={Pct(updateTimes, 0.5):0.0} p95={Pct(updateTimes, 0.95):0.0}");
        }

        // 5. Rapid consecutive state changes & mid-animation reversal on Home and Edit Clip
        foreach (var page in new[] { "Home", "Edit Clip" })
        {
            await GoToPageAsync(page);
            SendMessage(window.Handle, WmSysCommand, ScMaximize, 0);
            await Task.Delay(55);
            SendMessage(window.Handle, WmSysCommand, ScRestore, 0);
            await Task.Delay(55);
            window.Bounds = new Rectangle(area.Left, area.Top, halfW, fullH);
            await Task.Delay(55);
            SendMessage(window.Handle, WmSysCommand, ScMaximize, 0);
            await WaitSettledAsync(window);
            SendMessage(window.Handle, WmSysCommand, ScRestore, 0);
            await WaitSettledAsync(window);
            var stuck = window.Controls.Find("WindowResizeOverlay", false).FirstOrDefault()?.Visible == true || window.Morphing;
            Require(!stuck, $"{page}: WindowResizeOverlay remained visible after rapid reversal.");
            Log($"PASS rapid reversal {page}");
        }

        // 6. Reduced motion verification
        UiMotion.ForceReduced = true;
        try
        {
            await GoToPageAsync("Home");
            SendMessage(window.Handle, WmSysCommand, ScMaximize, 0);
            await WaitSettledAsync(window);
            var overlayVisible = window.Controls.Find("WindowResizeOverlay", false).FirstOrDefault()?.Visible == true || window.Morphing;
            Require(!overlayVisible, "WindowResizeOverlay activated while reduced motion was enabled.");
            SendMessage(window.Handle, WmSysCommand, ScRestore, 0);
            await WaitSettledAsync(window);
            Log("PASS reduced motion resize");
        }
        finally { UiMotion.ForceReduced = false; }

        // How it looks on the real screen is filmed by window-drag.
        File.WriteAllLines(Path.Combine(evidence, "resize-benchmark.txt"), report);
        foreach (var f in faults) Log("FAULT " + f);
        Require(faults.Count == 0, $"{faults.Count} stationary layout drift faults.");

        Log("PASS window-resize");
    }
}
