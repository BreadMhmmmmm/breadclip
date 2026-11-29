using System.Diagnostics;
using System.Reflection;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Tray;

internal static class LibrarySelectionChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidDataException(message); }
    internal static void BatchValidation()
    {
        using var fixture = new Fixture();
        var library = new ClipLibrary(fixture.Child("library"));
        var inside = Path.Combine(library.DirectoryPath, "keep.mp4");
        var outside = Path.Combine(fixture.Root, "outside.mp4");
        File.WriteAllBytes(inside, [1, 2, 3]); File.WriteAllBytes(outside, [4, 5, 6]);
        try { library.RecycleManyAsync([inside, outside]).GetAwaiter().GetResult(); }
        catch (ArgumentException)
        {
            Require(File.Exists(inside) && File.Exists(outside), "Invalid batch changed files before full validation.");
            Require(ShellFolders.Resolve(library.DirectoryPath, inside) == WindowsStorage.ResolveDirectory(library.DirectoryPath), "Folder resolution lost the selected file's physical parent.");
            return;
        }
        throw new InvalidDataException("Bulk recycle accepted an outside file.");
    }

    internal static async Task CacheAsync(string source, string evidence)
    {
        Directory.CreateDirectory(evidence);
        var path = Path.Combine(evidence, "cache source é.mp4"); File.Copy(source, path);
        var clip = new SavedClip(path, Path.GetFileName(path), File.GetLastWriteTime(path), new FileInfo(path).Length);
        var directory = Path.Combine(evidence, "cache"); var cache = new ClipThumbnailCache(directory);
        var cold = Stopwatch.StartNew(); var image = await Task.Run(() => cache.Load(clip, CancellationToken.None)); cold.Stop();
        var legacy = await Task.Run(() => ClipMediaAnalysis.Thumbnail(path, CancellationToken.None));
        Require(image.Width >= legacy.Width && image.Height >= legacy.Height &&
            (legacy.Width == legacy.Metadata.Width && legacy.Height == legacy.Metadata.Height || image.Bgra.Length > legacy.Bgra.Length),
            "Library thumbnail did not retain more detail than the old bounded preview.");
        var entry = Directory.GetFiles(directory, "*.bcthumb").Single();
        var warm = Stopwatch.StartNew();
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var hit = cache.Load(clip, CancellationToken.None);
            Require(hit.Bgra.SequenceEqual(image.Bgra) && hit.Metadata == image.Metadata, "Cached thumbnail changed pixels/metadata or decoded a locked source.");
        }
        warm.Stop();
        using (var old = File.OpenWrite(entry)) old.Write(BitConverter.GetBytes(0x42435432));
        var upgraded = await Task.Run(() => cache.Load(clip, CancellationToken.None));
        Require(upgraded.Bgra.SequenceEqual(image.Bgra) && BitConverter.ToInt32(File.ReadAllBytes(entry)) == 0x42435433,
            "Old thumbnail cache was not rebuilt with the sharper format.");
        File.WriteAllBytes(entry, [1, 2, 3]);
        var fallback = await Task.Run(() => cache.Load(clip, CancellationToken.None));
        Require(fallback.Bgra.SequenceEqual(image.Bgra), "Corrupt cache did not fall back to decoding.");
        File.SetLastWriteTime(path, clip.SavedAt.AddSeconds(5));
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var staleAccepted = false;
            try { cache.Load(clip, CancellationToken.None); staleAccepted = true; }
            catch (Exception) { }
            Require(!staleAccepted, "Stale source used an obsolete cached thumbnail.");
        }
        var current = clip with { SavedAt = File.GetLastWriteTime(path) };
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => cache.Load(current, CancellationToken.None))));
        Require(Directory.GetFiles(directory, "*.tmp").Length == 0, "Concurrent cache writes left temporary files.");
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        try { cache.Load(current, cancellation.Token); throw new InvalidDataException("Cancelled cache load succeeded."); }
        catch (OperationCanceledException) { }
        cache.Remove(current); Require(Directory.GetFiles(directory, "*.bcthumb").Length == 1, "Cache removal touched unrelated entries.");
        Console.WriteLine($"PASS thumbnail disk cache: {legacy.Width}x{legacy.Height} -> {image.Width}x{image.Height}; cold {cold.Elapsed.TotalMilliseconds:F1} ms; warm {warm.Elapsed.TotalMilliseconds:F1} ms; old-cache upgrade, locked-source hit, corrupt fallback, stale rejection, concurrent publication and cancellation.");
    }

    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        var gallery = window.Gallery;
        var sidebar = window.Controls.Find("Sidebar", true).Single();
        sidebar.Controls.OfType<Button>().Single(button => button.Text == "Clips").PerformClick();
        await window.Controls.OfType<UiTransition>().Single().Completion;
        await gallery.PrepareVisibleThumbnailsAsync();
        Button Button(string name) => (Button)window.Controls.Find(name, true).Single();
        async Task SelectionAsync(bool enabled)
        {
            if (gallery.SelectionMode != enabled)
            { Button("SelectClips").PerformClick(); await window.Controls.OfType<UiTransition>().Single().Completion.WaitAsync(TimeSpan.FromSeconds(3)); }
            Require(gallery.SelectionMode == enabled, "Selection layout transition did not reach its requested state.");
        }
        await SelectionAsync(true);
        Require(gallery.SelectionMode && gallery.MarkedClips.Count == 0, "Select did not enter empty selection mode.");
        Button("SelectAllClips").PerformClick();
        Require(gallery.MarkedClips.Count == gallery.Clips.Count, "Select all missed clips.");
        Button("SelectNonEditedClips").PerformClick();
        Require(gallery.MarkedClips.Count > 0 && gallery.MarkedClips.All(clip => !clip.IsEdited) && gallery.MarkedClips.Count == gallery.Clips.Count(clip => !clip.IsEdited), "Non-edited selection includes edits or misses originals.");
        var opened = 0; gallery.ClipOpened += _ => opened++;
        var first = gallery.Clips[0]; var selected = gallery.MarkedClips.Any(clip => clip.Path == first.Path);
        gallery.SelectPath(first.Path, open: true);
        Require(opened == 0 && gallery.MarkedClips.Any(clip => clip.Path == first.Path) != selected, "Selecting a card opened the editor or did not toggle.");
        var child = gallery.AccessibilityObject.GetChild(0)!;
        child.Select(AccessibleSelection.TakeSelection);
        Require(gallery.MarkedClips.Count == 1 && (child.State & AccessibleStates.Selected) != 0, "Accessible selection is not bound to marked clips.");
        child.Select(AccessibleSelection.RemoveSelection); Require(gallery.MarkedClips.Count == 0, "Accessible removal failed.");
        Button("SelectAllClips").PerformClick();
        var search = Descendants(window).OfType<SearchField>().Single();
        search.Text = "Edit-";
        Require(gallery.Clips.Count > 0 && gallery.MarkedClips.Count == gallery.Clips.Count && gallery.MarkedClips.All(clip => clip.IsEdited), "Filtering retained hidden selections.");
        Button("SelectNonEditedClips").PerformClick(); Require(gallery.MarkedClips.Count == 0, "Select non-edited ignored current search.");
        search.Text = ""; await SelectionAsync(false);
        Require(!gallery.SelectionMode, "Done did not leave selection mode.");
        var keyDown = typeof(ClipGallery).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!;
        keyDown.Invoke(gallery, [new KeyEventArgs(Keys.Control | Keys.A)]);
        Require(gallery.MarkedClips.Count == gallery.Clips.Count, "Ctrl+A did not select every current result.");
        keyDown.Invoke(gallery, [new KeyEventArgs(Keys.Escape)]); Require(!gallery.SelectionMode, "Escape did not leave selection.");
        foreach (var size in new[] { new Size(1060, 760), new Size(1560, 900) })
        {
            window.ClientSize = size; await Task.Delay(100); await SelectionAsync(true);
            var tools = window.Controls.Find("LibraryToolbar", true).Single();
            foreach (var button in Descendants(tools).OfType<Button>().Where(item => item.Visible))
            {
                var rect = tools.RectangleToClient(button.RectangleToScreen(button.ClientRectangle));
                Require(tools.ClientRectangle.Contains(rect), $"Selection toolbar clips {button.Text} at {size}: {rect} in {tools.ClientRectangle}.");
            }
            using var screenshot = new Bitmap(window.Width, window.Height); window.DrawToBitmap(screenshot, new Rectangle(Point.Empty, screenshot.Size));
            screenshot.Save(Path.Combine(evidence, $"selection-{size.Width}.png"));
            await SelectionAsync(false);
        }
        var intervals = new List<double>(); var clock = Stopwatch.StartNew(); var previous = clock.Elapsed.TotalMilliseconds;
        using var timer = new System.Windows.Forms.Timer { Interval = 15 };
        timer.Tick += (_, _) => { var now = clock.Elapsed.TotalMilliseconds; intervals.Add(now - previous); previous = now; }; timer.Start();
        var wheel = typeof(ClipGallery).GetMethod("OnMouseWheel", BindingFlags.Instance | BindingFlags.NonPublic)!;
        for (var index = 0; index < 28; index++)
        { wheel.Invoke(gallery, [new HandledMouseEventArgs(MouseButtons.None, 0, 20, 20, -120)]); await Task.Delay(65); }
        await Task.Delay(650); timer.Stop();
        await gallery.PrepareVisibleThumbnailsAsync();
        Require(gallery.AutoScrollPosition.Y < -1000 && gallery.CachedThumbnailCount > 10 && gallery.CachedThumbnailCount <= 128, "Scroll did not prefetch/cache distant cards within its bound.");
        var samples = intervals.Order().ToArray(); var p95 = samples[(int)((samples.Length - 1) * .95)];
        File.WriteAllText(Path.Combine(evidence, "scroll-pacing.txt"), $"{samples.Length} UI timer intervals; p95 {p95:F1} ms, max {samples.Max():F1} ms; cached {gallery.CachedThumbnailCount}; scroll {gallery.AutoScrollPosition.Y}. Paint average {gallery.TotalPaintMilliseconds/Math.Max(1,gallery.PaintedFrames):F1} ms, max {gallery.MaximumPaintMilliseconds:F1} ms.\n");
        Require(p95 < 40 && samples.Max() < 150, "Gallery scrolling stalled the UI during prefetch.");
        await gallery.CancelAndWaitAsync(); gallery.ResumeThumbnails(); await gallery.PrepareVisibleThumbnailsAsync();
        using (var fixture = new Fixture())
        {
            var library = new ClipLibrary(fixture.Root); var a = Path.Combine(fixture.Root, "owned a é.mp4"); var b = Path.Combine(fixture.Root, "Edit-owned.mp4");
            File.WriteAllBytes(a, [1, 2, 3]); File.WriteAllBytes(b, [4, 5, 6]);
            var result = await library.RecycleManyAsync([a, a, b]);
            Require(result.Count == 2 && !result.Cancelled && result.Failures.Count == 0 && !File.Exists(a) && !File.Exists(b), "Owned batch recycle failed or recycled duplicates.");
        }
        var quality = (ComboBox)window.Controls.Find("QuickQuality", true).Single();
        var fps = (ComboBox)window.Controls.Find("QuickFrameRate", true).Single();
        quality.SelectedItem = InstantReplay.Poc.Encoding.RecordingQuality.Uhd;
        Require(Equals(fps.SelectedItem, 60) || Equals(fps.SelectedItem, 30), "4K did not clamp the FPS selector.");
        Require(fps.Items.Cast<int>().All(value => value <= 60), "4K offered an unsupported frame rate."); window.ReloadSettings();
        var nav = (NavigationSidebar)sidebar;
        Require(nav.AnimatedItem?.Text == "Clips", "Selected Clips icon does not animate.");
        using (var a = new Bitmap(40, 40)) using (var b = new Bitmap(40, 40))
        {
            using (var g = Graphics.FromImage(a)) AppIcons.Draw(g, "\uE8A5", new Rectangle(0, 0, 40, 40), WindowTheme.Accent, .25);
            using (var g = Graphics.FromImage(b)) AppIcons.Draw(g, "\uE8A5", new Rectangle(0, 0, 40, 40), WindowTheme.Accent, .75);
            Require(Enumerable.Range(0, 1600).Count(i => a.GetPixel(i % 40, i / 40) != b.GetPixel(i % 40, i / 40)) > 20, "Clips animation has no visible movement.");
        }
        Console.WriteLine($"PASS library selection, non-edited/current-result safety, accessibility, keyboard, compact/wide bounds, owned batch Recycle Bin, 4K selector and scroll pacing (p95 {p95:F1} ms). User clips untouched.");
    }
    private static IEnumerable<Control> Descendants(Control parent) => parent.Controls.Cast<Control>().SelectMany(child => new[] { child }.Concat(Descendants(child)));
}
