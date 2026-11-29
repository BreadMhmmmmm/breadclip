using System.Diagnostics;
using System.Reflection;
using InstantReplay.Tray;
using Media = System.Windows.Media;

internal static class NavigationMotionChecks
{
    internal static async Task RunAsync(RecorderWindow window, string? evidence = null, bool strictPacing = true)
    {
        var sidebar = (NavigationSidebar)window.Controls.Find("Sidebar", true).Single();
        var home = sidebar.Controls.OfType<Button>().Single(b => b.Text == "Home");
        var clips = sidebar.Controls.OfType<Button>().Single(b => b.Text == "Clips");
        var settings = sidebar.Controls.OfType<Button>().Single(b => b.Text == "Settings");
        var customisation = sidebar.Controls.OfType<Button>().Single(b => b.Text == "Customisation");
        var transition = window.Controls.OfType<UiTransition>().Single();
        var help = sidebar.Controls.OfType<Button>().Single(b => b.Text == "Help");
        var sidebarBounds = sidebar.Bounds; var sidebarHandle = sidebar.Handle;
        var intervals = new List<double>(); var clock = Stopwatch.StartNew(); double previous = -1; long previousAnimation = -1;
        var reports = new List<string>();
        System.Windows.Media.Imaging.BitmapSource? editorFrame = null;
        string? visualError = null;
        TimeSpan lastRender = TimeSpan.MinValue;
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        void Rendering(object? sender, EventArgs args)
        {
            if (args is Media.RenderingEventArgs rendering && rendering.RenderingTime == lastRender) return;
            if (args is Media.RenderingEventArgs timestamp) lastRender = timestamp.RenderingTime;
            var now = clock.Elapsed.TotalMilliseconds;
            if (transition.Animating && previous >= 0 && previousAnimation == transition.AnimationId) intervals.Add(now - previous);
            if (transition.Animating)
            {
                if (transition.PageOffset is null) visualError = "Page navigation lost its spatial position.";
                if (transition.Kind == NavigationMotion.OpenClip && editorFrame is null) editorFrame = transition.CaptureDestination();
            }
            previousAnimation = transition.AnimationId;
            previous = transition.Animating ? now : -1;
        }
        transition.FramePresented += Rendering;
        try
        {
            home.PerformClick(); await Task.Delay(400);
            sidebarBounds = sidebar.Bounds;
            foreach (var route in new[] { (clips, 1), (home, -1), (clips, 1), (settings, 1), (help, 1), (settings, -1), (clips, -1), (home, -1) })
            {
                var sampleStart = intervals.Count;
                var previousAnimationId = transition.AnimationId;
                route.Item1.PerformClick();
                if (UiMotion.Enabled)
                {
                    var prepareStart = Stopwatch.StartNew();
                    while ((!sidebar.IsDestination(route.Item1) || sidebar.Moving ||
                        Rectangle.Round(sidebar.IndicatorBounds) != route.Item1.Bounds) &&
                        prepareStart.Elapsed < TimeSpan.FromSeconds(5))
                        await Task.Delay(5);
                    if (!sidebar.IsDestination(route.Item1) || sidebar.Moving ||
                        Rectangle.Round(sidebar.IndicatorBounds) != route.Item1.Bounds)
                    {
                        var activePage = (Control?)typeof(RecorderWindow).GetField("_activePage", flags)?.GetValue(window);
                        var pendingPage = (Control?)typeof(RecorderWindow).GetField("_pendingPage", flags)?.GetValue(window);
                        var title = (Control?)typeof(RecorderWindow).GetField("_pageTitle", flags)?.GetValue(window);
                        throw new InvalidDataException($"Navigation to {route.Item1.Text} did not settle its highlight (selected={sidebar.IsDestination(route.Item1)}, moving={sidebar.Moving}, indicator={sidebar.IndicatorBounds}, target={route.Item1.Bounds}, active={activePage?.Name}, pending={pendingPage?.Name}, title={title?.Text}).");
                    }
                }
                if (UiMotion.Enabled && transition.AnimationId != previousAnimationId && transition.Direction != route.Item2)
                    throw new InvalidDataException("Route direction does not follow sidebar order.");
                if (UiMotion.Enabled && transition.CoveredBounds.IntersectsWith(sidebar.RectangleToScreen(sidebar.ClientRectangle)))
                    throw new InvalidDataException("Transition covered persistent sidebar.");
                await transition.Completion.WaitAsync(TimeSpan.FromSeconds(2));
                var samples = intervals.Skip(sampleStart).Order().ToArray();
                var report = $"Route {route.Item1.Text}: ready {transition.ReadyMilliseconds:F1} ms (snapshot {transition.SnapshotMilliseconds:F1}), animation {transition.AnimationMilliseconds:F1} ms; {samples.Length} paint intervals, p95 {(samples.Length == 0 ? 0 : samples[(int)((samples.Length - 1) * .95)]):F1} ms, max {samples.DefaultIfEmpty().Max():F1} ms.";
                Console.WriteLine(report); reports.Add(report);
                if (UiMotion.Enabled && strictPacing && (samples.Length < 5 || samples.Max() > 50)) throw new InvalidDataException($"Uninterrupted route stalled for over 50 ms or did not render enough animation frames. Last cancellation: {transition.LastCancellationReason}");
                if (transition.CoversNativeVideo || transition.Animating || sidebar.Handle != sidebarHandle || sidebar.Bounds != sidebarBounds)
                    throw new InvalidDataException($"Navigation to {route.Item1.Text}: cover={transition.CoversNativeVideo}, animating={transition.Animating}, sidebar={sidebar.Bounds} (was {sidebarBounds}), handle={sidebar.Handle == sidebarHandle}.");
                if (Rectangle.Round(sidebar.IndicatorBounds) != route.Item1.Bounds) throw new InvalidDataException("Sidebar pill missed its destination.");
            }
            await CheckPageRoutesAsync(sidebar,transition,home,clips,settings,customisation,evidence);
            var completed = transition.CompletedAnimations;
            clips.PerformClick(); await Task.Delay(35);
            settings.PerformClick(); await Task.Delay(35);
            home.PerformClick(); await Task.Delay(35);
            clips.PerformClick(); await transition.Completion.WaitAsync(TimeSpan.FromSeconds(2));
            if (!window.Gallery.Visible || transition.Animating || transition.CoversNativeVideo ||
                UiMotion.Enabled && transition.CompletedAnimations <= completed)
                throw new InvalidDataException($"Rapid navigation: gallery={window.Gallery.Visible}, animating={transition.Animating}, covered={transition.CoversNativeVideo}, completed={transition.CompletedAnimations}, previous={completed}, ready={transition.ReadyMilliseconds:F1}ms.");
            var settled = transition.CompletedAnimations;
            await Task.Delay(350);
            if (!window.Gallery.Visible || transition.CompletedAnimations != settled || transition.Animating)
                throw new InvalidDataException("Old navigation replayed after the final route settled.");

            // A resize during a running route must release the old-size cover.
            var windowState = window.WindowState;
            if (windowState == FormWindowState.Maximized) { window.WindowState = FormWindowState.Normal; await Task.Delay(100); }
            var size = window.ClientSize;
            settings.PerformClick(); await Task.Delay(35);
            window.ClientSize = new Size(size.Width - 40, size.Height - 30); await Task.Delay(60);
            if (transition.CoversNativeVideo || transition.Animating) throw new InvalidDataException("Resize retained a stale transition cover.");
            window.ClientSize = size; window.WindowState = windowState; await Task.Delay(100);
            clips.PerformClick(); await transition.Completion.WaitAsync(TimeSpan.FromSeconds(2));

            var gallery = window.Gallery; var originals = gallery.Clips.ToArray();
            var clip = originals.First();
            gallery.SetClips(Enumerable.Repeat(clip, 40).ToArray());
            gallery.AutoScrollPosition = new Point(0, 240); gallery.Update(); await Task.Delay(250);
            var scroll = gallery.AutoScrollPosition; var cache = gallery.CachedThumbnailCount;
            // Releasing outside the pressed card must cancel, not open it.
            typeof(Control).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(gallery, [new MouseEventArgs(MouseButtons.Left, 1, 30, 30, 0)]);
            typeof(Control).GetMethod("OnMouseUp", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(gallery, [new MouseEventArgs(MouseButtons.Left, 1, -10, -10, 0)]);
            if (window.EditorVisible) throw new InvalidDataException("Canceled card press opened a clip.");
            var openingStart = intervals.Count;
            window.OpenClip(clip);
            if (UiMotion.Enabled && transition.Kind != NavigationMotion.OpenClip) throw new InvalidDataException("Editor did not use depth motion.");
            await window.PreviewLoad.WaitAsync(TimeSpan.FromSeconds(15));
            var opening = intervals.Skip(openingStart).Order().ToArray();
            var openingReport = $"Open clip: {opening.Length} paint intervals, p95 {(opening.Length == 0 ? 0 : opening[(int)((opening.Length - 1) * .95)]):F1} ms, max {opening.DefaultIfEmpty().Max():F1} ms.";
            Console.WriteLine(openingReport); reports.Add(openingReport);
            if (UiMotion.Enabled && strictPacing && (opening.Length < 5 || opening.Max() > 50)) throw new InvalidDataException("Clip opening stalled for over 50 ms or rendered too few frames.");
            if (UiMotion.Enabled)
            {
                if (editorFrame is null) throw new InvalidDataException("Clip navigation never rendered its destination.");
                var root = (Control)typeof(RecorderWindow).GetField("_root", flags)!.GetValue(window)!;
                var preview = (ClipPreview)typeof(RecorderWindow).GetField("_preview", flags)!.GetValue(window)!;
                var host = (Control)typeof(ClipPreview).GetField("_host", flags)!.GetValue(preview)!;
                var center = root.PointToClient(host.PointToScreen(new Point(host.Width / 2, host.Height / 2)));
                var pixels = new byte[32 * 32 * 4];
                editorFrame.CopyPixels(new System.Windows.Int32Rect(center.X - 16, center.Y - 16, 32, 32), pixels, 32 * 4, 0);
                if (pixels.Where((_, i) => i % 4 != 3).Average(value => (double)value) < 8)
                    throw new InvalidDataException("Animated clip snapshot is black where the video should be; the live-video handoff will pop.");
                if (evidence is not null)
                {
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(editorFrame));
                    using var file = File.Create(Path.Combine(evidence, "editor-destination.png")); encoder.Save(file);
                }
            }
            window.Controls.Find("BackToLibrary", true).OfType<Button>().Single().PerformClick();
            if (UiMotion.Enabled && transition.Kind != NavigationMotion.CloseClip) throw new InvalidDataException("Back did not invert depth motion.");
            await transition.Completion.WaitAsync(TimeSpan.FromSeconds(2));
            if (!gallery.Visible || gallery.AutoScrollPosition != scroll || !gallery.Focused || gallery.SelectedClip?.Path != clip.Path || gallery.CachedThumbnailCount < cache)
                throw new InvalidDataException("Back lost clip position, focus, selection or cached thumbnails.");
            gallery.SetClips(originals); gallery.AutoScrollPosition = Point.Empty;
            home.PerformClick(); await transition.Completion.WaitAsync(TimeSpan.FromSeconds(2));
        }
        finally { transition.FramePresented -= Rendering; }
        if (visualError is not null) throw new InvalidDataException(visualError);
        if (evidence is not null) File.WriteAllLines(Path.Combine(evidence, "route-pacing.txt"), reports);
        if (intervals.Count > 0)
        {
            var ordered = intervals.Order().ToArray();
            Console.WriteLine($"Native transition paint intervals: {ordered.Length} intervals, p95 {ordered[(int)((ordered.Length - 1) * .95)]:F1} ms, max {ordered[^1]:F1} ms (not a GPU presentation/FPS-impact measurement).");
        }
        if (UiMotion.Enabled) await CheckCompositedPixelsAsync(window);
        await CheckSelectedIconLoopsAsync(window, sidebar, home, clips, settings, help, transition);
        Console.WriteLine("PASS Home/Clips/Settings ordered routes, rapid interruption, stable sidebar, inverse clip navigation, canceled press, preserved scroll/focus/thumbnail cache and composited pixels");
    }

