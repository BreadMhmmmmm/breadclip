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
        var overlay = window.Controls.Find("WindowResizeOverlay", false).FirstOrDefault();
        if (overlay is null) return "no-overlay";
        var prop = overlay.GetType().GetProperty("LastMetricsSummary", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        return prop?.GetValue(overlay)?.ToString() ?? "no-metrics";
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
            Require(maxOverlay.StartsWith("Spring:", StringComparison.Ordinal), $"{page} Maximize did not run Apple Spring overlay ({maxOverlay}).");
            AssertSameStationaryBounds($"{page} Max", expectedMaximized, CaptureBounds(window), faults);

            // 2. Restore
            var restCommit = await MeasureActionAsync(() => SendMessage(window.Handle, WmSysCommand, ScRestore, 0));
            var restOverlay = ReadOverlayMetrics(window);
            Require(restOverlay.StartsWith("Spring:", StringComparison.Ordinal), $"{page} Restore did not run Apple Spring overlay ({restOverlay}).");
            AssertSameStationaryBounds($"{page} Restore", expectedRestored, CaptureBounds(window), faults);

            // 3. Snap: Full -> Half-screen -> Quarter-screen -> Full
            window.Bounds = new Rectangle(area.Left, area.Top, fullW, fullH);
            Application.DoEvents();
            await WaitSettledAsync(window);

            var halfCommit = await MeasureActionAsync(() => { window.Bounds = new Rectangle(area.Left, area.Top, halfW, fullH); window.Update(); });
            var halfOverlay = ReadOverlayMetrics(window);
            Require(halfOverlay.StartsWith("Snap:", StringComparison.Ordinal), $"{page} HalfSnap did not run Precision Snap overlay ({halfOverlay}).");

            var quarterCommit = await MeasureActionAsync(() => { window.Bounds = new Rectangle(area.Left, area.Top, halfW, quarterH); window.Update(); });
            var quarterOverlay = ReadOverlayMetrics(window);
            Require(quarterOverlay.StartsWith("Snap:", StringComparison.Ordinal), $"{page} QuarterSnap did not run Precision Snap overlay ({quarterOverlay}).");

            // 4. Continuous Manual Drag (horizontal, vertical, diagonal)
            var baseW = Math.Min(1100, area.Width - 100);
            var baseH = Math.Min(760, area.Height - 100);
            window.Bounds = new Rectangle(area.Left + 20, area.Top + 20, baseW, baseH);
            Application.DoEvents();
            await WaitSettledAsync(window);

            var stepTimes = new List<double>();
            SendMessage(window.Handle, WmEnterSizeMove, 0, 0);
            var stepClock = new Stopwatch();
            for (var i = 1; i <= 24; i++)
            {
                var w = i <= 8 ? baseW + i * 32 : i <= 16 ? baseW + 256 : baseW + 256 - (i - 16) * 28;
                var h = i <= 8 ? baseH : i <= 16 ? baseH + (i - 8) * 24 : baseH + 192 - (i - 16) * 20;
                stepClock.Restart();
                window.Size = new Size(Math.Min(w, area.Width - 40), Math.Min(h, area.Height - 40));
                Application.DoEvents();
                window.Update();
                stepClock.Stop();
                stepTimes.Add(stepClock.Elapsed.TotalMilliseconds);
            }
            var endSw = Stopwatch.StartNew();
            SendMessage(window.Handle, WmExitSizeMove, 0, 0);
            await WaitSettledAsync(window);
            var endMs = endSw.Elapsed.TotalMilliseconds;

            stepTimes.Sort();
            var p50 = stepTimes[stepTimes.Count / 2];
            var p95 = stepTimes[(int)(stepTimes.Count * 0.95)];
            var maxStep = stepTimes[^1];

            Log($"PAGE {page,-14} | Max {maxCommit,5:0.0}ms ({maxOverlay}) | Rest {restCommit,5:0.0}ms ({restOverlay}) | HalfSnap {halfCommit,5:0.0}ms ({halfOverlay}) | QSnap {quarterCommit,5:0.0}ms ({quarterOverlay}) | Drag p50={p50:0.0}ms p95={p95:0.0}ms max={maxStep:0.0}ms end={endMs:0.0}ms");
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
            var stuck = window.Controls.Find("WindowResizeOverlay", false).FirstOrDefault()?.Visible == true;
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
            var overlayVisible = window.Controls.Find("WindowResizeOverlay", false).FirstOrDefault()?.Visible == true;
            Require(!overlayVisible, "WindowResizeOverlay activated while reduced motion was enabled.");
            SendMessage(window.Handle, WmSysCommand, ScRestore, 0);
            await WaitSettledAsync(window);
            Log("PASS reduced motion resize");
        }
        finally { UiMotion.ForceReduced = false; }

        // 7. Frame-by-frame FLIP trajectory assertions + contact sheets (1440p & 1080p)
        await RunVisualSequenceChecksAsync(window, area, evidence, GoToPageAsync, Log);

        File.WriteAllLines(Path.Combine(evidence, "resize-benchmark.txt"), report);
        foreach (var f in faults) Log("FAULT " + f);
        Require(faults.Count == 0, $"{faults.Count} stationary layout drift faults.");

        Log("PASS window-resize");
    }

    private sealed record CapturedFrame(int Index, double ElapsedMs, ResizeRegion[] Regions, Bitmap Image);

    private static async Task RunVisualSequenceChecksAsync(
        RecorderWindow window,
        Rectangle area,
        string evidence,
        Func<string, Task> goToPageAsync,
        Action<string> log)
    {
        var sheetsDir = Path.Combine(evidence, "contact-sheets");
        Directory.CreateDirectory(sheetsDir);

        async Task CaptureSequenceAsync(string name, Func<Task> triggerAndRun, string trackKey, bool requireTravel)
        {
            var captured = new List<CapturedFrame>(64);
            void OnFrame(int idx, double ms, ResizeRegion[] regs, Bitmap bmp)
            {
                captured.Add(new CapturedFrame(idx, ms, regs, new Bitmap(bmp)));
            }
            window.ResizeAnimator.DebugFrameCaptured = OnFrame;
            try
            {
                await triggerAndRun();
                await WaitSettledAsync(window);
            }
            finally
            {
                window.ResizeAnimator.DebugFrameCaptured = null;
            }

            try
            {
                Require(captured.Count >= 8, $"{name}: expected >= 8 animation frames, got {captured.Count}.");
                var tracked = captured
                    .Select(f => (f.Index, f.ElapsedMs, Region: f.Regions.FirstOrDefault(r => r.Key == trackKey)))
                    .Where(x => !x.Region.Bounds.IsEmpty)
                    .ToArray();
                Require(tracked.Length >= 8, $"{name}: '{trackKey}' missing in captured frames ({tracked.Length}).");

                var start = tracked[0].Region.Bounds;
                var end = tracked[^1].Region.Bounds;
                var totalDx = end.X - start.X;
                var totalDy = end.Y - start.Y;
                var totalDist = Math.Sqrt(totalDx * totalDx + totalDy * totalDy);
                if (requireTravel)
                    Require(totalDist >= 30, $"{name}: '{trackKey}' did not physically travel ({start} -> {end}, dist={totalDist:0.0}px).");

                var maxStepPx = 0.0;
                for (var i = 1; i < tracked.Length; i++)
                {
                    if (tracked[i].Index <= tracked[i - 1].Index) continue; // New segment after rapid reversal
                    var prev = tracked[i - 1].Region.Bounds;
                    var cur = tracked[i].Region.Bounds;
                    var stepDist = Math.Sqrt(Math.Pow(cur.X - prev.X, 2) + Math.Pow(cur.Y - prev.Y, 2));
                    maxStepPx = Math.Max(maxStepPx, stepDist);
                }
                var maxJumpFrac = totalDist > 20 ? maxStepPx / totalDist : 0;
                if (requireTravel)
                    Require(maxJumpFrac <= 0.35, $"{name}: '{trackKey}' single-frame jump {maxJumpFrac:P1} too large (>35%).");
                else
                    Require(maxStepPx <= Math.Max(220, window.Width * 0.14), $"{name}: '{trackKey}' single-frame reversal jump {maxStepPx:0.0}px too large.");

                SaveContactSheet(name, trackKey, captured, window, Path.Combine(sheetsDir, $"{name}.png"));
                log($"VISUAL {name,-28} | frames={captured.Count,3} | {trackKey}: {start.X},{start.Y} {start.Width}x{start.Height} -> {end.X},{end.Y} {end.Width}x{end.Height} | maxStep={maxJumpFrac:P0}");
            }
            finally
            {
                foreach (var f in captured) f.Image.Dispose();
            }
        }

        // Home at 1440p (or max work area)
        var w1440 = Math.Min(2560, area.Width);
        var h1440 = Math.Min(1392, area.Height);
        var compactW = Math.Max(window.MinimumSize.Width + 20, Math.Min(1140, area.Width - 80));
        var compactH = Math.Max(window.MinimumSize.Height + 20, Math.Min(940, area.Height - 40));

        await goToPageAsync("Home");

        // 1440p Restored -> Maximized
        UiMotion.ForceReduced = true;
        window.WindowState = FormWindowState.Normal;
        window.Bounds = new Rectangle(area.Left + 40, area.Top + 40, compactW, compactH);
        Application.DoEvents();
        window.Update();
        await WaitSettledAsync(window);
        await Task.Delay(120);
        Application.DoEvents();
        UiMotion.ForceReduced = false;

        await CaptureSequenceAsync("home-compact-to-max-1440", () =>
        {
            SendMessage(window.Handle, WmSysCommand, ScMaximize, 0);
            return Task.CompletedTask;
        }, "dock-save", requireTravel: true);

        await CaptureSequenceAsync("home-max-to-compact-1440", () =>
        {
            SendMessage(window.Handle, WmSysCommand, ScRestore, 0);
            return Task.CompletedTask;
        }, "dock-save", requireTravel: true);

        // 1440p Half-Screen Snap
        window.WindowState = FormWindowState.Normal;
        window.Bounds = new Rectangle(area.Left, area.Top, w1440, h1440);
        Application.DoEvents();
        await WaitSettledAsync(window);
        await CaptureSequenceAsync("home-half-snap-1440", () =>
        {
            window.Bounds = new Rectangle(area.Left, area.Top, Math.Min(1280, area.Width / 2), h1440);
            window.Update();
            return Task.CompletedTask;
        }, "dock-save", requireTravel: true);

        // 1080p simulation (1920x1040 -> 960x1040 half snap & 1120x740 compact snap)
        var w1080 = Math.Min(1920, area.Width);
        var h1080 = Math.Min(1040, area.Height);
        window.Bounds = new Rectangle(area.Left, area.Top, w1080, h1080);
        Application.DoEvents();
        await WaitSettledAsync(window);
        await CaptureSequenceAsync("home-half-snap-1080", () =>
        {
            window.Bounds = new Rectangle(area.Left, area.Top, w1080 / 2, h1080);
            window.Update();
            return Task.CompletedTask;
        }, "dock-save", requireTravel: true);

        // Rapid Reversal (Maximize -> 80ms -> Restore)
        window.WindowState = FormWindowState.Normal;
        window.Bounds = new Rectangle(area.Left + 40, area.Top + 40, compactW, compactH);
        Application.DoEvents();
        await WaitSettledAsync(window);
        await CaptureSequenceAsync("home-rapid-reversal", async () =>
        {
            SendMessage(window.Handle, WmSysCommand, ScMaximize, 0);
            await Task.Delay(80);
            SendMessage(window.Handle, WmSysCommand, ScRestore, 0);
        }, "dock-save", requireTravel: false);

        // Clips & Settings contact sheets
        await goToPageAsync("Clips");
        window.Bounds = new Rectangle(area.Left, area.Top, w1080, h1080);
        Application.DoEvents();
        await WaitSettledAsync(window);
        await CaptureSequenceAsync("clips-half-snap-1080", () =>
        {
            window.Bounds = new Rectangle(area.Left, area.Top, w1080 / 2, h1080);
            window.Update();
            return Task.CompletedTask;
        }, "clips-toolbar", requireTravel: true);

        await goToPageAsync("Settings");
        window.Bounds = new Rectangle(area.Left + 40, area.Top + 40, compactW, compactH);
        Application.DoEvents();
        await WaitSettledAsync(window);
        await CaptureSequenceAsync("settings-compact-to-max", () =>
        {
            SendMessage(window.Handle, WmSysCommand, ScMaximize, 0);
            return Task.CompletedTask;
        }, "settings-card-0", requireTravel: false);
        SendMessage(window.Handle, WmSysCommand, ScRestore, 0);
        await WaitSettledAsync(window);
    }

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(nint hwnd, nint hdcBlt, uint nFlags);

    private static void SaveContactSheet(string title, string trackKey, List<CapturedFrame> frames, Form settledWindow, string path)
    {
        const int cols = 4;
        const int maxTiles = 7; // 7 transition frames + 1 settled frame = 8 tiles (4x2)
        var picked = new List<CapturedFrame>(maxTiles);
        if (frames.Count <= maxTiles)
        {
            picked.AddRange(frames);
        }
        else
        {
            for (var i = 0; i < maxTiles; i++)
            {
                var idx = (int)Math.Round(i * (frames.Count - 1) / (double)(maxTiles - 1));
                picked.Add(frames[idx]);
            }
        }

        const int tileW = 480;
        const int tileH = 290;
        const int headerH = 26;
        const int pad = 10;
        var rows = (int)Math.Ceiling((picked.Count + 1) / (double)cols);
        using var sheet = new Bitmap(cols * (tileW + pad) + pad, rows * (tileH + headerH + pad) + pad + 32);
        using var g = Graphics.FromImage(sheet);
        g.Clear(Color.FromArgb(16, 16, 20));
        using var titleFont = new Font("Segoe UI", 12, FontStyle.Bold);
        using var labelFont = new Font("Segoe UI", 9, FontStyle.Bold);
        g.DrawString($"{title}  ({frames.Count} frames total)", titleFont, Brushes.White, pad, 6);

        void DrawTile(int slot, string caption, Image src, Rectangle? highlight)
        {
            var col = slot % cols;
            var row = slot / cols;
            var x = pad + col * (tileW + pad);
            var y = 32 + pad + row * (tileH + headerH + pad);
            g.DrawString(caption, labelFont, Brushes.LightGray, x, y);
            var dest = new Rectangle(x, y + headerH, tileW, tileH);
            g.FillRectangle(Brushes.Black, dest);
            var scale = Math.Min(tileW / (float)Math.Max(1, src.Width), tileH / (float)Math.Max(1, src.Height));
            var dw = (int)Math.Round(src.Width * scale);
            var dh = (int)Math.Round(src.Height * scale);
            var dx = dest.X + (tileW - dw) / 2;
            var dy = dest.Y + (tileH - dh) / 2;
            g.DrawImage(src, new Rectangle(dx, dy, dw, dh));
            if (highlight is { Width: > 0, Height: > 0 } h)
            {
                using var pen = new Pen(Color.Lime, 2);
                g.DrawRectangle(pen, dx + h.X * scale, dy + h.Y * scale, Math.Max(2, h.Width * scale), Math.Max(2, h.Height * scale));
            }
        }

        for (var i = 0; i < picked.Count; i++)
        {
            var f = picked[i];
            var reg = f.Regions.FirstOrDefault(r => r.Key == trackKey);
            var b = reg.Bounds;
            var cap = $"F{f.Index}  {f.ElapsedMs:0}ms  |  {b.X},{b.Y} {b.Width}x{b.Height}";
            DrawTile(i, cap, f.Image, b);
        }

        using var settledBmp = new Bitmap(Math.Max(1, settledWindow.Width), Math.Max(1, settledWindow.Height));
        using (var sg = Graphics.FromImage(settledBmp))
        {
            var dc = sg.GetHdc();
            try { PrintWindow(settledWindow.Handle, dc, 2); }
            finally { sg.ReleaseHdc(dc); }
        }
        DrawTile(picked.Count, $"SETTLED ({settledWindow.ClientSize.Width}x{settledWindow.ClientSize.Height})", settledBmp, null);
        sheet.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }
}
