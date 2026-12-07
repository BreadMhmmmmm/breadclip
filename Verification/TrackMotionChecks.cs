using System.Diagnostics;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using InstantReplay.Tray;

// Films a track arriving and leaving on the real screen: one smooth movement, nothing popping or flashing.
internal static class TrackMotionChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Flags)!.GetValue(owner)!;
    private static int Far(int x, int y) => Math.Abs((x >> 16 & 255) - (y >> 16 & 255)) + Math.Abs((x >> 8 & 255) - (y >> 8 & 255)) + Math.Abs((x & 255) - (y & 255));
    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        var area = Screen.FromControl(window).WorkingArea; window.WindowState = FormWindowState.Normal; window.Location = area.Location; window.Size = area.Size; window.Activate();
        window.OpenClip(window.Gallery.Clips.First()); await window.PreviewLoad; await window.Controls.OfType<UiTransition>().Single().Completion; await Task.Delay(1800);
        if (!window.InspectorExpanded) { window.ToggleInspector(); await window.InspectorMotion; await Task.Delay(500); }
        window.Preview.Pause(); var workspace = Field<TimelineWorkspace>(window, "_editorWorkspace"); var editor = window.Editor; var line = editor.Timeline; Cursor.Position = new(area.Left + 2, area.Top + 2);
        var faults = new List<string>();
        async Task Film(string name, Func<Task> act)
        {
            var host = line.Parent!; var at = host.RectangleToScreen(host.ClientRectangle); var whole = workspace.RectangleToScreen(workspace.ClientRectangle);
            // Columns through the row names, the rows' left edge, the pictures and an empty part of the rows.
            var columns = new[] { 14, 60, 130, 300, at.Width / 2 + 37, at.Width - 160 }; var left = at.Left; var shots = new List<(double At, int[][] Lines)>(); var clock = Stopwatch.StartNew(); var stop = false; var kept = new List<(double, Bitmap)>(); var full = 0;
            var camera = new Thread(() =>
            {
                var keep = Environment.GetEnvironmentVariable("TRACK_FRAMES") == "1"; using var image = new Bitmap(keep ? at.Width : 320, whole.Height, PixelFormat.Format32bppRgb); using var g = Graphics.FromImage(image); 
                while (!stop)
                {
                    g.CopyFromScreen(new(left, whole.Top), Point.Empty, image.Size); var data = image.LockBits(new(Point.Empty, image.Size), ImageLockMode.ReadOnly, image.PixelFormat); var now = clock.Elapsed.TotalMilliseconds;
                    var lines = columns.Select(c => { var x = Math.Min(c, image.Width - 1); var p = new int[image.Height]; for (var y = 0; y < p.Length; y++) p[y] = Marshal.ReadInt32(data.Scan0, y * data.Stride + x * 4) & 0xffffff; return p; }).ToArray(); image.UnlockBits(data);
                    if (Environment.GetEnvironmentVariable("TRACK_FRAMES") == "1" && shots.Count > 0 && full < 90 && !lines.Zip(shots[^1].Lines).All(p => p.First.AsSpan().SequenceEqual(p.Second))) { full++; kept.Add((now, image.Clone(new Rectangle(0, at.Top - whole.Top - 60, image.Width, image.Height - (at.Top - whole.Top) + 60), PixelFormat.Format16bppRgb565))); }
                    shots.Add((now, lines));
                }
            }) { Priority = ThreadPriority.AboveNormal };
            var painted = new List<double>(); var motion = Field<UiTransition>(workspace, "_trackTransition"); EventHandler mark = (_, _) => painted.Add(clock.Elapsed.TotalMilliseconds); motion.FramePresented += mark;
            if (Environment.GetEnvironmentVariable("NO_CAMERA") == "1") stop = true;
            camera.Start(); await Task.Delay(80); var pressed = clock.Elapsed.TotalMilliseconds; await act(); await Task.Delay(900); stop = true; await Task.Run(camera.Join); motion.FramePresented -= mark; if (painted.Count > 4) { var gaps = painted.Skip(1).Zip(painted.Skip(2), (a, b) => b - a).Order().ToArray(); Console.WriteLine($"{name}: cover {painted[0] - pressed:0}, moving from {painted[1] - pressed:0} ms, {gaps.Length} frames, median {gaps[gaps.Length / 2]:0.0}, worst {gaps[^1]:0.0} ms"); } if (shots.Count < 5) return;
            var changes = new List<double>(); for (var i = 1; i < shots.Count; i++) if (!shots[i].Lines.Zip(shots[i - 1].Lines).All(p => p.First.AsSpan().SequenceEqual(p.Second))) changes.Add(shots[i].At - pressed);
            Console.WriteLine($"{name}: {shots.Count} pictures, {changes.Count} steps from {changes.DefaultIfEmpty(-1).First():0} to {changes.DefaultIfEmpty(-1).Last():0} ms: {string.Join(' ', changes.Select(c => c.ToString("0")))}");
            var move = Field<UiTransition>(workspace, "_trackTransition"); Console.WriteLine($"   before {move.BeforeCaptureMilliseconds:0} cover {move.CoverCommitMilliseconds:0} after {move.SnapshotMilliseconds:0} ready {move.ReadyMilliseconds:0} moving {move.AnimationMilliseconds:0} worst paint {move.MaximumPaintMilliseconds:0.0}");
            // The empty canvas below the rows never changes colour.
            var low = whole.Height - 12; foreach (var (time, lines) in shots) if (lines.Where((p, c) => Far(p[low], shots[0].Lines[c][low]) > 6).Any()) { faults.Add($"{name}: the canvas changed colour at {time - pressed:0} ms"); break; }
            // The rows travel one way, in small steps, without a pause.
            var top = at.Top - whole.Top - 90; var blue = EditorTrackColors.Video.ToArgb() & 0xffffff; var path = shots.Select(s => (s.At, Y: Array.FindIndex(s.Lines[3], Math.Max(0, top), p => Far(p, blue) < 40))).Where(p => p.Y >= 0).ToArray();
            var distance = path[^1].Y - path[0].Y; var moves = path.Zip(path.Skip(1)).Where(p => p.First.Y != p.Second.Y).Select(p => (p.Second.At, By: p.Second.Y - p.First.Y)).ToArray();
            if (distance != 0)
            {
                var hold = moves.Zip(moves.Skip(1), (a, b) => b.At - a.At).SkipLast(3).DefaultIfEmpty(0).Max(); Console.WriteLine($"   rows travel {distance} px in {moves.Length} steps, {moves[0].At - pressed:0} to {moves[^1].At - pressed:0} ms, largest {moves.Max(m => Math.Abs(m.By))} px, longest hold {hold:0} ms");
                if (moves.Any(m => Math.Sign(m.By) != Math.Sign(distance))) faults.Add($"{name}: the rows went back"); if (moves.Max(m => Math.Abs(m.By)) > Math.Max(8, Math.Abs(distance) * .45)) faults.Add($"{name}: the rows jumped"); if (hold > 60) faults.Add($"{name}: the rows stood still for {hold:0} ms"); if (moves[0].At - pressed > 420) faults.Add($"{name}: started after {moves[0].At - pressed:0} ms");
            }
            else if (moves.Length > 0) faults.Add($"{name}: the rows moved and came back");
            var height = whole.Height; using var sheet = new Bitmap(columns.Length * 330, height, PixelFormat.Format32bppRgb); var first = Math.Max(0, shots.FindIndex(s => s.At > pressed + changes.DefaultIfEmpty(0).First() - 20));
            for (var c = 0; c < columns.Length; c++) for (var x = 0; x < 320; x++) { var time = shots[first].At + x * 1.6; var shot = shots.FindLast(s => s.At <= time); if (shot.Lines is null) shot = shots[^1]; for (var y = 0; y < height; y++) sheet.SetPixel(c * 330 + x, y, Color.FromArgb(255, Color.FromArgb(shot.Lines[c][y]))); }
            foreach (var (time, picture) in kept) { var folder = Directory.CreateDirectory(Path.Combine(evidence, name)).FullName; picture.Save(Path.Combine(folder, $"{time - pressed:0000}.png")); picture.Dispose(); }
            sheet.Save(Path.Combine(evidence, name + ".png"));
        }
        var tools = new[] { EditorTool.Crop, EditorTool.Zoom, EditorTool.Crop, EditorTool.Speed, EditorTool.Crop, EditorTool.Filters, EditorTool.Crop, EditorTool.Sounds, EditorTool.Crop, EditorTool.Text, EditorTool.Blur, EditorTool.Crop, EditorTool.Zoom, EditorTool.Speed, EditorTool.Crop };
        await editor.ShowToolAsync(EditorTool.Crop); await Task.Delay(1000);
        for (var i = 1; i < tools.Length; i++) { var to = tools[i]; await Film($"{i:00}-{tools[i - 1]}-{to}", () => { editor.Rail.Buttons.Single(b => b.Tool == to).PerformClick(); return Task.CompletedTask; }); await Task.Delay(300); }
        foreach (var fault in faults) Console.WriteLine("FAULT " + fault); if (faults.Count > 0) throw new InvalidDataException("A track did not grow or shrink smoothly."); Console.WriteLine("PASS tracks");
    }
}
