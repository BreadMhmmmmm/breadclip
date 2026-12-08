using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using InstantReplay.Tray;

// The window thrown about by its title bar, as a person does it, while the real screen is
// filmed from outside the app. RESIZE_FILM names the recorder (ffmpeg).
internal static class WindowDragChecks
{
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput { internal uint Type, Gap; internal int X, Y; internal uint Data, Flags, Time; internal nint Extra; }
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, MouseInput[] inputs, int size);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint window, int message, nint w, nint l);
    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }
    private static void Button(bool down) => SendInput(1, [new MouseInput { Flags = down ? 2u : 4u }], Marshal.SizeOf<MouseInput>());
    private static void MoveTo(Point to)
    {
        var all = SystemInformation.VirtualScreen;
        SendInput(1, [new MouseInput { X = (int)Math.Round((to.X - all.X + .5) * 65536 / all.Width), Y = (int)Math.Round((to.Y - all.Y + .5) * 65536 / all.Height), Flags = 0x8000 | 0x4000 | 1 }], Marshal.SizeOf<MouseInput>());
    }

    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        Directory.CreateDirectory(evidence); var area = Screen.PrimaryScreen!.WorkingArea; var screen = Screen.PrimaryScreen.Bounds;
        var only = Environment.GetEnvironmentVariable("RESIZE_ONLY")?.Split(',');
        var home = new Rectangle(area.Left + 620, area.Top + 260, 1240, 939);
        var mouse = Cursor.Position; var faults = new List<string>();
        Point Caption() => new(window.Left + window.Width / 2, window.Top + (window.WindowState == FormWindowState.Maximized ? 20 : 14));
        void Over(Point point) { var hit = GetAncestor(WindowFromPoint(point), 2); Require(hit == window.Handle, $"Another window is over the test window at {point}."); }

        var trace = new System.Collections.Concurrent.ConcurrentQueue<string>(); var since = Stopwatch.StartNew(); void Trace(string line) => trace.Enqueue($"{since.ElapsedMilliseconds} {line}");
        System.Collections.Concurrent.ConcurrentQueue<string> Lines() => trace;
        async Task Film(string name, Action act, Func<bool> ended)
        {
            if (only is not null && !only.Any(name.Contains)) { await Task.Run(act); await Task.Delay(900); return; }
            Process? film = null; var file = Path.GetFullPath(Path.Combine(evidence, name + ".mkv"));
            if (Environment.GetEnvironmentVariable("RESIZE_FILM") is { Length: > 0 } recorder)
            {
                film = Process.Start(new ProcessStartInfo(recorder, $"-y -hide_banner -loglevel error -f lavfi -i ddagrab=output_idx=0:framerate=120:draw_mouse=1 -t 3.4 -c:v h264_nvenc -preset p1 -qp 18 \"{file}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true })!;
                await Task.Delay(1100);
            }
            await Task.Run(act); await Task.Delay(1000);
            if (film is not null) { await film.WaitForExitAsync(); var said = await film.StandardError.ReadToEndAsync(); if (film.ExitCode != 0) faults.Add($"{name}: not filmed: {said}"); film.Dispose(); }
            if (!ended()) faults.Add($"{name}: ended {window.WindowState} at {window.Bounds}");
            if (window.Opacity < 1 || !window.Visible) faults.Add($"{name}: the window was left hidden");
            while (Environment.GetEnvironmentVariable("RESIZE_TRACE") == "1" && Lines().TryDequeue(out var line)) Console.WriteLine("   " + line);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}: {window.WindowState} {window.Bounds}; {window.MorphMetrics}"));
        }
        RecorderWindow.MoveTrace = t => { if (!t.StartsWith("> 216") ) Trace(t); };
        var carried = false; window.ResizeBegin += (_, _) => carried = true; window.ResizeEnd += (_, _) => carried = false;
        window.ResizeBegin += (_, _) => Trace("move begins"); window.ResizeEnd += (_, _) => Trace($"move ends {window.WindowState} {window.Bounds}"); window.SizeChanged += (_, _) => Trace($"size {window.WindowState} {window.Bounds}");
        void Glide(Point from, Point to, int ms)
        {
            var clock = Stopwatch.StartNew();
            for (; ; ) { var t = Math.Min(1, clock.Elapsed.TotalMilliseconds / ms); var e = t * t * (3 - 2 * t); var want = new Point((int)(from.X + (to.X - from.X) * e), (int)(from.Y + (to.Y - from.Y) * e)); MoveTo(want); if (t >= 1) return; Thread.Sleep(4); var got = Cursor.Position; if (Math.Abs(got.X - want.X) + Math.Abs(got.Y - want.Y) > 30) { Trace($"pointer wanted {want}, is {got}"); throw new InvalidDataException("Somebody else is using the mouse."); } }
        }
        void Go(Point to) { for (var i = 0; i < 20; i++) { Cursor.Position = to; Thread.Sleep(30); if (Cursor.Position == to) return; } throw new InvalidDataException($"The pointer will not go to {to}."); }
        void Drag(Point from, Point to, int ms, int hold) { Go(from); Thread.Sleep(60); Over(from); Trace($"down at {Cursor.Position}, window {window.Bounds}"); Button(true); try { Thread.Sleep(50); Glide(from, to, ms); Thread.Sleep(hold); } finally { Button(false); Trace($"up at {Cursor.Position}"); } }

        try
        {
            window.TopMost = false; window.WindowState = FormWindowState.Normal; window.Bounds = home; window.Activate(); await Task.Delay(1200);
            foreach (var page in (Environment.GetEnvironmentVariable("RESIZE_PAGES") ?? "Home").Split(','))
            {
                if (page == "Edit Clip") { window.OpenClip(window.Gallery.Clips.First()); await window.PreviewLoad; await Task.Delay(2500); }
                else { window.Controls.Find("Sidebar", true).Single().Controls.OfType<Button>().Single(b => b.Text == page).PerformClick(); await Task.Delay(900); }
                var p = page.Replace(" ", "").ToLowerInvariant();
                await Film($"{p}-1-drag-to-top", () => Drag(Caption(), new(screen.Width / 2 + 640, screen.Top), 350, 80), () => window.WindowState == FormWindowState.Maximized);
                await Film($"{p}-2-drag-down", () => Drag(Caption(), new(screen.Width / 2 + 60, 420), 500, 150), () => window.WindowState == FormWindowState.Normal && window.Size == home.Size);
                await Film($"{p}-3-drag-to-left", () => Drag(Caption(), new(screen.Left + 4, 600), 400, 250), () => window.Width is > 1200 and < 1400 && window.Height > area.Height - 20);
                await Film($"{p}-4-drag-off-left", () => Drag(Caption(), new(1200, 400), 450, 150), () => window.Size == home.Size);
                await Film($"{p}-5-button-maximise", () => PostMessage(window.Handle, 0x112, 0xF030, 0), () => window.WindowState == FormWindowState.Maximized);
                await Film($"{p}-6-button-restore", () => PostMessage(window.Handle, 0x112, 0xF120, 0), () => window.WindowState == FormWindowState.Normal && window.Size == home.Size);
                await Film($"{p}-7-double-click", () => { var at = Caption(); Go(at); Thread.Sleep(60); Over(at); for (var i = 0; i < 2; i++) { Button(true); Thread.Sleep(25); Button(false); Thread.Sleep(50); } }, () => window.WindowState == FormWindowState.Maximized);
                await Film($"{p}-8-flick-down-and-up", () => { Drag(Caption(), new(screen.Width / 2, 300), 160, 0); Thread.Sleep(120); while (carried) Thread.Sleep(10); Drag(window.Invoke(Caption), new(screen.Width / 2 + 640, screen.Top), 160, 60); }, () => window.WindowState == FormWindowState.Maximized);
                window.WindowState = FormWindowState.Normal; window.Bounds = home; await Task.Delay(900);
                // Edge drags: right edge crossing sidebar collapse width (~1180 px), bottom edge, and bottom-right corner.
                Rectangle Bounds() => window.Invoke(() => window.Bounds);
                Point RightEdge() { var b = Bounds(); return new(b.Right - 4, b.Top + b.Height / 2); }
                Point BottomEdge() { var b = Bounds(); return new(b.Left + b.Width / 2, b.Bottom - 4); }
                Point CornerEdge() { var b = Bounds(); return new(b.Right - 5, b.Bottom - 5); }
                await Film($"{p}-9-edge-right", () => { var b = Bounds(); Drag(RightEdge(), new(b.Left + 1110, b.Top + b.Height / 2), 450, 80); b = Bounds(); Drag(RightEdge(), new(b.Left + 1500, b.Top + b.Height / 2), 220, 120); }, () => window.WindowState == FormWindowState.Normal && window.Width >= 1450);
                window.Bounds = home; await Task.Delay(500);
                await Film($"{p}-10-edge-bottom", () => { var b = Bounds(); Drag(BottomEdge(), new(b.Left + b.Width / 2, Math.Min(area.Bottom - 20, b.Top + 1140)), 400, 80); b = Bounds(); Drag(BottomEdge(), new(b.Left + b.Width / 2, b.Top + 960), 200, 120); }, () => window.WindowState == FormWindowState.Normal && window.Height is >= 939 and <= 1000);
                window.Bounds = home; await Task.Delay(500);
                await Film($"{p}-11-edge-corner", () => { var b = Bounds(); Drag(CornerEdge(), new(b.Left + 1110, Math.Min(area.Bottom - 20, b.Top + 1060)), 400, 80); b = Bounds(); Drag(CornerEdge(), new(b.Left + 1480, b.Top + 960), 220, 120); }, () => window.WindowState == FormWindowState.Normal && window.Width >= 1420);
                window.WindowState = FormWindowState.Normal; window.Bounds = home; await Task.Delay(900);
            }
        }
        catch { foreach (var line in trace) Console.WriteLine("   " + line); throw; }
        finally { Button(false); Cursor.Position = mouse; }
        foreach (var fault in faults) Console.WriteLine("FAULT " + fault);
        Require(faults.Count == 0, "The window did not end as it should."); Console.WriteLine("PASS window-drag");
    }
}