    internal static async Task RunPageRoutesAsync(RecorderWindow window,string evidence)
    {
        var sidebar=(NavigationSidebar)window.Controls.Find("Sidebar",true).Single();
        var transition=window.Controls.OfType<UiTransition>().Single();
        Button Nav(string name)=>sidebar.Controls.OfType<Button>().Single(button=>button.Text==name);
        await CheckPageRoutesAsync(sidebar,transition,Nav("Home"),Nav("Clips"),Nav("Settings"),Nav("Customisation"),evidence);
    }

    private static async Task CheckPageRoutesAsync(NavigationSidebar sidebar,UiTransition transition,
        Button home,Button clips,Button settings,Button customisation,string? evidence)
    {
        if(!UiMotion.Enabled)return;
        foreach(var route in new[]
        {
            (home,settings,"home-settings"),(settings,home,"settings-home"),
            (home,settings,"home-settings-again"),(settings,clips,"settings-clips"),(clips,settings,"clips-settings"),
            (settings,customisation,"settings-customisation"),(customisation,home,"customisation-home"),
            (home,customisation,"home-customisation"),(customisation,clips,"customisation-clips"),
            (clips,customisation,"clips-customisation"),(customisation,home,"customisation-home-again"),
            (home,clips,"home-clips"),(clips,home,"clips-home")
        })
        {
            if(!sidebar.IsDestination(route.Item1))throw new InvalidDataException($"{route.Item3}: route started from the wrong page.");
            var animation=transition.AnimationId;
            route.Item2.PerformClick();
            var started=Stopwatch.StartNew();
            while((transition.AnimationId==animation||!transition.Animating)&&started.Elapsed<TimeSpan.FromSeconds(3))await Task.Delay(4);
            if(transition.AnimationId==animation||transition.Kind!=NavigationMotion.Page||!transition.Animating)
            {
                var active=(Control?)typeof(RecorderWindow).GetField("_activePage",BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(sidebar.FindForm());
                var pending=(Control?)typeof(RecorderWindow).GetField("_pendingPage",BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(sidebar.FindForm());
                throw new InvalidDataException($"{route.Item3}: navigation did not start the shared page glide (kind={transition.Kind}, running={transition.Animating}, cover={transition.CoversNativeVideo}, id={transition.AnimationId}/{animation}, active={active?.Name}, pending={pending?.Name}, selected source={sidebar.IsDestination(route.Item1)}, motion={UiMotion.Enabled}, cancel={transition.LastCancellationReason}).");
            }
            await Task.Delay(55);
            var bounds=transition.PageBounds;
            var expectedYSign=route.Item2.Top<route.Item1.Top?-1:1;
            if(bounds is not{} page||Math.Abs(page.Y)<5||Math.Sign(page.Y)!=expectedYSign||page.X!=0||page.Width!=transition.CoveredBounds.Width||page.Height!=transition.CoveredBounds.Height)
                throw new InvalidDataException($"{route.Item3}: full-size page surface did not glide from the expected edge ({bounds}).");
            if(evidence is not null&&route.Item3 is ("settings-home" or "settings-clips" or "customisation-home" or "customisation-clips"))
            {
                SaveFrame(transition.CaptureFrame(),Path.Combine(evidence,route.Item3+"-entry.png"));
                SaveFrame(transition.CaptureDestination(),Path.Combine(evidence,route.Item3+"-destination.png"));
            }
            await transition.Completion.WaitAsync(TimeSpan.FromSeconds(3));
            if(!sidebar.IsDestination(route.Item2))throw new InvalidDataException($"{route.Item3}: navigation did not settle on its destination.");
        }
        if(!sidebar.IsDestination(home)) { home.PerformClick();await transition.Completion.WaitAsync(TimeSpan.FromSeconds(3)); }
        Console.WriteLine("PASS 13 Home/Clips/Settings/Customisation routes use the expected shared page glide; captured all four incoming Replay Controls routes.");

        static void SaveFrame(System.Windows.Media.Imaging.BitmapSource? frame,string path)
        {
            if(frame is null)throw new InvalidDataException("Page glide did not expose a rendered proof frame.");
            var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(frame));
            using var file=File.Create(path);encoder.Save(file);
        }
    }

    private static async Task CheckSelectedIconLoopsAsync(RecorderWindow window, NavigationSidebar sidebar, Button home, Button clips, Button settings, Button help, UiTransition transition)
    {
        static Bitmap Paint(Control control) { var image = new Bitmap(control.Width,control.Height); control.DrawToBitmap(image,control.ClientRectangle); return image; }
        static int Difference(Bitmap first, Bitmap second)
        { var count=0; for(var y=0;y<first.Height;y++) for(var x=0;x<first.Width;x++) if(first.GetPixel(x,y)!=second.GetPixel(x,y))count++; return count; }
        foreach (var selected in new[] { home,clips,settings })
        {
            selected.PerformClick(); await transition.Completion; await Task.Delay(240);
            if (sidebar.AnimatedItem != (UiMotion.Enabled ? selected : null)) throw new InvalidDataException("Selected navigation icon does not own its animation.");
            var inactive = selected == home ? clips : home;
            using var activeBefore = Paint(selected); using var idleBefore = Paint(inactive);
            await Task.Delay(360);
            using var activeAfter = Paint(selected); using var idleAfter = Paint(inactive);
            if (UiMotion.Enabled && Difference(activeBefore,activeAfter)<2) throw new InvalidDataException("Selected navigation icon is static.");
            if (Difference(idleBefore,idleAfter)!=0) throw new InvalidDataException("An unselected navigation icon is still animating.");
        }
        var state = window.WindowState; window.WindowState = FormWindowState.Minimized; await Task.Delay(100);
        if (sidebar.AnimatedItem is not null) throw new InvalidDataException("Icon timer runs while minimized.");
        window.WindowState = state; await Task.Delay(150);
        help.PerformClick(); await transition.Completion;
        if (sidebar.AnimatedItem is not null) throw new InvalidDataException("Unanimated Help retained the previous icon loop.");
        home.PerformClick(); await transition.Completion;
        window.Hide(); await Task.Delay(80);
        if (sidebar.AnimatedItem is not null) throw new InvalidDataException("Icon timer runs in the tray.");
        window.Show(); await Task.Delay(150);
        if (sidebar.AnimatedItem != (UiMotion.Enabled ? home : null)) throw new InvalidDataException("Visible selected icon did not resume.");
        Console.WriteLine("PASS selected-only steam/clip/cog raster motion, static inactive icons, and hidden/minimized timer suspension");
    }

    private static async Task CheckCompositedPixelsAsync(Form window)
    {
        using var surface = new Panel { Bounds = new Rectangle(220, 230, 320, 180), BackColor = Color.Red };
        using var transition = new UiTransition();
        window.Controls.Add(surface); window.Controls.Add(transition); surface.BringToFront(); surface.Update();
        var version = transition.Prepare(surface);
        await transition.WaitForExitAsync(version);
        surface.BackColor = Color.Blue; surface.Update();
        var reveal = transition.RevealAsync(surface, version);
        var wait = Stopwatch.StartNew();
        // Sample the Vertical Glide reveal: enters from slightly below (Y > 0) with zero horizontal shift or zoom.
        while((!transition.Entering||transition.PageBounds is not{} bounds||bounds.Y<=0.5f)&&wait.ElapsedMilliseconds<1500)await Task.Delay(5);
        var frame=transition.CaptureFrame()??throw new InvalidDataException("No composited transition frame");
        if(transition.PageOffset!=0||transition.PageBounds is not{} page||page.X!=0||page.Width!=320||page.Y<=0)
            throw new InvalidDataException("Page entrance did not glide vertically without lateral sliding or zoom");
        var center=new byte[4];frame.CopyPixels(new System.Windows.Int32Rect(160,90,1,1),center,4,0);
        if(center[1]>10||center[0]+center[2]<230)throw new InvalidDataException("Page reveal exposed an empty frame");
        await reveal.WaitAsync(TimeSpan.FromSeconds(2));
        if (transition.CoversNativeVideo || transition.Animating) throw new InvalidDataException("Composited transition did not release its surface.");
        window.Controls.Remove(surface); window.Controls.Remove(transition);
    }
}
