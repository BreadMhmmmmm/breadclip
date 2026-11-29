using System.Reflection;
using System.Text.Json;
using System.Windows.Media.Imaging;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Tray;

internal static class LibraryMotionChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }
    internal static async Task RunAsync(TrayApplicationContext context, RecorderWindow window, string evidence)
    {
        Require(JsonSerializer.Deserialize<AppearancePreferences>("{}")!.GroupClipsByDate, "Legacy appearance files lost the date-view default.");
        var gallery = window.Gallery;
        var sidebar = window.Controls.Find("Sidebar", true).Single();
        var transition = window.Controls.OfType<UiTransition>().Single();
        var root = (Control)typeof(RecorderWindow).GetField("_root", Flags)!.GetValue(window)!;
        var pill = (Control)typeof(RecorderWindow).GetField("_recordingPill", Flags)!.GetValue(window)!;
        var toolbar = window.Controls.Find("CaptureToolbar", true).Single();
        async Task Page(string name) { sidebar.Controls.OfType<Button>().Single(b => b.Text == name).PerformClick(); await transition.Completion; }
        Button Button(string name) => (Button)window.Controls.Find(name, true).Single();
        Require(!pill.Visible, "Home still shows a recording title tag.");
        var homeTop = toolbar.PointToScreen(Point.Empty).Y;
        await Page("Clips"); Require(!pill.Visible && toolbar.PointToScreen(Point.Empty).Y == homeTop, "Header tag removal shifted the dock.");
        var originalCount = gallery.Clips.Count;
        Require(originalCount > 8 && gallery.Clips.Select(c => c.SavedAt.Date).Distinct().Count() > 1, "Need a multiple-date fixture.");
        gallery.SetSelectionMode(true); gallery.SelectAll(true);
        var selected = gallery.MarkedClips.Select(c => c.Path).ToHashSet();
        Button("ClipsGridView").PerformClick();
        Require(!gallery.GroupByDate && !context.Appearance.GroupClipsByDate, "Continuous-grid icon did not change the view.");
        Require(gallery.MarkedClips.Select(c => c.Path).ToHashSet().SetEquals(selected), "Changing view lost selected clips.");
        var flat = (Rectangle[])typeof(ClipGallery).GetField("_cardLayout", Flags)!.GetValue(gallery)!;
        Require(flat[0].Top == 0 && gallery.Clips.Count == originalCount, "Continuous view retained headings or lost clips.");
        Require(!AppearancePreferences.Load(context.AppDirectory, new JsonLog(TextWriter.Null)).GroupClipsByDate, "View preference was not saved.");
        Button("ClipsDateView").PerformClick(); Require(gallery.GroupByDate, "Date icon did not restore sections.");
        Require(gallery.AutoScrollPosition.Y == 0, "Switching back to dates hid the first heading.");
        Require(((Rectangle[])typeof(ClipGallery).GetField("_cardLayout", Flags)!.GetValue(gallery)!)[0].Top > 0, "Date heading absent.");
        gallery.SetSelectionMode(false);
        foreach (var width in new[] { 1060, 1560 })
        {
            window.ClientSize = new(width, 850); await Task.Delay(160);
            Button("ClipsGridView").PerformClick(); await gallery.PrepareVisibleThumbnailsAsync(); Save($"grid-{width}.png");
            Button("ClipsDateView").PerformClick(); await gallery.PrepareVisibleThumbnailsAsync(); Save($"dates-{width}.png");
            var clip = gallery.Clips[0]; gallery.SelectPath(clip.Path);
            var origin = root.RectangleToClient(gallery.VisibleClipBounds(clip)!.Value);
            await Expansion($"library-{width}", origin, () => gallery.SelectPath(clip.Path, open: true));
            await Page("Clips");
        }
        await Page("Home");
        var dashboard = (DashboardView)window.Controls.Find("Dashboard", true).Single();
        var saved = window.Controls.Find("DashboardSavedClips", true).OfType<ClipGallery>().Single();
        await saved.PrepareVisibleThumbnailsAsync();
        var recent = saved.Clips[0]; saved.SelectPath(recent.Path);
        await Expansion("home-card", root.RectangleToClient(saved.VisibleClipBounds(recent)!.Value), () => saved.SelectPath(recent.Path, open: true));
        await Page("Home");
        var latest = window.Controls.Find("DashboardRecent", true).Single();
        await Expansion("home-latest", root.RectangleToClient(latest.RectangleToScreen(latest.ClientRectangle)),
            () => typeof(DashboardView).GetMethod("OpenRecent", Flags)!.Invoke(dashboard, null));
        Console.WriteLine("PASS date/grid icon switching, legacy preference defaults, persisted choice and retained selections; title tags removed with stable dock; four thumbnail-origin expansion sequences at compact/wide sizes, monotonic geometry and no page slide.");

        async Task Expansion(string name, Rectangle expected, Action open)
        {
            var frames = new List<RectangleF>(); var captured = 0;
            EventHandler sample = (_, _) =>
            {
                if (!transition.Entering || transition.Kind != NavigationMotion.OpenClip || transition.ClipExpansionBounds is not { } bounds) return;
                Require(transition.PageOffset == 0, "Clip expansion retained a horizontal slide.");
                frames.Add(bounds);
                if (captured < 3 && (captured == 0 || bounds.Width >= root.Width * (captured == 1 ? .6 : .99)))
                {
                    if (transition.CaptureFrame() is { } frame)
                    {
                        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(frame));
                        using var file = File.Create(Path.Combine(evidence, $"{name}-frame-{captured++}.png")); encoder.Save(file);
                    }
                }
            };
            transition.FramePresented += sample;
            try { open(); await window.PreviewLoad.WaitAsync(TimeSpan.FromSeconds(20)); await transition.Completion; }
            finally { transition.FramePresented -= sample; }
            if (UiMotion.Enabled)
            {
                Require(frames.Count >= 8 && captured == 3, $"{name}: insufficient animation frames ({frames.Count}).");
                Require(Math.Abs(frames[0].X - expected.X) < 1 && Math.Abs(frames[0].Y - expected.Y) < 1 && Math.Abs(frames[0].Width - expected.Width) < 1, $"{name}: did not originate at clicked card.");
                for (var i = 1; i < frames.Count; i++) Require(frames[i].Width >= frames[i-1].Width && frames[i].Height >= frames[i-1].Height, $"{name}: expansion reversed.");
                Require(Math.Abs(frames[^1].Width - root.Width) < 2 && Math.Abs(frames[^1].Height - root.Height) < 2, $"{name}: did not settle at full size.");
            }
            Require(!transition.CoversNativeVideo && window.Preview.LoadedPath is not null, "Transition left an overlay or unloaded video.");
            Save($"{name}-settled.png");
            File.AppendAllText(Path.Combine(evidence, "motion.txt"), $"{name}: {frames.Count} frames, max paint {transition.MaximumPaintMilliseconds:F2} ms, origin {expected}, finished {frames.LastOrDefault()}\n");
        }
        void Save(string name) { window.Update(); using var image = new Bitmap(window.Width, window.Height); using (var graphics = Graphics.FromImage(image)) graphics.CopyFromScreen(window.Location, Point.Empty, image.Size); image.Save(Path.Combine(evidence, name)); }
    }
}
