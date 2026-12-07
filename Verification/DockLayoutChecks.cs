using System.Reflection;
using System.Runtime.InteropServices;
using InstantReplay.Tray;

internal static class DockLayoutChecks
{
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }
    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(child => All(child).Prepend(child));

    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        var dock = All(window).OfType<RecordingToolbar>().Single(bar => !bar.Compact);
        T Field<T>(string name) => (T)typeof(RecordingToolbar).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(dock)!;
        var save = Field<Control>("_saveActions"); var apply = Field<Button>("_apply"); var cards = Field<RecordingField[]>("_settings");
        var motion = window.Controls.OfType<UiTransition>().Single();
        var sidebar = (Button)window.Controls.Find("ToggleSidebar", true).Single();
        window.MinimumSize = Size.Empty; window.FormBorderStyle = FormBorderStyle.None;
        void Shown(string name)
        {
            using var image = new Bitmap(window.Width, window.Height);
            using (var g = Graphics.FromImage(image)) { var dc = g.GetHdc(); try { Require(PrintWindow(window.Handle, dc, 2), "The window could not be captured."); } finally { g.ReleaseHdc(dc); } }
            image.Save(Path.Combine(evidence, name + ".png"));
        }
        foreach (var size in new Size[] { new(2560, 1369), new(1920, 1032), new(1536, 816), new(1920, 1032), new(1600, 1032), new(1366, 720), new(1280, 1369), new(1280, 672), new(1094, 939), new(1080, 1849) })
        {
            window.Bounds = new(new Point(0, 0), size); await Task.Delay(700);
            var rows = new List<bool>();
            foreach (var state in new[] { "a", "b" })
            {
                var where = $"{size.Width}x{size.Height}-{state}"; var two = save.Top > cards[0].Bottom; rows.Add(two);
                Control[] parts = [.. cards.Take(4), Field<RecordingField>("_gameFocus"), Field<RecordingField>("_shortcut"), apply, save, cards[4]];
                Require(dock.Bottom <= dock.Parent!.ClientSize.Height + 1, $"The panel is cut off at the bottom in {where}: {dock.Bounds} in {dock.Parent.ClientSize}.");
                foreach (var part in parts)
                    Require(part.Width > 60 && part.Height > 20 && dock.ClientRectangle.Contains(part.Bounds), $"{part.Name}{part.GetType().Name} leaves the panel in {where}: {part.Bounds} in {dock.ClientRectangle}.");
                for (var i = 0; i < parts.Length; i++) for (var j = i + 1; j < parts.Length; j++)
                    Require(!parts[i].Bounds.IntersectsWith(parts[j].Bounds), $"{parts[i].GetType().Name} {parts[i].Bounds} overlaps {parts[j].GetType().Name} {parts[j].Bounds} in {where}.");
                Console.WriteLine($"PASS {where}: {(two ? "two rows" : "one row")}, panel {dock.Size}, cards {string.Join("/", cards.Take(4).Select(card => card.Width))}x{cards[0].Height}, shortcut {parts[5].Width}, save {save.Size}, scale {UiScale.Scale:F2}");
                Shown(where);
                if (sidebar.Visible) { sidebar.PerformClick(); await Task.Delay(120); if (state == "a") Shown(where + "-moving"); await motion.Completion; await Task.Delay(400); }
            }
            Require(rows[0] == rows[1], $"The sidebar changes the panel's rows at {size}.");
        }
        // Resizing on another page must not leave Home with the old panel height.
        async Task Go(string page) { All(window).OfType<NavigationSidebar>().First().Controls.OfType<Button>().Single(button => button.Text == page).PerformClick(); await Task.Delay(150); await motion.Completion; await Task.Delay(500); }
        foreach (var (from, to) in new (Size, Size)[] { (new(1920, 1032), new(1536, 816)), (new(1536, 816), new(1920, 1032)), (new(2560, 1369), new(1094, 939)) })
            foreach (var other in new[] { "Settings", "Help" })
            {
                window.Bounds = new(new Point(0, 0), from); await Task.Delay(500); await Go(other);
                window.Bounds = new(new Point(0, 0), to); await Task.Delay(500); await Go("Home"); Shown($"return-{other}-{to.Width}");
                Require(dock.Bottom <= dock.Parent!.ClientSize.Height + 1 && dock.Parent.ClientSize.Height - dock.Bottom < 60, $"After resizing from {from} to {to} on {other}, Home shows the panel as {dock.Bounds} in {dock.Parent.ClientSize}.");
                Console.WriteLine($"PASS {from.Width} to {to.Width} on {other}, then Home");
            }
    }
}
