using System.Reflection;
using System.Runtime.InteropServices;
using InstantReplay.Tray;

internal static class LibraryPolishChecks
{
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct BarInfo
    {
        public uint Size; public Rect Bounds; public int Button, ThumbTop, ThumbBottom, Reserved;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] public uint[] State;
    }
    [DllImport("user32.dll")] private static extern bool GetScrollBarInfo(nint window, int id, ref BarInfo info);
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, uint message, nint value, nint data);
    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }
    private static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        var gallery = window.Gallery;
        var source = gallery.Clips.First();
        var fixture = Path.Combine(evidence, "dated"); Directory.CreateDirectory(fixture);
        var clips = Enumerable.Range(0, 24).Select(index =>
        {
            var name = $"{(index % 3 == 0 ? "Edit" : "Replay")}-{index:00}.mp4";
            var path = Path.Combine(fixture, name); File.Copy(source.Path, path);
            var savedAt = DateTime.Today.AddDays(-(index / 8)).AddHours(20).AddMinutes(-(index % 8));
            File.SetLastWriteTime(path, savedAt);
            return new SavedClip(path, name, savedAt, new FileInfo(path).Length);
        }).ToArray();
        var sidebar = window.Controls.Find("Sidebar", true).Single();
        var transition = window.Controls.OfType<UiTransition>().Single();
        async Task Page(string title) { sidebar.Controls.OfType<Button>().Single(b => b.Text == title).PerformClick(); await transition.Completion; }
        await Page("Clips"); gallery.SetClips(clips);
        var today = DateTime.Today;
        Require(ClipGallery.DateLabel(today, today) == "Today" && ClipGallery.DateLabel(today.AddDays(-1), today) == "Yesterday" &&
            ClipGallery.DateLabel(today.AddDays(-2), today) != "Yesterday", "Relative date headings incorrect.");
        foreach (var width in new[] { 1060, 1560 })
        {
            window.ClientSize = new(width, 850); await Task.Delay(250);
            gallery.AutoScrollPosition = Point.Empty; await gallery.PrepareVisibleThumbnailsAsync();
            var bounds = (Rectangle[])typeof(ClipGallery).GetField("_cardLayout", Flags)!.GetValue(gallery)!;
            var hit = typeof(ClipGallery).GetMethod("Hit", Flags)!;
            Require(bounds.Length == clips.Length, "Date layout dropped cards.");
            for (var i = 0; i < bounds.Length; i++)
            {
                Require(bounds[i].Width > 0 && bounds[i].Height > 0, "Empty card bounds.");
                Require((int)hit.Invoke(gallery, [new Point(bounds[i].Left + 20, bounds[i].Top + 20)])! == i, "Date layout hit the wrong clip.");
                for (var j = i + 1; j < bounds.Length; j++) Require(!bounds[i].IntersectsWith(bounds[j]), "Date groups overlap.");
            }
            Require(bounds[8].Top >= bounds[7].Bottom + 42 && bounds[16].Top >= bounds[15].Bottom + 42, "Date section spacing missing.");
            Require((int)hit.Invoke(gallery, [new Point(20, bounds[8].Top - 10)])! == -1, "Date heading acts as a clip.");
            gallery.SetSelectionMode(true); gallery.SelectAll(); Require(gallery.MarkedClips.Count == 24, "Select all missed a date group.");
            gallery.SelectAll(true); Require(gallery.MarkedClips.Count == 16 && gallery.MarkedClips.All(c => !c.IsEdited), "Non-edited selection changed with grouping.");
            gallery.SetSelectionMode(false);
            Save($"dated-{width}.png");
            gallery.SelectPath(clips[^1].Path); await gallery.PrepareVisibleThumbnailsAsync();
            Require(!gallery.MoreBelow, "Last date group cannot be reached.");
            gallery.SelectPath(clips[0].Path); Require(gallery.AutoScrollPosition.Y == 0, "First group cannot be reached.");
        }
        foreach (var light in new[] { false, true })
        {
            WindowTheme.Configure(new AppearancePreferences { Theme = light ? AppTheme.Light : AppTheme.Dark });
            await Task.Delay(100); gallery.AutoScrollPosition = Point.Empty;
            for (var step = 0; step < 35; step++)
            {
                SendMessage(gallery.Handle, 0x115, step < 25 ? 1 : 0, 0);
                SendMessage(gallery.Handle, 0xA0, 7, 0); // Native non-client hover repaint.
                await Task.Delay(24);
                CheckGutter(gallery, WindowTheme.Background);
            }
            Save($"floating-scroll-{(light ? "light" : "dark")}.png");
            await Page("Settings"); await Task.Delay(100);
            var settings = (ScrollableControl)window.Controls.Find("SettingsPage", true).Single();
            SendMessage(settings.Handle, 0x115, 3, 0); await Task.Delay(100);
            Require(settings.AutoScrollPosition.Y < 0, "Settings scrolling broke.");
            CheckGutter(settings, settings.BackColor); Save($"settings-{(light ? "light" : "dark")}.png");
            await Page("Clips");
        }
        WindowTheme.Configure(new AppearancePreferences());
        var save = (RoundedButton)typeof(RecorderWindow).GetField("_save", Flags)!.GetValue(window)!;
        var share = (RoundedButton)typeof(RecorderWindow).GetField("_compress", Flags)!.GetValue(window)!;
        Require(save.AnimatedBorder && share.AnimatedBorder, "Primary actions missing border animation.");
        save.Enabled = true;
        using (var before = Paint(save))
        {
            await Task.Delay(600); using var after = Paint(save);
            var changes = 0; for (var y = 0; y < before.Height; y++) for (var x = 0; x < before.Width; x++)
                if ((x < 12 || x >= before.Width-12 || y < 4 || y >= before.Height-4) && before.GetPixel(x,y) != after.GetPixel(x,y)) changes++;
            Require(changes > 5, "Border highlight did not animate.");
            before.Save(Path.Combine(evidence, "border-start.png")); after.Save(Path.Combine(evidence, "border-next.png"));
        }
        var timer = (System.Windows.Forms.Timer)typeof(RoundedButton).GetField("_borderTimer", Flags)!.GetValue(save)!;
        save.Enabled = false; Require(!timer.Enabled, "Disabled button still animates."); save.Enabled = true; Paint(save).Dispose();
        window.WindowState = FormWindowState.Minimized; await Task.Delay(100); Require(!timer.Enabled, "Minimized button still animates.");
        window.WindowState = FormWindowState.Normal; await Task.Delay(100); Paint(save).Dispose(); Require(timer.Enabled, "Animation did not resume.");
        Console.WriteLine("PASS dated sections at compact/wide widths, accurate card/header hit targets, all/non-edited selection, endpoint navigation; 70 live scrollbar frames without black gutters in dark/light, Settings scrolling; animated border and disabled/minimized lifecycle.");
        void Save(string name) { window.Update(); using var image = new Bitmap(window.Width, window.Height); using (var g = Graphics.FromImage(image)) g.CopyFromScreen(window.Location, Point.Empty, image.Size); image.Save(Path.Combine(evidence, name)); }
        void CheckGutter(Control control, Color expected)
        {
            var info = new BarInfo { Size = (uint)Marshal.SizeOf<BarInfo>(), State = new uint[6] };
            Require(GetScrollBarInfo(control.Handle, -5, ref info) && (info.State[0] & 0x18000) == 0, "Scrollbar not visible.");
            var r = info.Bounds; using var image = new Bitmap(r.Right - r.Left, r.Bottom - r.Top);
            using (var g = Graphics.FromImage(image)) g.CopyFromScreen(new(r.Left, r.Top), Point.Empty, image.Size);
            var bad = 0; var cursor = Cursor.Position;
            for (var y = 2; y < image.Height - 2; y++)
                foreach (var x in new[] { 1, image.Width - 2 })
                { if (Math.Abs(cursor.X - (r.Left + x)) < 60 && Math.Abs(cursor.Y - (r.Top + y)) < 60) continue; var c = image.GetPixel(x, y); if (Math.Abs(c.R - expected.R) + Math.Abs(c.G - expected.G) + Math.Abs(c.B - expected.B) > 12) bad++; }
            if (bad > 4) image.Save(Path.Combine(evidence, "gutter-failure.png"));
            Require(bad <= 4, $"Scrollbar painted a contrasting background ({bad} pixels).");
        }
        static Bitmap Paint(Control control) { var image = new Bitmap(control.Width, control.Height); control.DrawToBitmap(image, control.ClientRectangle); return image; }
    }
}
