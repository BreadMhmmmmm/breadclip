using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using InstantReplay.Tray;

// How the editing pane really moves on screen: the first open, later ones, and under the pointer.
internal static class PaneMotionChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    [DllImport("user32.dll")] private static extern bool PostMessage(nint window, int message, nint w, nint l);
    private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Flags)!.GetValue(owner)!;
    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }

    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        var area = Screen.FromControl(window).WorkingArea; window.WindowState = FormWindowState.Normal; window.Location = area.Location; window.Size = area.Size;
        window.GetType().GetField("_inspectorExpanded", Flags)!.SetValue(window, false);
        window.OpenClip(window.Gallery.Clips.First()); await window.PreviewLoad; await window.Controls.OfType<UiTransition>().Single().Completion; await Task.Delay(1500);
        var host = Field<Control>(window, "_inspectorHost"); var workspace = Field<TimelineWorkspace>(window, "_editorWorkspace"); var grip = (Control)typeof(TimelineWorkspace).GetField("_paneGrip", Flags)!.GetValue(workspace)!;
        Console.WriteLine($"starts {(window.InspectorExpanded ? "open" : "shut")}; pane {host.Width} of {workspace.OpenPaneWidth}");

        var faults = new List<string>(); var filmRight = false;
        // The window that draws the moving pane must never become the active one.
        var focusLost = new List<string>(); UiFrameClock.PassiveTick += () => { if (Form.ActiveForm is PaneStage && focusLost.Count < 5) focusLost.Add(workspace.Stage?.Shown.ToString("F0") ?? "at rest"); };
        async Task Film(string name, Func<Task> act)
        {
            var top = workspace.PointToScreen(Point.Empty); var across = Math.Min(workspace.Width, workspace.OpenPaneWidth + 420); var region = new Rectangle(top.X + (filmRight ? workspace.Width - across : 0), top.Y, across, 330);
            var frames = new ConcurrentQueue<(double At, Bitmap Image)>(); var clock = Stopwatch.StartNew(); var stop = false;
            var camera = new Thread(() => { while (!stop) { var image = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppRgb); using (var g = Graphics.FromImage(image)) g.CopyFromScreen(region.Location, Point.Empty, region.Size); frames.Enqueue((clock.Elapsed.TotalMilliseconds, image)); if (frames.Count > 260) break; } }) { Priority = ThreadPriority.AboveNormal };
            var steps = new List<(double At, int Width)>(); double seen = -1; void Moved(object? s, EventArgs e) { var now = workspace.Stage is { Up: true } up ? up.Shown : -1; if (now == seen) return; seen = now; steps.Add((clock.Elapsed.TotalMilliseconds, (int)now)); } System.Windows.Media.CompositionTarget.Rendering += Moved;
            camera.Start(); await Task.Delay(60); var pressed = clock.Elapsed.TotalMilliseconds; await act(); var ended = clock.Elapsed.TotalMilliseconds; await Task.Delay(60); stop = true; await Task.Run(camera.Join); System.Windows.Media.CompositionTarget.Rendering -= Moved;
            var gaps = steps.Zip(steps.Skip(1), (a, b) => b.At - a.At).Order().ToArray();
            if (gaps.Length > 3) Console.WriteLine($"{name}: first step {steps[0].At - pressed:0} ms after the press, {steps.Count} steps, median {gaps[gaps.Length / 2]:0.0}, 95% {gaps[(int)(gaps.Length * .95)]:0.0}, worst {gaps[^1]:0.0} ms, whole {ended - pressed:0} ms; filmed every {(ended - pressed) / Math.Max(1, frames.Count(f => f.At >= pressed && f.At <= ended)):0.0} ms");
            var moving = frames.Where(f => steps.Count > 0 && f.At >= steps[0].At - 12 && f.At <= steps[^1].At + 60).ToArray(); var chosen = Enumerable.Range(0, 10).Select(i => moving[Math.Min(moving.Length - 1, i * moving.Length / 10)]).ToArray();
            using var sheet = new Bitmap(region.Width, 5 * 170 * 2 + 10); using (var g = Graphics.FromImage(sheet)) for (var i = 0; i < 10; i++) { g.DrawImage(chosen[i].Image, new Rectangle(0, i * 171, region.Width, 170), new Rectangle(0, 0, region.Width, 170), GraphicsUnit.Pixel); g.DrawString($"{chosen[i].At - pressed:0} ms", SystemFonts.CaptionFont!, Brushes.Yellow, region.Width - 70, i * 171 + 4); }
            sheet.Save(Path.Combine(evidence, name + ".png"));
            // Nothing may flash, and once the edge has landed a paused picture must not change again.
            // Compared small, so that a fraction of a pixel in a busy picture is not called a jump.
            static Bitmap Small(Bitmap a) { var s = new Bitmap(a.Width / 12, a.Height / 12); using var g = Graphics.FromImage(s); g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(a, 0, 0, s.Width, s.Height); return s; }
            static double Apart(Bitmap a, Bitmap b) { using var p = Small(a); using var q = Small(b); double sum = 0; for (var y = 0; y < p.Height; y++) for (var x = 0; x < p.Width; x++) { var c = p.GetPixel(x, y); var d = q.GetPixel(x, y); sum += Math.Abs(c.R - d.R) + Math.Abs(c.G - d.G) + Math.Abs(c.B - d.B); } return sum / p.Width / p.Height / 3; }
            static bool Pale(Bitmap a) { var n = 0; for (var y = 10; y < a.Height; y += 40) if (a.GetPixel(a.Width / 4, y).GetBrightness() > .9f) n++; return n > 5; }
            var all = frames.ToArray(); var pale = all.Where(f => Pale(f.Image)).ToArray(); if (pale.Length > 0) pale[0].Image.Save(Path.Combine(evidence, name + "-pale.png")); if (pale.Length > 0) faults.Add($"{name}: {pale.Length} pale frames, {pale[0].At - pressed:0} to {pale[^1].At - pressed:0} ms");
            if (steps.Where(s => s.Width >= 0).ToArray() is { Length: > 0 } shown && !name.EndsWith("playing"))
            {
                var final = shown[^1].Width; var landed = shown.Reverse().TakeWhile(s => Math.Abs(s.Width - final) <= 1).Last().At + 20;
                var after = all.Where(f => f.At >= landed).Select(f => (f.At, f.Image, Off: Apart(f.Image, all[^1].Image))).ToArray(); var bad = after.Where(f => f.Off > 1.5).ToArray();
                Console.WriteLine($"   after landing: {after.Length} frames, furthest from the last {after.Select(f => f.Off).DefaultIfEmpty().Max():0.0}");
                if (bad.Length > 0) { faults.Add($"{name}: picture changed after landing in {bad.Length} frames, {bad[0].At - pressed:0} to {bad[^1].At - pressed:0} ms"); bad.MaxBy(f => f.Off).Image.Save(Path.Combine(evidence, name + "-jump.png")); all[^1].Image.Save(Path.Combine(evidence, name + "-last.png")); }
            } foreach (var frame in frames) frame.Image.Dispose();
        }
        async Task Toggle() { window.ToggleInspector(); await window.InspectorMotion; }
        window.Preview.Pause(); await Task.Delay(300);
        // A track arriving under the open pane, at full height.
        async Task Tracks(string name, Action act)
        {
            var top = workspace.PointToScreen(Point.Empty); var shots = new List<(double, Bitmap)>(); var clock = Stopwatch.StartNew(); var stop = false;
            var camera = new Thread(() => { while (!stop && shots.Count < 200) { var b = new Bitmap(1000, workspace.Height); using (var g = Graphics.FromImage(b)) g.CopyFromScreen(top, Point.Empty, b.Size); shots.Add((clock.Elapsed.TotalMilliseconds, b)); } }); camera.Start(); await Task.Delay(30); act(); await Task.Delay(750); stop = true; await Task.Run(camera.Join);
            static int Hash(Bitmap b, int x0, int x1) { var h = 17; for (var y = 6; y < b.Height; y += 9) for (var x = x0; x < x1; x += 9) h = h * 31 + b.GetPixel(x, y).ToArgb(); return h; }
            var parts = new (string, int, int)[] { ("list", 4, 140), ("page", 150, 660) }; foreach (var (part, x0, x1) in parts) { var marks = shots.Select(s => (s.Item1, Hash(s.Item2, x0, x1))).ToArray(); var changes = marks.Zip(marks.Skip(1)).Where(p => p.First.Item2 != p.Second.Item2).Select(p => p.Second.Item1 - 30).ToArray(); Console.WriteLine($"{name} {part}: changes at {string.Join(' ', changes.Select(c => c.ToString("0")))}"); }
            using var sheet = new Bitmap(8 * 400, workspace.Height * 4 / 10); using (var g = Graphics.FromImage(sheet)) for (var i = 0; i < 8; i++) { var s = shots[i == 7 ? shots.Count - 1 : Math.Min(shots.Count - 1, i * shots.Count / 14)]; g.DrawImage(s.Item2, i * 400, 0, 395, sheet.Height); g.DrawString($"{s.Item1 - 30:0} ms", SystemFonts.CaptionFont!, Brushes.Yellow, i * 400 + 300, 4); }
            sheet.Save(Path.Combine(evidence, name + ".png")); foreach (var s in shots) s.Item2.Dispose();
        }
        if (Environment.GetEnvironmentVariable("PANE_TRACKS") == "1")
        {
            await Toggle(); await Task.Delay(500); var tools = Field<PreviewEditor>(window, "_editor");
            await Tracks("t1-speed", () => _ = tools.ShowToolAsync(EditorTool.Speed)); await Tracks("t2-crop", () => _ = tools.ShowToolAsync(EditorTool.Crop)); await Toggle(); await Task.Delay(400);
            await Tracks("t3-open-speed", () => ((Action<EditorTool>)typeof(EditorToolRail).GetField("ToolInvoked", Flags)!.GetValue(tools.Rail)!)(EditorTool.Speed)); return;
        }
        await Film("1-first-open", Toggle); await Task.Delay(500); await Film("2-close", Toggle); await Task.Delay(500); await Film("3-open", Toggle); await Task.Delay(500);
        window.Preview.Play(); await Task.Delay(800); await Film("4-close-playing", Toggle); await Task.Delay(400); await Film("5-open-playing", Toggle); await Task.Delay(400); window.Preview.Pause();

        // The pointer, as Windows delivers it.
        async Task Drag(params (int X, int Ms)[] path)
        {
            var handle = grip.Handle; var start = grip.PointToScreen(new Point(grip.Width / 2, 120)); Cursor.Position = start; nint At(Point p) { var c = grip.PointToClient(p); return (c.Y << 16) | (c.X & 0xffff); }
            PostMessage(handle, 0x201, 1, At(start)); await Task.Delay(40); double x = start.X; var errors = new List<double>();
            foreach (var (goal, ms) in path)
            {
                var from = x; var clock = Stopwatch.StartNew();
                while (clock.ElapsedMilliseconds < ms) { x = from + (start.X + goal - from) * Math.Min(1, clock.Elapsed.TotalMilliseconds / ms); Cursor.Position = new((int)x, start.Y); await Task.Delay(1); if (workspace.Stage is { Up: true } up && x - workspace.PointToScreen(Point.Empty).X - 7 is var want && want > workspace.ClosedPaneWidth && want < workspace.OpenPaneWidth) errors.Add(Math.Abs(up.Shown - want)); }
                x = start.X + goal;
            }
            PostMessage(handle, 0x202, 0, At(Cursor.Position)); await Task.Delay(20); await window.InspectorMotion; Console.WriteLine($"   edge behind the pointer: median {errors.Order().ElementAt(errors.Count / 2):0}, worst {errors.Max():0} px");
        }
        await Film("6-drag-shut", () => Drag((-300, 350), (-120, 250), (-520, 350))); Require(!window.InspectorExpanded, "The drag did not shut the pane."); await Task.Delay(400);
        await Film("7-drag-open", () => Drag((200, 300), (60, 200), (480, 350))); Require(window.InspectorExpanded, "The drag did not open the pane."); await Task.Delay(400);
        Cursor.Position = new(area.Left + 1, area.Bottom + 30);
        for (var i = 0; i < 12; i++) { window.ToggleInspector(); await Task.Delay(30 + i * 23); } await window.InspectorMotion; await Task.Delay(300); Require(host.Width == (window.InspectorExpanded ? workspace.OpenPaneWidth : workspace.ClosedPaneWidth), "Quick presses left the pane part open."); Console.WriteLine("PASS quick presses end at rest"); 
        var editor = Field<PreviewEditor>(window, "_editor");
        void AtRest(string after)
        {
            var want = window.InspectorExpanded ? workspace.OpenPaneWidth : workspace.ClosedPaneWidth;
            if (host.Width != want || workspace.PaneMoving || workspace.Stage is { Up: true } || editor.PaneContentVisible != window.InspectorExpanded) faults.Add($"{after}: pane {host.Width} of {want}, moving {workspace.PaneMoving}, stage up {workspace.Stage?.Up}, settings shown {editor.PaneContentVisible}, open {window.InspectorExpanded}");
            else Console.WriteLine($"PASS {after}");
        }
        void Press(EditorTool tool) => ((Action<EditorTool>)typeof(EditorToolRail).GetField("ToolInvoked", Flags)!.GetValue(editor.Rail)!)(tool);
        async Task Shut() { if (window.InspectorExpanded) await Toggle(); await Task.Delay(400); }
        await Shut(); await Film("8-tool-opens", async () => { Press(EditorTool.Highlights); await Task.Delay(20); await window.InspectorMotion; }); await Task.Delay(500); AtRest("a tool opens the pane");
        await Film("9-tool-while-closing", async () => { window.ToggleInspector(); await Task.Delay(120); Press(EditorTool.Trim); await Task.Delay(20); await window.InspectorMotion; }); await Task.Delay(600); AtRest("another tool while closing"); Require(editor.SelectedTool == EditorTool.Trim, "The tool pressed while closing was lost.");
        await Shut(); await Film("9b-tool-while-opening", async () => { window.ToggleInspector(); await Task.Delay(120); Press(EditorTool.Filters); await Task.Delay(20); await window.InspectorMotion; }); await Task.Delay(600); AtRest("another tool while opening"); Require(editor.SelectedTool == EditorTool.Filters, "The tool pressed while opening was lost.");
        await Shut(); window.ToggleInspector(); await Task.Delay(120); window.Size = new(area.Width - 300, area.Height - 120); await Task.Delay(700); await window.InspectorMotion; AtRest("resizing while opening");
        window.ToggleInspector(); await Task.Delay(100); window.Location = new(area.Left + 60, area.Top + 40); await window.InspectorMotion; await Task.Delay(300); AtRest("moving the window while closing");
        foreach (var size in new[] { new Size(1280, 800), new Size(1000, 700) })
        {
            window.Location = area.Location; window.Size = size; await Task.Delay(600); await Shut();
            await Film($"10-open-{size.Width}", Toggle); await Task.Delay(400); AtRest($"open at {size.Width}"); await Film($"11-close-{size.Width}", Toggle); await Task.Delay(400); AtRest($"close at {size.Width}");
        }
        window.Size = area.Size; await Task.Delay(600); await (Task)window.GetType().GetMethod("MoveInspectorAsync", Flags)!.Invoke(window, null)!; await Task.Delay(900); Require(window.InspectorOnRight, "The pane did not move to the right.");
        filmRight = true; await Shut(); await Film("12-open-right", Toggle); await Task.Delay(400); AtRest("open on the right"); await Film("13-close-right", Toggle); await Task.Delay(400); AtRest("close on the right");
        UiMotion.ForceReduced = true; try { for (var i = 0; i < 3; i++) { await Toggle(); await Task.Delay(150); AtRest($"reduced motion {i + 1}"); } } finally { UiMotion.ForceReduced = false; }
        if (focusLost.Count > 0) faults.Add("the moving pane took the keyboard: " + string.Join(", ", focusLost));
        foreach (var fault in faults) Console.WriteLine("FAULT " + fault); Require(faults.Count == 0, "The pane flashed or jumped.");
    }
}
