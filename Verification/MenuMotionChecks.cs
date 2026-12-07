using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using InstantReplay.Tray;

// Films every menu highlight on the real screen. It must glide: many small steps, no long
// hold, no leap, while the page or tool it opens is being built.
internal static class MenuMotionChecks
{
    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(child => All(child).Prepend(child));
    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        var faults = new List<string>(); window.Activate(); await Task.Delay(800);
        // Follows the highlight through one line of pixels along the menu's edge, where no text is drawn.
        async Task Film(string name, Control menu, Control from, Control to, Action press, bool horizontal)
        {
            var a = menu.RectangleToClient(from.RectangleToScreen(from.ClientRectangle)); var b = menu.RectangleToClient(to.RectangleToScreen(to.ClientRectangle));
            var origin = menu.PointToScreen(Point.Empty); var first = Math.Min(horizontal ? a.Left : a.Top, horizontal ? b.Left : b.Top); var last = Math.Max(horizontal ? a.Right : a.Bottom, horizontal ? b.Right : b.Bottom);
            var line = horizontal ? new Rectangle(origin.X + first, origin.Y + a.Top + 4, last - first, 1) : new Rectangle(origin.X + a.Right - 5, origin.Y + first, 1, last - first);
            var frames = new ConcurrentQueue<(double At, int[] Pixels)>(); var clock = Stopwatch.StartNew(); var stop = false;
            var camera = new Thread(() =>
            {
                using var image = new Bitmap(line.Width, line.Height, PixelFormat.Format32bppRgb); using var g = Graphics.FromImage(image);
                while (!stop)
                {
                    g.CopyFromScreen(line.Location, Point.Empty, line.Size); var data = image.LockBits(new(Point.Empty, image.Size), ImageLockMode.ReadOnly, image.PixelFormat);
                    var pixels = new int[line.Width * line.Height]; for (var y = 0; y < line.Height; y++) Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * line.Width, line.Width); image.UnlockBits(data);
                    frames.Enqueue((clock.Elapsed.TotalMilliseconds, pixels)); Thread.Sleep(0);
                }
            }) { Priority = ThreadPriority.AboveNormal, IsBackground = true };
            camera.Start(); await Task.Delay(80); var pressed = clock.Elapsed.TotalMilliseconds; press(); var blocked = clock.Elapsed.TotalMilliseconds - pressed; await Task.Delay(900); stop = true; await Task.Run(camera.Join);
            var all = frames.ToArray(); var start = all[0].Pixels; var end = all[^1].Pixels; var size = horizontal ? a.Width : a.Height; var fromAt = (horizontal ? a.Left : a.Top) - first; var toAt = (horizontal ? b.Left : b.Top) - first;
            static int Far(int x, int y) => Math.Abs((x >> 16 & 255) - (y >> 16 & 255)) + Math.Abs((x >> 8 & 255) - (y >> 8 & 255)) + Math.Abs((x & 255) - (y & 255));
            var lit = start[fromAt + size / 2]; var plain = start[toAt + size / 2]; if (Far(lit, plain) < 12) { faults.Add($"{name}: the highlight cannot be told from the menu"); return; }
            var path = new List<(double At, double Where)>();
            foreach (var (at, pixels) in all) { double sum = 0, weight = 0; for (var i = 0; i < pixels.Length; i++) { var w = Math.Clamp(Far(pixels[i], plain) / (double)Far(lit, plain), 0, 1); if (w < .5) continue; sum += i * w; weight += w; } if (weight > 0) path.Add((at - pressed, sum / weight)); }
            // A track may then take room from the tool list. That is not the highlight's movement.
            var settled = (horizontal ? b.Left + b.Width / 2d : b.Top + b.Height / 2d) - first - .5; var landed = path.FindIndex(p => p.At > 0 && Math.Abs(p.Where - settled) < Math.Max(1.5, Math.Abs(toAt - fromAt) * .01)); if (landed > 0) path = path.Take(landed + 1).ToList(); else faults.Add($"{name}: never landed");
            var moves = new List<(double At, double Where)>(); foreach (var p in path) if (p.At >= 0 && (moves.Count == 0 || Math.Abs(p.Where - moves[^1].Where) > .35)) moves.Add(p);
            var distance = Math.Abs(toAt - fromAt); var begins = moves.Skip(1).Select(m => m.At).DefaultIfEmpty(-1).First();
            // The slow last pixels take several frames each, so holds count only while it is clearly travelling.
            var body = moves.Where(m => Math.Abs(m.Where - path[^1].Where) > distance * .04).ToArray(); var hold = body.Zip(body.Skip(1), (p, q) => q.At - p.At).DefaultIfEmpty(0).Skip(1).DefaultIfEmpty(0).Max(); var leap = moves.Zip(moves.Skip(1), (p, q) => Math.Abs(q.Where - p.Where)).DefaultIfEmpty(0).Max();
            var back = moves.Zip(moves.Skip(1), (p, q) => (q.Where - p.Where) * Math.Sign(toAt - fromAt)).DefaultIfEmpty(0).Min();
            Console.WriteLine($"{name}: {distance} px, press held the app {blocked:0} ms, moves after {begins:0} ms, {moves.Count} steps over {(moves.Count > 1 ? moves[^1].At - begins : 0):0} ms, longest hold {hold:0.0} ms, largest leap {leap:0.0} px ({leap / Math.Max(1, distance):P0}), backwards {-Math.Min(0, back):0.0}");
            if (moves.Count < 14) faults.Add($"{name}: only {moves.Count} steps"); if (hold > 34) faults.Add($"{name}: held still for {hold:0} ms"); if (leap > Math.Max(14, distance * .2)) faults.Add($"{name}: leapt {leap:0} px"); if (begins > 110) faults.Add($"{name}: started after {begins:0} ms"); if (back < -2.5) faults.Add($"{name}: went back {-back:0.0} px");
            // One picture of the whole movement: time runs to the right.
            using var strip = new Bitmap(Math.Min(900, all.Length), line.Width * line.Height, PixelFormat.Format32bppRgb); for (var x = 0; x < strip.Width; x++) for (var y = 0; y < strip.Height; y++) strip.SetPixel(x, y, Color.FromArgb(255, Color.FromArgb(all[x].Pixels[y]))); strip.Save(Path.Combine(evidence, string.Concat(name.Split(Path.GetInvalidFileNameChars())) + ".png"));
        }
        var sidebar = All(window).OfType<NavigationSidebar>().Single(m => m.Name == "Sidebar"); Button Page(string text) => sidebar.Controls.OfType<Button>().Single(b => b.Text == text);
        Console.WriteLine("pages: " + string.Join(", ", sidebar.Controls.OfType<Button>().Select(b => b.Text))); Page("Home").PerformClick(); await Task.Delay(1500);
        async Task Go(string from, string to, int run) { await Film($"page-{from}-{to}-{run}", sidebar, Page(from), Page(to), Page(to).PerformClick, false); await Task.Delay(300); }
        for (var run = 1; run <= 3; run++) { await Go("Home", "Clips", run); await Go("Clips", "Settings", run); await Go("Settings", "Customisation", run); await Go("Customisation", "Home", run); }
        var filmed = new HashSet<string>();
        // Every other menu that is on show, brought into view first.
        async Task Menus(string place)
        {
            foreach (var menu in All(window).OfType<NavigationSidebar>().Where(m => m != sidebar && m.Visible && m.Name != "CustomisationSections" && m.Name != "").ToArray())
            {
                if (menu.IsDisposed || !menu.Visible || filmed.Contains(place + menu.Name)) continue;
                for (var parent = menu.Parent; parent is not null; parent = parent.Parent) if (parent is ScrollableControl { AutoScroll: true } scroll) scroll.ScrollControlIntoView(menu); await Task.Delay(350);
                var buttons = menu.Controls.OfType<Button>().Where(b => b.Visible && b.Enabled).ToArray(); if (buttons.Length < 2) continue;
                var centre = menu.PointToScreen(new(menu.Width / 2, menu.Height / 2)); if (!window.RectangleToScreen(window.ClientRectangle).Contains(centre) || Control.FromHandle(WindowFromPoint(centre)) is not { } hit || hit != menu && hit.Parent != menu) { Console.WriteLine($"{place}-{menu.Name}: not in view"); continue; }
                var at = buttons.FirstOrDefault(menu.IsDestination); if (at is null) { Console.WriteLine($"{place}-{menu.Name}: nothing chosen"); continue; } if (menu.Name == "RecordingPresetChoices") buttons = buttons[..^1]; /* The last one opens a list. */ var next = at == buttons[^1] ? buttons[0] : buttons[^1]; filmed.Add(place + menu.Name);
                await Film($"{place}-{menu.Name}", menu, at, next, next.PerformClick, menu.Horizontal); await Task.Delay(400); if (at.IsDisposed || !at.Visible || !at.Enabled) continue; await Film($"{place}-{menu.Name}-back", menu, next, at, at.PerformClick, menu.Horizontal); await Task.Delay(400);
            }
        }
        await Menus("Home"); Page("Settings").PerformClick(); await Task.Delay(1500); await Menus("Settings");
        Page("Customisation").PerformClick(); await Task.Delay(1500); var sections = All(window).OfType<NavigationSidebar>().Single(m => m.Name == "CustomisationSections"); var parts = sections.Controls.OfType<Button>().Where(b => b.Visible).OrderBy(b => b.Top).ToArray();
        var here = parts.First(sections.IsDestination); await Menus("Customisation-" + here.Text);
        foreach (var part in parts.Where(p => p != here).Append(here).ToArray()) { var from = parts.First(sections.IsDestination); await Film($"Customisation-{from.Text}-{part.Text}", sections, from, part, part.PerformClick, sections.Horizontal); await Task.Delay(700); await Menus("Customisation-" + part.Text); }
        // Pressed again before it arrives, it turns from where it is.
        await Go("Customisation", "Home", 9); await Film("page-quick-presses", sidebar, Page("Home"), Page("Customisation"), async () => { foreach (var name in new[] { "Clips", "Settings", "Customisation" }) { Page(name).PerformClick(); await Task.Delay(40); } }, false); await Task.Delay(900);
        window.OpenClip(window.Gallery.Clips.First()); await window.PreviewLoad; await window.Controls.OfType<UiTransition>().Single().Completion; await Task.Delay(1800); if (!window.InspectorExpanded) { window.ToggleInspector(); await window.InspectorMotion; await Task.Delay(500); }
        var rail = window.Editor.Rail; EditorRailButton Tool(EditorTool t) => rail.Buttons.Single(b => b.Tool == t); if (window.Editor.SelectedTool != EditorTool.Crop) { Tool(EditorTool.Crop).PerformClick(); await Task.Delay(1200); }
        var tour = new[] { EditorTool.Crop, EditorTool.Trim, EditorTool.Zoom, EditorTool.Speed, EditorTool.Filters, EditorTool.Text, EditorTool.Blur, EditorTool.Sounds, EditorTool.Audio, EditorTool.Export, EditorTool.Crop };
        await Film("page-leave-editor", sidebar, Page("Clips"), Page("Home"), Page("Home").PerformClick, false); await Task.Delay(800); window.OpenClip(window.Gallery.Clips.First()); await window.PreviewLoad; await Task.Delay(2200); if (!window.InspectorExpanded) { window.ToggleInspector(); await window.InspectorMotion; await Task.Delay(500); }
        if (window.Editor.SelectedTool != EditorTool.Crop) { Tool(EditorTool.Crop).PerformClick(); await Task.Delay(1200); }
        foreach (var (from, to) in tour.Zip(tour.Skip(1))) { await Film($"tool-{from}-{to}", rail, Tool(from), Tool(to), Tool(to).PerformClick, false); await Task.Delay(900); if (to != EditorTool.Crop || from == EditorTool.Export) await Menus("tool-" + to); }
        File.WriteAllLines(Path.Combine(evidence, "menu-motion.txt"), faults); foreach (var fault in faults) Console.WriteLine("FAULT " + fault); if (faults.Count > 0) throw new InvalidDataException($"{faults.Count} menu movements were not smooth."); Console.WriteLine("PASS every menu highlight glides");
    }
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
}
