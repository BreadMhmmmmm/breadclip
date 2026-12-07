using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using InstantReplay.Poc.Platform;
using InstantReplay.Tray;
using Media = System.Windows.Media;
using Wpf = System.Windows;
using Controls = System.Windows.Controls;

internal static class SidebarMotionChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidDataException(message); }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRectangle { internal int Left, Top, Right, Bottom; }
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out NativeRectangle value, int size);
    private static Rectangle VisibleWindowBounds(Form window)
    {
        var result = DwmGetWindowAttribute(window.Handle, 9, out var bounds, Marshal.SizeOf<NativeRectangle>());
        Require(result == 0, $"DWM could not report the maximized window's visible frame (HRESULT 0x{result:X8}).");
        return Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
    }
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    // Motion runs at the screen's full rate only while the app is in front.
    private static string ForegroundName()
    {
        var window = GetForegroundWindow(); GetWindowThreadProcessId(window, out var process);
        return window == 0 ? "nothing" : process != (uint)Environment.ProcessId ? "another app" : Control.FromHandle(window) is { } control ? control.GetType().Name : "own window";
    }
    private static void CheckCardAspectInterpolation()
    {
        using var previewImage = new Bitmap(160, 90);
        using var durationOverlay = new Bitmap(58, 23, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var unreadOverlay = new Bitmap(54, 20, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        var card = new SidebarClipCard("fixture", new Rectangle(0, 0, 420, 260), new Rectangle(0, 0, 560, 300),
            new Rectangle(12, 18, 396, 188), new Rectangle(12, 18, 536, 210), 10, previewImage,
            new Rectangle(12, 228, 536, 71), WindowTheme.Surface, 10, 18, 18, .5f, .5f, durationOverlay, unreadOverlay);
        using var portrait = new Bitmap(90, 160);
        for (var step = 0; step <= 20; step++)
        {
            var progress = step / 20d;
            var frame = card.At(progress);
            var preview = card.PreviewContent(progress);
            var box = card.PreviewLayout(step / 20d);
            var source = card.PreviewSource(progress);
            var verticalCard = card with { PreviewImage = portrait };
            var vertical = verticalCard.PreviewContent(progress);
            Require(verticalCard.PreviewSource(progress) == new Rectangle(Point.Empty, portrait.Size) &&
                Math.Abs(vertical.Width / vertical.Height - 90f / 160) < .001f &&
                vertical.Left >= box.Left && vertical.Right <= box.Right && vertical.Top >= box.Top && vertical.Bottom <= box.Bottom,
                $"Portrait clip cropped or stretched at interpolation step {step}.");
            var selection = (card with { SelectionOverlay = unreadOverlay }).SelectionLayout(progress);
            Require(Math.Abs(selection.Left - box.Left - 9) < .01f && Math.Abs(selection.Top - box.Top - 9) < .01f &&
                selection.Size == unreadOverlay.Size, "Selection checkbox moved away from its preview corner.");
            Require(preview == box, $"Sidebar preview snapped away from its viewport at interpolation step {step}.");
            Require(source.Left >= 0 && source.Top >= 0 && source.Right <= previewImage.Width + .1 && source.Bottom <= previewImage.Height + .1 &&
                Math.Abs(source.Width / source.Height - box.Width / box.Height) < .005,
                $"Sidebar preview was stretched or its source crop escaped at interpolation step {step}.");
            Require(preview.Left >= box.Left - .1 && preview.Top >= box.Top - .1 && preview.Right <= box.Right + .1 && preview.Bottom <= box.Bottom + .1,
                $"Sidebar preview escaped its card at interpolation step {step}.");
            var footer = card.FooterLayout(progress);
            var bounds = card.Interpolate(progress);
            Require(Math.Abs(footer.Left - box.Left) < .01 && Math.Abs(footer.Top - box.Bottom) < .01 &&
                Math.Abs(footer.Width - box.Width) < .01 && footer.Bottom <= bounds.Bottom + .01,
                $"Sidebar footer detached from the preview at interpolation step {step}.");
            Require(Math.Abs(frame.CardRadius - 18) < .01 && Math.Abs(frame.PreviewHover - .5) < .01,
                $"Sidebar card shape or hover outline changed abruptly at interpolation step {step}.");
            Require(Math.Abs(frame.DurationBounds.Right - (box.Right - 7)) < .01 &&
                Math.Abs(frame.DurationBounds.Bottom - (box.Bottom - 6)) < .01,
                $"Sidebar duration badge detached from the preview at interpolation step {step}.");
            Require(Math.Abs(frame.UnreadBadgeBounds.Right - (box.Right + unreadOverlay.Width * .25f)) < .01 &&
                Math.Abs(frame.UnreadBadgeBounds.Top - (box.Top - unreadOverlay.Height * .5f)) < .01,
                $"Sidebar unread tag detached from the preview at interpolation step {step}.");
        }
    }
    private static void CheckPhysicalKnobs(RecorderWindow window)
    {
        var dial = Descendants(window).OfType<RecordingDurationDial>().Single();
        var dialBefore = dial.ThumbBounds;
        var dialPressure = typeof(RecordingDurationDial).GetField("_thumbFeedback", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var oldDialPressure = dialPressure.GetValue(dial);
        try
        {
            dialPressure.SetValue(dial, .75d);
            var dialHover = dial.ThumbBounds;
            Require(Math.Abs(dialBefore.Width - dialHover.Width) < .01 && Math.Abs(dialBefore.Height - dialHover.Height) < .01,
                "Replay length knob changed size on hover.");
        }
        finally { dialPressure.SetValue(dial, oldDialPressure); }

        var slider = Descendants(window).OfType<ModernSlider>().Single(control => control.Parent is RecordingChoiceSlider);
        var face = slider.Controls.OfType<ControlFace>().Single();
        var sliderBefore = slider.ThumbBounds;
        var sliderPressure = typeof(ModernSlider).GetField("_thumbFeedback", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var oldSliderPressure = sliderPressure.GetValue(slider);
        try
        {
            sliderPressure.SetValue(slider, 0d);
            using var idle = new Bitmap(face.Width, face.Height);
            face.DrawToBitmap(idle, face.ClientRectangle);
            sliderPressure.SetValue(slider, 1.15d);
            using var hover = new Bitmap(face.Width, face.Height);
            face.DrawToBitmap(hover, face.ClientRectangle);
            var sliderHover = slider.ThumbBounds;
            Require(Math.Abs(sliderBefore.Width - sliderHover.Width) < .01 && Math.Abs(sliderBefore.Height - sliderHover.Height) < .01,
                "Frame-rate knob changed size on hover.");
            var probe = new Point((int)Math.Round(sliderBefore.Left + sliderBefore.Width / 2), (int)Math.Floor(sliderBefore.Top) - 2);
            if (face.ClientRectangle.Contains(probe))
                Require(idle.GetPixel(probe.X, probe.Y).ToArgb() == hover.GetPixel(probe.X, probe.Y).ToArgb(),
                    "Legacy circular hover glow is still painted around the frame-rate knob.");
        }
        finally { sliderPressure.SetValue(slider, oldSliderPressure); }
        Console.WriteLine("PASS physical knob hover size and legacy halo checks.");
    }
    internal static async Task RunHomeResponsiveAsync(RecorderWindow window, string evidence, bool motionOnly = false)
    {
        Directory.CreateDirectory(evidence);
        var sidebar = (NavigationSidebar)window.Controls.Find("Sidebar", true).Single();
        var toggle = (Button)window.Controls.Find("ToggleSidebar", true).Single();
        var transition = window.Controls.OfType<UiTransition>().Single();
        var shell = (Control)typeof(RecorderWindow).GetField("_shell", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        var dashboard = (DashboardView)typeof(RecorderWindow).GetField("_dashboard", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        var toolbar = (RecordingToolbar)typeof(RecorderWindow).GetField("_recordingToolbar", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        var estimateControl = toolbar.Controls.OfType<RecordingEstimate>().Single();
        var column = (DashboardWidgetColumn)dashboard.Controls.Find("DashboardWidgetColumn", true).Single();
        var audio = (AudioDevicesCard)dashboard.Controls.Find("DashboardAudioDevices", true).Single();
        var reports = new List<string>();
        window.TopMost = true;
        async Task SettleSidebarAsync()
        {
            var edgeStart = sidebar.Width;
            var expected = edgeStart == UiScale.SidebarCollapsedWidth ? UiScale.SidebarExpandedWidth : UiScale.SidebarCollapsedWidth;
            var clipsTile = (DashboardTile)dashboard.Controls.Find("DashboardClips", true).Single();
            var mark = (RoundedButton)dashboard.Controls.Find("MarkAllClipsSeen", true).Single();
            var showAll = (RoundedButton)dashboard.Controls.Find("ShowAllSavedClips", true).Single();
            Require(mark.Right == showAll.Right, "Saved Clips actions do not share a right alignment.");
            void CheckPreviewEdges()
            {
                var gallery = dashboard.SavedClipsGallery;
                var (left, right) = gallery.PreviewRowEdges;
                Require(clipsTile.HeadingInset == gallery.Left + left && showAll.Right == gallery.Left + right,
                    "Saved Clips heading or Show all extends past the preview row.");
            }
            CheckPreviewEdges();
            var actionControls = new[]
            {
                (Control)dashboard.Controls.Find("MarkAllClipsSeen", true).Single(),
                dashboard.Controls.Find("ShowAllSavedClips", true).Single()
            };
            var estimateBoundsBefore = shell.RectangleToClient(estimateControl.RectangleToScreen(estimateControl.ClientRectangle));
            var estimateStripsBefore = toolbar.SidebarStrips(shell, edgeStart);
            var saveFace = toolbar.SidebarSaveFace(shell);
            var saveFaceIndex = Array.FindIndex(estimateStripsBefore, strip =>
                strip.Left == saveFace.Left && strip.Right == saveFace.Right &&
                strip.Top <= saveFace.Top && strip.Bottom >= saveFace.Bottom);
            if (estimateStripsBefore.Length > 0)
                Require(saveFaceIndex >= 0, "Save Clip lettering is not isolated from its resizing surround.");
            var displayTile = Descendants(toolbar).OfType<RecordingDisplayTile>().Single().Parent!;
            var qualityTile = Descendants(toolbar).OfType<RecordingQualityTile>().Single().Parent!;
            Rectangle InShell(Control control) => shell.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
            var displayBounds = InShell(displayTile);
            var qualityBounds = InShell(qualityTile);
            var replayTiles = toolbar.Controls.OfType<RecordingField>().Where(field => field.TileStyle).ToArray();
            var replaySizes = replayTiles.Select(tile => tile.Size).ToArray();
            var seamIndex = Array.FindIndex(estimateStripsBefore, strip =>
                strip.Left < displayBounds.Right && strip.Right > qualityBounds.Left &&
                strip.Top < displayBounds.Top && strip.Bottom > displayBounds.Bottom);
            if (estimateStripsBefore.Length > 0)
                Require(seamIndex >= 0, "Display and Quality rims or their shadows are split across replay strips.");
            var estimateStripBefore = estimateStripsBefore.FirstOrDefault(strip =>
                strip.Left == estimateBoundsBefore.Left && strip.Right == estimateBoundsBefore.Right &&
                strip.Top <= estimateBoundsBefore.Top && strip.Bottom >= estimateBoundsBefore.Bottom);
            var estimateStripIndex = Array.FindIndex(estimateStripsBefore, strip => strip == estimateStripBefore);
            var estimateStripTarget = estimateStripBefore;
            if (estimateStripsBefore.Length > 0)
                Require(estimateStripBefore.Width == estimateBoundsBefore.Width, "Replay estimate is not isolated from the horizontally stretched dock strip.");
            var edges = new List<double>(); var gaps = new List<double>(); long last = 0;
            var dockStripFrames = new List<RectangleF>();
            void OnFrame(object? _, EventArgs __)
            {
                if (transition.Kind != NavigationMotion.Sidebar || !transition.Animating || transition.SidebarEdge is not { } edge) return;
                if (transition.MovingContentBounds is not { } bounds || Math.Abs(bounds.Left-edge)>.2 || Math.Abs(bounds.Right-shell.ClientSize.Width)>.2)
                    throw new InvalidDataException($"Sidebar cover exposed a gap at {window.ClientSize}: edge={edge:F1}, content={transition.MovingContentBounds}, shell={shell.ClientSize}.");
                if (estimateStripIndex >= 0 && transition.SidebarDockStripBounds is { } strips)
                {
                    Require(strips.Count == estimateStripsBefore.Length + 8, "Replay or Saved Clips strips were missing during sidebar motion.");
                    var seam = strips[seamIndex];
                    Require(Math.Abs(strips[saveFaceIndex].Width - saveFace.Width) < .1f,
                        "Save Clip lettering stretched during sidebar motion.");
                    Require(Math.Abs(seam.Width - estimateStripsBefore[seamIndex].Width) < .1f &&
                        Math.Abs(seam.Height - estimateStripsBefore[seamIndex].Height) < .1f,
                        "Display and Quality seam was stretched during sidebar motion.");
                    Require(Math.Abs(strips[estimateStripsBefore.Length + 3].Width - mark.Width) < .5f &&
                        Math.Abs(strips[estimateStripsBefore.Length + 6].Width - showAll.Width) < .5f,
                        "A Saved Clips action stretched during sidebar motion.");
                    var t = Math.Clamp((edge - edgeStart) / (expected - edgeStart), 0, 1);
                    var expectedStrip = new SidebarStrip(estimateStripBefore, estimateStripTarget).Interpolate(t);
                    var currentStrip = strips[estimateStripIndex];
                    Require(Math.Abs(currentStrip.Width - estimateBoundsBefore.Width) < .5f &&
                        Math.Abs(currentStrip.Left - expectedStrip.Left) < .5f &&
                        Math.Abs(currentStrip.Top - estimateStripBefore.Top) < .1f &&
                        Math.Abs(currentStrip.Height - estimateStripBefore.Height) < .1f,
                        "Replay estimate strip resized or detached from the moving replay dock.");
                    dockStripFrames.Add(currentStrip);
                }
                if (UiMotion.Enabled && edges.Count is 0 or 7 or 15)
                    foreach (var control in actionControls)
                    {
                        var capture = control.RectangleToScreen(control.ClientRectangle);
                        capture.Inflate(Math.Abs(expected - edgeStart) + 16, 8);
                        using var image = new Bitmap(Math.Max(1, capture.Width), Math.Max(1, capture.Height));
                        using (var graphics = Graphics.FromImage(image)) graphics.CopyFromScreen(capture.Location, Point.Empty, image.Size);
                        image.Save(Path.Combine(evidence, $"sidebar-actions-{edgeStart}-{expected}-{edges.Count + 1:D2}-{control.Name}.png"));
                    }
                var now=Stopwatch.GetTimestamp();if(last!=0)gaps.Add(Stopwatch.GetElapsedTime(last,now).TotalMilliseconds);last=now;edges.Add(edge);
            }
            transition.FramePresented+=OnFrame;
            try
            {
                toggle.PerformClick();
                var targetStrips = toolbar.SidebarStrips(shell, expected);
                if (estimateStripIndex >= 0 && targetStrips.Length == estimateStripsBefore.Length)
                    estimateStripTarget = targetStrips[estimateStripIndex];
                var completed = transition.Completion;
                await completed.WaitAsync(TimeSpan.FromSeconds(3));
            }
            finally { transition.FramePresented-=OnFrame; }
            if (estimateStripsBefore.Length > 0)
                Require(replayTiles.Select(tile => tile.Size).SequenceEqual(replaySizes),
                    "Replay tile layout changed size with the sidebar.");
            Require(mark.Right == showAll.Right, "Saved Clips actions lost their shared right alignment.");
            CheckPreviewEdges();
            if (estimateStripsBefore.Length > 0)
            {
                var estimateBoundsAfter = shell.RectangleToClient(estimateControl.RectangleToScreen(estimateControl.ClientRectangle));
                var estimateStripsAfter = toolbar.SidebarStrips(shell, expected);
                var estimateStripAfter = estimateStripsAfter.FirstOrDefault(strip =>
                    strip.Left == estimateBoundsAfter.Left && strip.Right == estimateBoundsAfter.Right &&
                    strip.Top <= estimateBoundsAfter.Top && strip.Bottom >= estimateBoundsAfter.Bottom);
                Require(estimateStripIndex >= 0 && dockStripFrames.Count >= 8 &&
                    estimateControl.Width == estimateBoundsBefore.Width && estimateStripAfter.Width == estimateBoundsAfter.Width &&
                    estimateStripBefore.Width == estimateStripAfter.Width,
                    "Replay estimate changed size instead of only translating with the dock.");
            }
            Require(sidebar.Width==expected,"Sidebar did not settle at its DPI-scaled width.");
            CheckHomeWidgetGeometry(window,dashboard,column,audio);
            if(UiMotion.Enabled)
            {
                Require(edges.Count>=8,"Sidebar did not present enough intermediate frames.");
                Require(edges.Zip(edges.Skip(1),(a,b)=>(expected-edgeStart)*(b-a)).All(delta=>delta>=-.1),"Sidebar movement reversed or jittered.");
                Require(gaps.Count>0&&gaps.Max()<50,$"Sidebar frame gap exceeded 50ms: {gaps.DefaultIfEmpty().Max():F1}ms.");
            }
            var actionReport = $"{window.ClientSize}: {edgeStart}->{expected}; {edges.Count} shared-page action-motion frames; actions render in the same transformed snapshot; estimate strip width={estimateControl.Width}px, {dockStripFrames.Count} constant-width dock frames.";
            reports.Add(actionReport);
            File.AppendAllLines(Path.Combine(evidence, "sidebar-controls-motion.txt"), [actionReport]);
            var root=(Control)typeof(RecorderWindow).GetField("_root",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(window)!;
            var shellAudioLeft=shell.PointToClient(dashboard.PointToScreen(Point.Empty)).X+column.Left+audio.Left;
            reports.Add($"{window.ClientSize}: sidebar {edgeStart}->{expected}; shell {shell.ClientSize}; audio width {audio.Width}, shell-right {shellAudioLeft+audio.Width}; {edges.Count} frames, max gap {gaps.DefaultIfEmpty().Max():F1}ms.");
        }
        window.WindowState=FormWindowState.Normal;
        var homeNav=(Button)window.Controls.Find("HomeNav",true).FirstOrDefault()!;
        if(homeNav is not null)homeNav.PerformClick();
        await transition.Completion.WaitAsync(TimeSpan.FromSeconds(3));
        var displayTile = window.Controls.Find("RecordingDisplayTile", true).Single();
        var coldEstimate = window.Controls.Find("ReplaySizeEstimate", true).Single();
        var physicalSelector = displayTile.Controls.OfType<ComboBox>().Single();
        for (var wait = 0; wait < 20 && (!physicalSelector.Enabled || physicalSelector.Items.OfType<Display>().Count() < 2); wait++)
            await Task.Delay(50);
        if (!coldEstimate.Text.Contains("1 display") && physicalSelector.Items.OfType<Display>().FirstOrDefault() is { } first)
        {
            physicalSelector.SelectedItem = first;
            await Task.Delay(350);
        }
        var unselectedMonitor = displayTile.Controls.Find("RecordingDisplayMap", true).Single().Controls
            .OfType<RoundedButton>().FirstOrDefault(button => button.Enabled && !button.Emphasized);
        if (coldEstimate.Text.Contains("1 display") && unselectedMonitor is not null)
        {
            var coldQuality = (ComboBox)window.Controls.Find("QuickQuality", true).Single();
            var coldPreset = coldQuality.SelectedItem;
            var coldField = coldEstimate.Parent!;
            var estimateBand = new Rectangle(coldField.PointToScreen(Point.Empty),
                new Size(Math.Min(coldField.Parent!.Width - coldField.Left, coldField.Width + 100), coldField.Height));
            var monitorBand = new Rectangle(displayTile.PointToScreen(Point.Empty), displayTile.Size);
            for (var trial = 0; trial < 4; trial++)
            {
                var bounds = Rectangle.Union(estimateBand, monitorBand);
                var frames = new List<(double Ms, Bitmap Frame)>();
                using var ready = new ManualResetEventSlim();
                long clicked = 0;
                var capture = Task.Factory.StartNew(() =>
                {
                    while (frames.Count < 36)
                    {
                        var frame = new Bitmap(bounds.Width, bounds.Height);
                        using (var g = Graphics.FromImage(frame))
                            g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
                        var origin = Interlocked.Read(ref clicked);
                        frames.Add((origin == 0 ? -1 : Stopwatch.GetElapsedTime(origin).TotalMilliseconds, frame));
                        ready.Set();
                        Thread.Sleep(9);
                    }
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                Require(ready.Wait(TimeSpan.FromSeconds(2)), "Display recording could not capture the initial frame.");
                var ticks = new List<double>();
                var qualityLayouts = 0;
                void MarkTick() => ticks.Add(Stopwatch.GetElapsedTime(clicked).TotalMilliseconds);
                void MarkLayout(object? sender, LayoutEventArgs args) => qualityLayouts++;
                Interlocked.Exchange(ref clicked, Stopwatch.GetTimestamp());
                UiFrameClock.PassiveTick += MarkTick;
                coldQuality.Parent!.Layout += MarkLayout;
                try
                {
                    unselectedMonitor.PerformClick();
                    reports.Add($"Monitor click handler {Stopwatch.GetElapsedTime(clicked).TotalMilliseconds:F1} ms.");
                    await capture;
                }
                finally
                {
                    UiFrameClock.PassiveTick -= MarkTick;
                    coldQuality.Parent!.Layout -= MarkLayout;
                }
                reports.Add($"Quality parent layouts during click: {qualityLayouts}.");
                var adding = trial % 2 == 0;
                Require(coldEstimate.Text.Contains(adding ? "2 displays" : "1 display"),
                    "The monitor selection did not update the estimate.");
                if (trial == 0) reports.Add($"First physical selection: {coldPreset} -> {coldQuality.SelectedItem}.");

                var path = Path.Combine(evidence, trial switch
                {
                    0 => "first-display-selection", 1 => "first-display-removal",
                    2 => "repeat-display-selection", _ => "repeat-display-removal"
                });
                Directory.CreateDirectory(path);
                File.WriteAllLines(Path.Combine(path, "ui-ticks.txt"), ticks.Select(ms => FormattableString.Invariant($"{ms:F2}")));
                File.WriteAllLines(Path.Combine(path, "frames.csv"), new[] { "frame,ms" }.Concat(frames.Select((f, i) =>
                    FormattableString.Invariant($"{i:D2},{f.Ms:F2}"))));
                for (var i = 0; i < frames.Count; i++)
                {
                    using var frame = frames[i].Frame;
                    frame.Save(Path.Combine(path, $"{i:D2}.png"));
                }
                await Task.Delay(350);
            }
            reports.Add("Recorded first and repeat hardware monitor clicks (screen pixels and timestamps).");
        }
        else reports.Add($"Hardware recording skipped: displays={physicalSelector.Items.OfType<Display>().Count()}, enabled={physicalSelector.Enabled}, estimate={coldEstimate.Text}.");
        foreach(var size in new[]{new Size(1920,1080),new Size(2560,1440)})
        {
            window.ClientSize=size;
            typeof(RecorderWindow).GetMethod("LayoutShell",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,[false]);
            window.PerformLayout();shell.PerformLayout();dashboard.PerformLayout();Application.DoEvents();await Task.Delay(140);
            CheckHomeWidgetGeometry(window,dashboard,column,audio);
            if(sidebar.Width!=UiScale.SidebarExpandedWidth)await SettleSidebarAsync();
            var gallery = dashboard.SavedClipsGallery;
            var cardHeight = typeof(ClipGallery).GetProperty("CardHeight", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var expandedHeight = (int)cardHeight.GetValue(gallery)!;
            Save("expanded");
            if (motionOnly)
            {
                await SettleSidebarAsync();
                Save("collapsed");
                await SettleSidebarAsync();
                Save("restored");
                continue;
            }
            await SettleSidebarAsync();
            var collapsedHeight = (int)cardHeight.GetValue(gallery)!;
            Require(expandedHeight == collapsedHeight, $"Saved clip height changed: {expandedHeight}->{collapsedHeight}.");
            Save("collapsed");
            await SettleSidebarAsync();
            Require((int)cardHeight.GetValue(gallery)! == expandedHeight, "Saved clip height changed after expanding.");
            Save("restored");
            void Save(string state)
            {
                using var image=new Bitmap(window.Width,window.Height);
                window.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));
                image.Save(Path.Combine(evidence,$"home-sidebar-{size.Width}x{size.Height}-{state}.png"));
            }
        }
        if (motionOnly)
        {
            CheckCardAspectInterpolation();
            var clips = sidebar.Controls.OfType<Button>().Single(button => button.Text == "Clips");
            clips.PerformClick();
            await transition.Completion.WaitAsync(TimeSpan.FromSeconds(3));
            foreach (var name in new[] { "ClipSort", "GameFilter" })
            {
                var filter = window.Controls.Find(name, true).Single();
                var face = filter.Parent!.Controls.OfType<ControlFace>().Single();
                Require(filter.Visible && face.Bounds == filter.Bounds, $"{name} face does not cover the native dropdown.");
                using var image = new Bitmap(face.Width, face.Height);
                using (var graphics = Graphics.FromImage(image))
                    graphics.CopyFromScreen(face.PointToScreen(Point.Empty), Point.Empty, image.Size);
                for (var y = image.Height - Math.Min(image.Height, 7); y < image.Height; y++)
                    for (var x = 0; x < image.Width; x++)
                    {
                        var pixel = image.GetPixel(x, y);
                        Require(pixel.R < 190 || pixel.G < 190 || pixel.B < 190, $"{name} shows a white native strip at {x},{y}.");
                    }
                image.Save(Path.Combine(evidence, $"clips-{name}.png"));
            }
            if (UiMotion.Enabled)
            {
                var toolbarBounds = window.Controls.Find("LibraryToolbar", true).Single();
                var start = shell.PointToClient(toolbarBounds.PointToScreen(Point.Empty)).Y;
                var secondRow = start + ((TableLayoutPanel)toolbarBounds).GetRowHeights()[0];
                for (var direction = 0; direction < 2; direction++)
                {
                    var frames = 0;
                    void CheckToolbarFrame(object? sender, EventArgs args)
                    {
                        if (transition.Animating && transition.SidebarDockStripBounds is { } strips &&
                            strips.Count(strip => Math.Abs(strip.Top - start) < .5f) == 4 &&
                            strips.Count(strip => Math.Abs(strip.Top - secondRow) < .5f) == 5)
                            frames++;
                    }
                    transition.FramePresented += CheckToolbarFrame;
                    try
                    {
                        toggle.PerformClick();
                        await transition.Completion.WaitAsync(TimeSpan.FromSeconds(3));
                    }
                    finally { transition.FramePresented -= CheckToolbarFrame; }
                    Require(frames >= 8, "Clips toolbar did not participate in the sidebar motion.");
                }
            }
            if (window.Gallery.Clips.Count >= 8)
            {
                var gallery = window.Gallery;
                window.ClientSize = new Size(1360, 900);
                gallery.SetListMode(true);
                await Task.Delay(450);
                Require(gallery.EdgeFadeStrength == 1, "Scrollable Clips did not show a full edge fade.");
                gallery.AutoScrollPosition = new Point(0, int.MaxValue);
                var bottom = -gallery.AutoScrollPosition.Y;
                Require(bottom > 20 && gallery.EdgeFadeStrength == 0, "The Clips blur remained at the bottom.");
                foreach (var remaining in new[] { 20, 10, 0 })
                {
                    gallery.AutoScrollPosition = new Point(0, bottom - remaining);
                    var strength = gallery.EdgeFadeStrength;
                    Require(remaining == 0 ? strength == 0 : strength is > 0 and < 1,
                        "Clips blur did not react progressively near the bottom.");
                    using var frame = UiTransition.Snapshot(gallery) ?? throw new InvalidDataException("Could not capture Clips scroll edge.");
                    frame.Image.Save(Path.Combine(evidence, $"clips-edge-{remaining}.png"));
                }
            }
            var previousPage = "Clips";
            foreach (var name in new[] { "Settings", "Home", "Customisation", "Clips", "Settings", "Clips", "Customisation", "Home" })
            {
                var previous = transition.CompletedAnimations;
                var glides = new HashSet<int>();
                System.Windows.Media.Imaging.BitmapSource? incoming = null, settled = null;
                var entersReplay = previousPage is "Settings" or "Customisation" && name is "Home" or "Clips";
                void RecordGlide(object? sender, EventArgs args)
                {
                    if (transition.Animating && transition.Kind == NavigationMotion.Page && transition.PageBounds is { } bounds)
                    {
                        glides.Add((int)Math.Round(bounds.Y));
                        if (entersReplay && incoming is null && bounds.Y is < -8 and > -24)
                        {
                            incoming = transition.CaptureFrame();
                            settled = transition.CaptureDestination();
                        }
                    }
                }
                transition.FramePresented += RecordGlide;
                try
                {
                    sidebar.Controls.OfType<Button>().Single(button => button.Text == name).PerformClick();
                    await transition.Completion.WaitAsync(TimeSpan.FromSeconds(3));
                }
                finally { transition.FramePresented -= RecordGlide; }
                Require(!UiMotion.Enabled || transition.CompletedAnimations == previous + 1 && glides.Count >= 3,
                    $"Navigation to {name} skipped its page glide ({glides.Count} positions): {transition.LastCancellationReason}.");
                if (entersReplay && UiMotion.Enabled)
                {
                    Require(incoming is not null && settled is not null, $"Could not capture the incoming page from {previousPage} to {name}.");
                    SaveFrame(incoming!, "incoming");
                    SaveFrame(settled!, "destination");
                }
                previousPage = name;

                void SaveFrame(System.Windows.Media.Imaging.BitmapSource frame, string phase)
                {
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(frame));
                    using var stream = File.Create(Path.Combine(evidence, $"route-{previousPage}-to-{name}-{phase}.png"));
                    encoder.Save(stream);
                }
            }
            foreach (var size in new[] { new Size(1920, 1080), new Size(2560, 1440) })
            foreach (var name in new[] { "Settings", "Customisation" })
            {
                window.ClientSize = size;
                await Task.Yield();
                sidebar.Controls.OfType<Button>().Single(button => button.Text == name).PerformClick();
                await transition.Completion.WaitAsync(TimeSpan.FromSeconds(3));
                var page = window.Controls.Find(name + "Page", true).Single();
                var layout = page.Controls.Cast<Control>().Single(control => control is PreferencePages or PreferenceViewport);
                var origin = shell.PointToClient(page.PointToScreen(Point.Empty));
                for (var direction = 0; direction < 2; direction++)
                {
                    var width = layout.Width;
                    var frames = new List<RectangleF>();
                    var sourceFrames = new List<IReadOnlyList<bool>>();
                    void RecordForm(object? sender, EventArgs args)
                    {
                        if (transition.Animating && transition.SidebarDockStripBounds is { } strips &&
                            strips.FirstOrDefault(strip => Math.Abs(strip.Top - origin.Y) < .5f) is { Width: > 0 } form)
                        {
                            frames.Add(form);
                            if (transition.SidebarDockStripSnapshotsBefore is { } sources) sourceFrames.Add(sources);
                        }
                    }
                    transition.FramePresented += RecordForm;
                    try
                    {
                        toggle.PerformClick();
                        await transition.Completion.WaitAsync(TimeSpan.FromSeconds(3));
                    }
                    finally { transition.FramePresented -= RecordForm; }
                    var delta = layout.Width - width;
                    Require(Math.Abs(delta) > 1, $"{name} did not use the space freed by the sidebar at {size}.");
                    Require(sourceFrames.Count >= 8 && sourceFrames.All(sources => sources.All(sourceBefore => sourceBefore)),
                        $"{name} text/content did not animate from its captured starting layout at {size}.");
                    if (UiMotion.Enabled)
                        Require(frames.Count >= 8 && Math.Abs(frames[^1].Width - frames[0].Width - delta) < 4 &&
                            frames.Zip(frames.Skip(1), (a, b) => Math.Sign(delta) * (b.Width - a.Width)).All(step => step >= -.1f),
                            $"{name} form did not progressively resize with the sidebar at {size}.");
                }
            }
            Console.WriteLine("PASS Home, Clips, Settings and Customisation sidebar motion at simulated 1080p and 1440p, and full-frame portrait interpolation.");
            return;
        }
        var selector = (ComboBox)window.Controls.Find("QuickQuality", true).Single();
        var qualityTile = (RecordingQualityTile)selector.Parent!;
        var rail = (Control)qualityTile.Controls.Find("RecordingPresetChoices", true).Single();
        var qhd = new Display(1, "QHD", 2560, 1440);
        var hd = new Display(2, "HD", 1920, 1080);
        RecorderWindow.UpdateQualityChoices(selector, [qhd]);
        await Task.Delay(450);
        var wideRail = rail.Width;
        var qhdButton = rail.Controls.Find("RecordingPresetHigh", false).Single();
        var qhdWidth = qhdButton.Width;
        RecorderWindow.UpdateQualityChoices(selector, [hd]);
        await Task.Delay(100);
        var shrinking = rail.Width;
        if (UiMotion.Enabled) Require(qhdButton.Parent == rail && qhdButton.Width > 0 && qhdButton.Width < qhdWidth,
            "1440p disappeared before its exit animation.");
        await Task.Delay(350);
        var narrowRail = rail.Width;
        Require(!qhdButton.Visible && !qhdButton.Enabled, "1440p stayed visible or interactive after exit.");
        Require(narrowRail < wideRail, $"Quality rail did not shrink: {wideRail}->{narrowRail}.");
        if (UiMotion.Enabled) Require(shrinking < wideRail && shrinking > narrowRail, $"Quality rail did not animate shrinking: {wideRail}->{shrinking}->{narrowRail}.");
        RecorderWindow.UpdateQualityChoices(selector, [qhd]);
        await Task.Delay(100);
        var growing = rail.Width;
        if (UiMotion.Enabled) Require(qhdButton.Parent == rail && qhdButton.Width > 0 && qhdButton.Width < qhdWidth,
            "1440p skipped its entry animation.");
        await Task.Delay(350);
        Require(rail.Width == wideRail && (!UiMotion.Enabled || growing > narrowRail && growing < wideRail),
            $"Quality rail did not animate growing: {narrowRail}->{growing}->{rail.Width}.");
        reports.Add($"Quality rail {wideRail}->{shrinking}->{narrowRail}->{growing}->{rail.Width} pixels.");
        var displaySelector = (ComboBox)typeof(RecorderWindow).GetField("_quickTarget", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        var estimate = window.Controls.Find("ReplaySizeEstimate", true).Single();
        var estimateField = (RecordingEstimate)estimate.Parent!;
        var estimateProgress = typeof(RecordingEstimate).GetField("_revolveProgress", BindingFlags.NonPublic | BindingFlags.Instance)!;
        displaySelector.Items.Add(qhd);
        var portrait = new Display(3, "Portrait", 1080, 1920) { RefreshRate = 60 };
        var bothDisplays = new RecordingScreenChoice("Two test displays", [qhd, portrait]);
        displaySelector.Items.Add(portrait);
        displaySelector.Items.Add(bothDisplays);
        foreach (var single in new[] { qhd, portrait })
        {
            displaySelector.SelectedItem = single;
            if (single == qhd) selector.SelectedItem = InstantReplay.Poc.Encoding.RecordingQuality.Qhd;
            await Task.Delay(350);
            Require(estimate.Text.Contains("1 display"), "Single display estimate is missing.");
            var estimateUpdates = 0;
            void CountUpdate(object? sender, EventArgs args) => estimateUpdates++;
            estimate.TextChanged += CountUpdate;
            foreach (var (choice, expected) in new (object, string)[] { (bothDisplays, "2 displays"), (single, "1 display") })
            {
                estimateUpdates = 0;
                displaySelector.SelectedItem = choice;
                Require(estimate.Text.Contains(expected) && estimateUpdates == 1, $"Expected one estimate update for {expected}.");
                if (single == qhd && ReferenceEquals(choice, bothDisplays))
                    Require(selector.SelectedItem is InstantReplay.Poc.Encoding.RecordingQuality.High,
                        "The portrait option must cap the mixed set at 1080p.");
                if (UiMotion.Enabled)
                    Require((double)estimateProgress.GetValue(estimateField)! < 1, "Display selection skipped its text animation.");
                await Task.Delay(350);
                Require((double)estimateProgress.GetValue(estimateField)! == 1, "Estimate animation did not settle.");
            }
            estimate.TextChanged -= CountUpdate;
            reports.Add($"Estimate revolved once per change between {single.Name} and a mixed portrait/landscape pair.");
        }
        File.WriteAllLines(Path.Combine(evidence,"home-sidebar-responsive.txt"),reports);
        foreach(var line in reports)Console.WriteLine(line);
        Console.WriteLine("PASS Home widget containment, zero hidden-scrollbar gutter, native-size sidebar reflow and both directions at 1920x1080 / 2560x1440.");
    }
    internal static async Task RunClipMotionAsync(RecorderWindow window, string evidence)
    {
        CheckCardAspectInterpolation();
        Directory.CreateDirectory(evidence);
        var sidebar = (NavigationSidebar)window.Controls.Find("Sidebar", true).Single();
        var toggle = (Button)window.Controls.Find("ToggleSidebar", true).Single();
        var transition = window.Controls.OfType<UiTransition>().Single();
        var shell = (Control)typeof(RecorderWindow).GetField("_shell", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        var dashboard = (DashboardView)typeof(RecorderWindow).GetField("_dashboard", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        var reports = new List<string>();
        window.WindowState = FormWindowState.Normal;
        window.TopMost = true;

        async Task VerifyTransitionAsync(ClipGallery gallery, string label, bool captureMid)
        {
            var startWidth = sidebar.Width;
            var expected = startWidth == UiScale.SidebarCollapsedWidth ? UiScale.SidebarExpandedWidth : UiScale.SidebarCollapsedWidth;
            var before = gallery.SidebarCards(shell);
            Require(before.Count > 0, $"{label}: no visible clips were available for the sidebar motion check.");
            var hoverCandidate = before.Values.OrderBy(card => card.PreviewBounds.Left)
                .ElementAt(label.EndsWith("-b", StringComparison.Ordinal) ? before.Count - 1 : 0);
            Cursor.Position = shell.PointToScreen(new Point(hoverCandidate.PreviewBounds.Left + hoverCandidate.PreviewBounds.Width / 2,
                hoverCandidate.PreviewBounds.Top + hoverCandidate.PreviewBounds.Height / 2));
            await Task.Delay(240);
            before = gallery.SidebarCards(shell);
            if (captureMid) Save($"{label}-hover.png");
            var screenBounds = shell.RectangleToScreen(shell.ClientRectangle);
            var earlyGeometry = new List<string>();
            var samples = 0; var cardsSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var layoutDiagnostics = new List<string>();
            var layoutStarted = Stopwatch.GetTimestamp();
            void RecordDashboardLayout(object? _, LayoutEventArgs __)
            {
                var reference = typeof(DashboardView).GetProperty("StudioReferenceWidth", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(dashboard);
                layoutDiagnostics.Add($"{Stopwatch.GetElapsedTime(layoutStarted).TotalMilliseconds:F1}ms dashboard={dashboard.ClientSize}/{dashboard.Size} vscroll={dashboard.VerticalScroll.Visible} reference={reference}");
            }
            var aspectDrift = 0d; var maxGap = 0d; var maxPaint = 0d; var firstPreviewJump = 0d; var firstSample = true; long firstFrameAt = 0, lastFrame = 0;
            void OnFrame(object? _, EventArgs __)
            {
                if (transition.Kind != NavigationMotion.Sidebar) return;
                if (!transition.Animating) return;
                var now = Stopwatch.GetTimestamp();
                if (firstFrameAt == 0) firstFrameAt = now;
                if (lastFrame != 0) maxGap = Math.Max(maxGap, Stopwatch.GetElapsedTime(lastFrame, now).TotalMilliseconds);
                lastFrame = now; samples++; maxPaint = Math.Max(maxPaint, transition.MaximumPaintMilliseconds);
                var age = Stopwatch.GetElapsedTime(firstFrameAt, now).TotalMilliseconds;
                foreach (var card in transition.SidebarClipCards ?? [])
                {
                    cardsSeen.Add(card.Key);
                    if (captureMid && age <= 100)
                        earlyGeometry.Add($"{age:F2},{card.Key},{card.Bounds.X},{card.Bounds.Y},{card.Bounds.Width},{card.Bounds.Height},{card.PreviewBounds.X},{card.PreviewBounds.Y},{card.PreviewBounds.Width},{card.PreviewBounds.Height},{card.PreviewSourceBounds.X:F2},{card.PreviewSourceBounds.Y:F2},{card.PreviewSourceBounds.Width:F2},{card.PreviewSourceBounds.Height:F2}");
                    if (firstSample && before.TryGetValue(card.Key, out var startFrame))
                        firstPreviewJump = Math.Max(firstPreviewJump, Math.Max(Math.Abs(startFrame.PreviewContentBounds.Width - card.PreviewContentBounds.Width),
                            Math.Abs(startFrame.PreviewContentBounds.Height - card.PreviewContentBounds.Height)));
                    if (card.PreviewContentBounds.Width <= 0 || card.PreviewContentBounds.Height <= 0 || card.PreviewSourceSize.IsEmpty) continue;
                    if (captureMid)
                        Require(card.DurationBounds.Width > 0 && card.UnreadBadgeBounds.Width > 0,
                            $"{label}: the duration or New overlay was missing during motion.");
                    if (card.UnreadBadgeBounds.Width > 0)
                        Require(Math.Abs(card.UnreadBadgeBounds.Right - (card.PreviewBounds.Right + card.UnreadBadgeBounds.Width * .25)) < 1.1 &&
                            Math.Abs(card.UnreadBadgeBounds.Top - (card.PreviewBounds.Top - card.UnreadBadgeBounds.Height * .5)) < 1.1,
                            $"{label}: New badge drifted from its preview during motion.");
                    var sourceRatio = card.PreviewSourceBounds.Width / card.PreviewSourceBounds.Height;
                    var targetRatio = card.PreviewContentBounds.Width / card.PreviewContentBounds.Height;
                    aspectDrift = Math.Max(aspectDrift, Math.Abs(sourceRatio - targetRatio));
                    if (label.StartsWith("home-", StringComparison.Ordinal))
                        Require(Math.Abs(targetRatio - 16d / 9d) < .015, $"{label}: Home preview no longer matches the Clips page 16:9 resize ratio ({targetRatio:F3}).");
                }
                firstSample = false;
            }
            transition.FramePresented += OnFrame;
            dashboard.Layout += RecordDashboardLayout;
            try
            {
                toggle.PerformClick();
                var completed = transition.Completion;
                if (captureMid)
                {
                    await Task.Delay(20);
                    if (transition.CaptureDestination() is { } destination)
                    {
                        foreach (var card in gallery.SidebarCards(shell).Values)
                        {
                            void RequireClearedPixel(int x, int y, string element)
                            {
                                if (x < 0 || y < 0 || x >= destination.PixelWidth || y >= destination.PixelHeight) return;
                                var pixel = new byte[4];
                                destination.CopyPixels(new System.Windows.Int32Rect(x, y, 1, 1), pixel, 4, 0);
                                var expected = WindowTheme.Background;
                                Require(Math.Abs(pixel[2] - expected.R) <= 1 && Math.Abs(pixel[1] - expected.G) <= 1 && Math.Abs(pixel[0] - expected.B) <= 1,
                                    $"{label}: sanitized destination retained a {element} pixel at {x},{y}.");
                            }
                            RequireClearedPixel(card.PreviewBounds.Right + 1, card.PreviewBounds.Top + card.PreviewBounds.Height / 2, "preview border");
                            if (card.UnreadBadgeBounds.Width > 0)
                                RequireClearedPixel((int)Math.Ceiling(card.UnreadBadgeBounds.Right + 1), (int)Math.Round(card.UnreadBadgeBounds.Top + card.UnreadBadgeBounds.Height / 2), "New badge trail");
                        }
                        await Task.Run(() =>
                        {
                            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(destination));
                            using var output = File.Create(Path.Combine(evidence, $"{label}-destination.png"));
                            encoder.Save(output);
                        });
                    }
                    async Task CapturePresentedFrameAsync(string suffix)
                    {
                        using var frame = await Task.Run(() =>
                        {
                            var image = new Bitmap(screenBounds.Width, screenBounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                            using var graphics = Graphics.FromImage(image);
                            graphics.CopyFromScreen(screenBounds.Location, Point.Empty, screenBounds.Size, CopyPixelOperation.SourceCopy);
                            return image;
                        });
                        frame.Save(Path.Combine(evidence, $"{label}-{suffix}.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                    await Task.Delay(55);
                    await CapturePresentedFrameAsync("screen-early");
                    await Task.Delay(95);
                    await CapturePresentedFrameAsync("screen-mid");
                    await Task.Delay(95);
                    await CapturePresentedFrameAsync("screen-late");
                }
                await completed.WaitAsync(TimeSpan.FromSeconds(5));
            }
            finally { transition.FramePresented -= OnFrame; dashboard.Layout -= RecordDashboardLayout; }
            if (captureMid)
            {
                Require(File.Exists(Path.Combine(evidence, $"{label}-screen-mid.png")), $"{label}: no on-screen frame was captured during the active animation.");
                File.WriteAllLines(Path.Combine(evidence, $"{label}-first-100ms.csv"),
                    ["timeMs,clip,x,y,width,height,previewX,previewY,previewWidth,previewHeight,sourceX,sourceY,sourceWidth,sourceHeight", .. earlyGeometry]);
            }
            Require(sidebar.Width == expected, $"{label}: sidebar did not settle at its target width.");
            var after = gallery.SidebarCards(shell);
            Require(before.Keys.Intersect(after.Keys, StringComparer.OrdinalIgnoreCase).Any(), $"{label}: the same clips were not retained after layout.");
            Require(samples >= 8 && cardsSeen.Count > 0, $"{label}: clip cards did not move through intermediate frames ({samples} samples).");
            Require(firstPreviewJump <= 3, $"{label}: preview jumped {firstPreviewJump:F1}px on its first animated frame.");
            if (captureMid) Require(earlyGeometry.Count >= 5, $"{label}: only {earlyGeometry.Count} animation frames were captured in the first 100 ms.");
            Require(aspectDrift < .01, $"{label}: preview source was stretched by {aspectDrift:F4} during motion.");
            var beforePreview = before.Values.First().PreviewBounds;
            var afterPreview = after.Values.First().PreviewBounds;
            reports.Add($"{label}: {startWidth}->{expected}, {samples} frames, {cardsSeen.Count} cards, first preview size jump {firstPreviewJump:F1}px ({beforePreview.Width}x{beforePreview.Height}->{afterPreview.Width}x{afterPreview.Height}), first-100ms samples {earlyGeometry.Count}, max frame gap {maxGap:F1} ms, max paint {maxPaint:F1} ms, aspect drift {aspectDrift:F4}.");
        }

        async Task SetSizeAsync(Size size)
        {
            window.WindowState = FormWindowState.Normal;
            var nonClient = new Size(window.Width - window.ClientSize.Width, window.Height - window.ClientSize.Height);
            var outer = new Size(Math.Max(size.Width + nonClient.Width, window.MinimumSize.Width), Math.Max(size.Height + nonClient.Height, window.MinimumSize.Height));
            window.Size = outer;
            typeof(RecorderWindow).GetMethod("LayoutShell", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, [false]);
            window.PerformLayout(); shell.PerformLayout(); Application.DoEvents(); await Task.Delay(180);
            reports.Add($"Requested client {size.Width}x{size.Height}; supported client after minimum-size enforcement {window.ClientSize.Width}x{window.ClientSize.Height}.");
        }
        async Task VerifyWindowResizeAsync(ClipGallery gallery, string page)
        {
            var samples = new List<string>();
            for (var step = 0; step <= 12; step++)
            {
                var size = new Size(1360 + step * 50, 900 + step * 15);
                window.ClientSize = size;
                typeof(RecorderWindow).GetMethod("LayoutShell", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, [false]);
                window.PerformLayout(); shell.PerformLayout(); dashboard.PerformLayout(); Application.DoEvents();
                await Task.Delay(24);
                var card = gallery.SidebarCards(shell).Values.First();
                var ratio = card.PreviewBounds.Width / (double)card.PreviewBounds.Height;
                Require(Math.Abs(ratio - 16d / 9d) < .015, $"{page}: preview changed aspect during window resize ({ratio:F3}).");
                samples.Add($"{step},{size.Width},{size.Height},{card.Bounds.Width},{card.Bounds.Height},{card.PreviewBounds.Width},{card.PreviewBounds.Height}");
            }
            File.WriteAllLines(Path.Combine(evidence, $"{page}-window-resize.csv"), ["step,clientWidth,clientHeight,cardWidth,cardHeight,previewWidth,previewHeight", .. samples]);
            reports.Add($"{page}: 13 window-resize samples, preview remained 16:9.");
        }
        void Save(string name)
        {
            using var image = new Bitmap(window.Width, window.Height);
            window.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
            image.Save(Path.Combine(evidence, name));
        }

        var homeGallery = dashboard.SavedClipsGallery;
        await homeGallery.PrepareVisibleThumbnailsAsync(true);
        await VerifyWindowResizeAsync(homeGallery, "home");
        foreach (var size in new[] { new Size(1060, 760), new Size(1360, 900), new Size(1920, 1080), new Size(2560, 1320) })
        {
            await SetSizeAsync(size);
            var actual = window.ClientSize;
            await VerifyTransitionAsync(homeGallery, $"home-{actual.Width}x{actual.Height}-a", captureMid: size.Width == 1920);
            await VerifyTransitionAsync(homeGallery, $"home-{actual.Width}x{actual.Height}-b", captureMid: size.Width == 1920);
            Save($"home-{actual.Width}x{actual.Height}.png");
        }

        sidebar.Controls.OfType<Button>().Single(button => button.Text == "Clips").PerformClick();
        await transition.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(180);
        var library = window.Gallery;
        await library.PrepareVisibleThumbnailsAsync(true);
        await VerifyWindowResizeAsync(library, "clips");
        foreach (var size in new[] { new Size(1060, 760), new Size(1360, 900), new Size(1920, 1080), new Size(2560, 1320) })
        {
            await SetSizeAsync(size);
            var actual = window.ClientSize;
            await VerifyTransitionAsync(library, $"clips-{actual.Width}x{actual.Height}-a", captureMid: size.Width == 1920);
            await VerifyTransitionAsync(library, $"clips-{actual.Width}x{actual.Height}-b", captureMid: size.Width == 1920);
            Save($"clips-{actual.Width}x{actual.Height}.png");
        }

        var display = Screen.PrimaryScreen;
        if (display is { Bounds.Width: >= 2560, Bounds.Height: >= 1440 })
        {
            window.WindowState = FormWindowState.Maximized;
            await Task.Delay(180);
            var workArea = display.WorkingArea;
            var visibleBounds = VisibleWindowBounds(window);
            Require(visibleBounds == workArea, $"Maximized window did not use the 2560x1440 display work area: visible frame={visibleBounds}, outer bounds={window.Bounds}, work area={workArea}.");
            await homeGallery.PrepareVisibleThumbnailsAsync(true);
            sidebar.Controls.OfType<Button>().Single(button => button.Text == "Home").PerformClick();
            await transition.Completion.WaitAsync(TimeSpan.FromSeconds(5));
            await VerifyTransitionAsync(homeGallery, "home-maximized-2560x1440-a", captureMid: true);
            await VerifyTransitionAsync(homeGallery, "home-maximized-2560x1440-b", captureMid: true);
            Save("home-maximized-2560x1440.png");
            sidebar.Controls.OfType<Button>().Single(button => button.Text == "Clips").PerformClick();
            await transition.Completion.WaitAsync(TimeSpan.FromSeconds(5));
            await library.PrepareVisibleThumbnailsAsync(true);
            await VerifyTransitionAsync(library, "clips-maximized-2560x1440-a", captureMid: true);
            await VerifyTransitionAsync(library, "clips-maximized-2560x1440-b", captureMid: true);
            Save("clips-maximized-2560x1440.png");
            reports.Add($"Physical maximized display: bounds {display.Bounds}, work area {workArea}, visible frame {visibleBounds}, client {window.ClientSize}, runtime DPI {window.DeviceDpi}.");
        }

        await SetSizeAsync(new Size(1920, 1080));
        var stableWidth = sidebar.Width;
        var previousAnimation = transition.AnimationId;
        toggle.PerformClick();
        async Task WaitForAnimationAsync(long afterId)
        {
            var until = Stopwatch.StartNew();
            while ((transition.AnimationId == afterId || !transition.Animating || transition.SidebarClipCards is null) && until.Elapsed < TimeSpan.FromSeconds(5))
                await Task.Delay(10);
            Require(transition.AnimationId != afterId && transition.Animating && transition.SidebarClipCards is { Count: > 0 }, "Rapid sidebar toggle did not start a card animation.");
        }
        await WaitForAnimationAsync(previousAnimation);
        await Task.Delay(70);
        var atReversal = transition.SidebarClipCards!.ToDictionary(card => card.Key, card => card.Bounds, StringComparer.OrdinalIgnoreCase);
        previousAnimation = transition.AnimationId;
        toggle.PerformClick();
        await WaitForAnimationAsync(previousAnimation);
        var afterReversal = transition.SidebarClipCards!.ToDictionary(card => card.Key, card => card.Bounds, StringComparer.OrdinalIgnoreCase);
        var shared = atReversal.Keys.Intersect(afterReversal.Keys, StringComparer.OrdinalIgnoreCase).ToArray();
        Require(shared.Length > 0 && shared.All(key => Math.Abs(atReversal[key].X - afterReversal[key].X) <= 8 && Math.Abs(atReversal[key].Width - afterReversal[key].Width) <= 8),
            "Rapid sidebar reversal snapped saved clip cards to a different size or position.");
        await transition.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        Require(sidebar.Width == stableWidth, "Rapid sidebar reversal did not return to its starting state.");
        reports.Add($"Rapid reversal returned to {stableWidth}px; {shared.Length} cards retargeted within 8px.");

        CheckCardAspectInterpolation();
        CheckPhysicalKnobs(window);
        File.WriteAllLines(Path.Combine(evidence, "sidebar-card-motion.txt"), reports);
        foreach (var line in reports) Console.WriteLine(line);
        Console.WriteLine("PASS Home and Clips card motion, aspect preservation, rapid reversal, and physical knob hover checks.");
    }
    // Unread clips whose thumbnail cannot be made keep a whole New badge while the sidebar moves.
    internal static async Task RunBadgeAsync(RecorderWindow window, string evidence)
    {
        var sidebar = (NavigationSidebar)window.Controls.Find("Sidebar", true).Single();
        var transition = window.Controls.OfType<UiTransition>().Single();
        sidebar.Controls.OfType<Button>().Single(button => button.Text == "Clips").PerformClick(); await Task.Delay(50); await transition.Completion; await Task.Delay(1500);
        var missing = window.Gallery.Clips.Where(clip => window.Gallery.CopySidebarPreview(clip.Path) is null).Select(clip => clip.Path).ToArray();
        Require(missing.Length > 0 && window.Gallery.Clips.All(clip => window.Gallery.IsUnread!(clip)), "The fixture needs unread clips without thumbnails.");
        string? error = null; var frames = 0;
        void Rendering(object? sender, EventArgs args)
        {
            if (transition.Kind != NavigationMotion.Sidebar || !transition.Animating || transition.SidebarClipCards is not { Count: > 0 } cards) return;
            frames++;
            if (cards.FirstOrDefault(card => card.UnreadBadgeBounds.Width <= 0) is { Key: { } key }) error = "No badge layer for " + Path.GetFileName(key) + ".";
            if (frames != 12 || transition.CaptureFrame() is not { } image) return;
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
            using var file = File.Create(Path.Combine(evidence, "badge-moving.png")); encoder.Save(file);
        }
        transition.FramePresented += Rendering;
        try { window.Controls.Find("ToggleSidebar", true).OfType<Button>().Single().PerformClick(); await Task.Delay(60); await transition.Completion.WaitAsync(TimeSpan.FromSeconds(5)); }
        finally { transition.FramePresented -= Rendering; }
        Require(frames > 12, $"Only {frames} sidebar frames were seen.");
        Console.WriteLine(error is null ? $"PASS every New badge keeps its own layer across {frames} frames; {missing.Length} clips have no thumbnail." : "");
        Require(error is null, error ?? "");
    }

    internal static async Task RunAsync(TrayApplicationContext context, RecorderWindow window, string evidence, bool strictPacing = true)
    {
        var sidebar = (NavigationSidebar)window.Controls.Find("Sidebar", true).Single();
        var toggle = (Button)window.Controls.Find("ToggleSidebar", true).Single();
        var status = (RecorderStatusBar)window.Controls.Find("RecorderStatusBar", true).Single();
        var transition = window.Controls.OfType<UiTransition>().Single();
        var root = (Control)typeof(RecorderWindow).GetField("_root", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        var shell = (Control)typeof(RecorderWindow).GetField("_shell", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        var dashboard = (DashboardView)typeof(RecorderWindow).GetField("_dashboard", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        var widgetColumn = (DashboardWidgetColumn)dashboard.Controls.Find("DashboardWidgetColumn", true).Single();
        var audioCard = (AudioDevicesCard)dashboard.Controls.Find("DashboardAudioDevices", true).Single();
        var reports = new List<string>();
        // Motion raises the priority for a moment, so read it at rest.
        for (var wait = 0; wait < 250 && (!transition.Completion.IsCompleted || UiFrameClock.Current.Interacting); wait++) await Task.Delay(20);
        Require(Thread.CurrentThread.Priority == ThreadPriority.Normal, "The raised priority was never restored.");
        var priority = Thread.CurrentThread.Priority;
        async Task Navigate(string page)
        {
            sidebar.Controls.OfType<Button>().Single(button => button.Text == page).PerformClick();
            await transition.Completion.WaitAsync(TimeSpan.FromSeconds(3));
        }
        async Task Slide()
        {
            var from = sidebar.Width; var expected = from == UiScale.SidebarCollapsedWidth ? UiScale.SidebarExpandedWidth : UiScale.SidebarCollapsedWidth;
            var edges = new List<double>(); var intervals = new List<double>(); var last = 0L;
            var arrows = new List<double>(); var angles = new List<double>();
            var requestedAt = Stopwatch.GetTimestamp(); double firstMotion = -1;
            string? error = null;
            void Rendering(object? sender, EventArgs args)
            {
                if (transition.Kind != NavigationMotion.Sidebar || !transition.Animating || transition.SidebarEdge is not { } edge) return;
                var now = Stopwatch.GetTimestamp(); if (last != 0) intervals.Add(Stopwatch.GetElapsedTime(last, now).TotalMilliseconds); last = now;
                if (firstMotion < 0) firstMotion = Stopwatch.GetElapsedTime(requestedAt, now).TotalMilliseconds;
                edges.Add(edge);
                if (transition.MovingContentBounds is not { } content || Math.Abs(content.Left - edge) > .2 || Math.Abs(content.Right - shell.ClientSize.Width) > .2)
                    error = $"Sidebar/content movement diverged or exposed an empty right edge: edge={edge:F2}, content={transition.MovingContentBounds}, shell={shell.ClientSize.Width}x{shell.ClientSize.Height}, client={window.ClientSize.Width}x{window.ClientSize.Height}.";
                if (transition.ToggleLeft is not { } arrow || transition.ToggleAngle is not { } angle)
                    error = "Sidebar toggle did not participate in the transition.";
                else { arrows.Add(arrow); angles.Add(angle); }
            }
            transition.FramePresented += Rendering;
            try { toggle.PerformClick(); await transition.Completion.WaitAsync(TimeSpan.FromSeconds(3)); }
            finally { transition.FramePresented -= Rendering; }
            Require(error is null, error ?? "");
            // The content sits in its own host, so compare both in the shell's coordinates.
            var rootBounds = shell.RectangleToClient(root.RectangleToScreen(new Rectangle(Point.Empty, root.Size)));
            Require(sidebar.Width == expected && rootBounds.Left == expected && rootBounds.Right == shell.ClientSize.Width, $"Sidebar/content did not settle at adjoining native bounds: {from}->{expected}, sidebar {sidebar.Width}, content {rootBounds.Left}-{rootBounds.Right} of {sidebar.Parent!.ClientSize.Width}, window {window.ClientSize}, collapsed {UiScale.SidebarCollapsedWidth}, expanded {UiScale.SidebarExpandedWidth}, cancel {transition.LastCancellationReason}.");
            // Other short motion, such as a hover, may still hold the raised priority. It must end.
            for (var wait = 0; wait < 50 && UiFrameClock.Current.Interacting; wait++) await Task.Delay(20);
            Require(!transition.CoversNativeVideo && !transition.Animating && transition.CoveredControlCount == 0 && Thread.CurrentThread.Priority == priority && sidebar.ClientRectangle.Contains(toggle.Bounds), $"Sidebar did not settle: {transition.Kind}, cover {transition.CoversNativeVideo}, animating {transition.Animating}, covered {transition.CoveredControlCount}, priority {Thread.CurrentThread.Priority} (was {priority}), toggle {toggle.Bounds} in {sidebar.ClientRectangle}, frames {edges.Count}.");
            if (_activeHomePage(window)) CheckHomeWidgetGeometry(window, dashboard, widgetColumn, audioCard);
            if (UiMotion.Enabled)
            {
                Require(edges.DistinctBy(value => Math.Round(value)).Count() >= (strictPacing ? 8 : 2), $"Sidebar skipped widths: {from}->{expected}, {edges.Count} samples ({string.Join(",", edges.Select(e => e.ToString("F1")))}); first motion {firstMotion:F1} ms, ready {transition.ReadyMilliseconds:F1} ms; cancel {transition.LastCancellationReason}.");
                Require(edges.Zip(edges.Skip(1), (a, b) => (expected-from) * (b-a)).All(delta => delta >= -.01), "Sidebar reversed/jittered during uninterrupted motion.");
                Require(edges.All(edge => edge >= Math.Min(from, expected)-.1 && edge <= Math.Max(from, expected)+.1), "Sidebar overshot its destination.");
                Require(arrows.Zip(arrows.Skip(1), (a,b) => expected > from ? b-a : a-b).All(delta => delta >= -.1) &&
                    angles.Zip(angles.Skip(1), (a,b) => expected == UiScale.SidebarCollapsedWidth ? b-a : a-b).All(delta => delta >= -.1),
                    "Sidebar toggle reversed or jittered during uninterrupted motion.");
                Require(Math.Abs(arrows.Last() - toggle.Left) < 1 && Math.Abs(angles.Last() - (expected == UiScale.SidebarCollapsedWidth ? 180 : 0)) < 1,
                    $"Sidebar toggle did not settle at its scaled destination: {from}->{expected}, arrow {arrows.Last():F2} of {toggle.Left}, angle {angles.Last():F2}, last edges {string.Join(",", edges.TakeLast(4).Select(e => e.ToString("F1")))}, {edges.Count} frames.");
                var sorted = intervals.Order().ToArray();
                Console.WriteLine($"Measured sidebar {from}->{expected} (in front: {ForegroundName()}): first motion {firstMotion:F1} ms, frames {edges.Count}, p95 {(sorted.Length == 0 ? 0 : sorted[(int)((sorted.Length-1)*.95)]):F1} ms, max {sorted.DefaultIfEmpty().Max():F1} ms, paint {transition.MaximumPaintMilliseconds:F1} ms.");
                if (strictPacing) Require(sorted.Length >= 8 && sorted.Max() < 50, "Sidebar animation stalled for over 50 ms or missed intermediate frames.");
                reports.Add($"{window.ClientSize}: sidebar {from}->{expected}, first motion {firstMotion:F1} ms, {edges.Count} samples; p95 {sorted[(int)((sorted.Length-1)*.95)]:F1} ms, maximum {sorted.Max():F1} ms; content edge/viewport synchronized.");
            }
        }
        async Task Inspector()
        {
            // The pane edge is moved by a spring in the real layout; the video takes the rest of the row.
            var workspace = (TimelineWorkspace)window.Controls.Find("TimelineWorkspace", true).Single(); var host = window.Editor.Parent!;
            var wasExpanded = window.InspectorExpanded; var from = host.Width; var widths = new List<int>(); var gaps = new List<double>(); long previous = 0;
            var requestedAt = Stopwatch.GetTimestamp(); double firstMotion = -1;
            var media = window.Preview.LoadedPath; var changed = window.Editor.HasChanges;
            // Frames, not size changes: the last pixels take several frames each.
            void Moved()
            {
                if (!workspace.PaneMoving) return;
                var now = Stopwatch.GetTimestamp(); if (previous != 0) gaps.Add(Stopwatch.GetElapsedTime(previous, now).TotalMilliseconds); previous = now; widths.Add((int)Math.Round(workspace.Stage is { Up: true } stage ? stage.Shown : host.Width));
                if (firstMotion < 0) firstMotion = Stopwatch.GetElapsedTime(requestedAt, now).TotalMilliseconds;
            }
            UiFrameClock.PassiveTick += Moved;
            try { window.ToggleInspector(); await window.InspectorMotion.WaitAsync(TimeSpan.FromSeconds(3)); }
            finally { UiFrameClock.PassiveTick -= Moved; }
            var to = host.Width;
            Require(window.InspectorExpanded != wasExpanded && !workspace.PaneMoving && to == (wasExpanded ? workspace.ClosedPaneWidth : workspace.OpenPaneWidth), $"Inspector did not settle: {from}->{to}.");
            Require(window.Preview.LoadedPath == media && window.Editor.HasChanges == changed, "Inspector slide changed the media or edits.");
            if (UiMotion.Enabled)
            {
                Require(widths.Distinct().Count() >= (strictPacing ? 8 : 2), "Inspector skipped its intermediate widths.");
                Require(widths.All(value => value >= Math.Min(from, to) - 1 && value <= Math.Max(from, to) + 1) && widths.Zip(widths.Skip(1), (first, second) => (to - from) * (second - first)).All(value => value >= 0), $"Inspector reversed or overshot {from}->{to}: {string.Join(",", widths)}.");
                if (strictPacing) Require(gaps.Count >= 8 && gaps.Max() < 50, $"Inspector slide {from}->{to} stalled for {gaps.DefaultIfEmpty().Max():F1} ms: {string.Join(" ", gaps.Select(gap => gap.ToString("F0")))}.");
                reports.Add($"Editor inspector {from}->{to}: first motion {firstMotion:F1} ms; {widths.Count} samples; maximum gap {gaps.DefaultIfEmpty().Max():F1} ms; media and edits preserved.");
            }
        }
        await Navigate("Home");
        foreach (var size in new[] { new Size(1060, 760), new Size(1560, 900), new Size(1920, 1080), new Size(2560, 1440) })
        {
            window.ClientSize = size; await Task.Delay(100);
            foreach (var page in new[] { "Home", "Clips", "Settings" })
            { await Navigate(page); await Slide(); await Slide(); }
        }
        await Navigate("Clips");
        window.WindowState = FormWindowState.Maximized; await Task.Delay(150); await Slide(); await Slide();
        window.WindowState = FormWindowState.Normal; await Task.Delay(150);
        var selected = window.Gallery.Clips.First(); window.OpenClip(selected); await window.PreviewLoad;
        for (var wait = 0; wait < 100 && window.Editor.Timeline.AnalyzingAudio; wait++) await Task.Delay(50);
        window.ToggleInspector(); await window.InspectorMotion; window.ToggleInspector(); await window.InspectorMotion; await Task.Delay(1000);
        await Inspector(); await Inspector();
        var initialInspector=window.InspectorExpanded;window.ToggleInspector();await Task.Delay(100);window.ToggleInspector();await window.InspectorMotion.WaitAsync(TimeSpan.FromSeconds(3));
        await transition.Completion.WaitAsync(TimeSpan.FromSeconds(3));
        for(var attempt=0;attempt<60&&(window.InspectorExpanded!=initialInspector||transition.CoversNativeVideo);attempt++)await Task.Delay(50);
        Require(window.InspectorExpanded==initialInspector&&!transition.CoversNativeVideo,"Rapid inspector reversal lost the latest request.");
        if(!window.InspectorExpanded){window.ToggleInspector();await window.InspectorMotion;}
        await UiPolishChecks.CheckEditorButtonsAsync(window);
        await Slide(); await Slide(); Require(window.EditorVisible && window.Preview.LoadedPath == selected.Path, "Sidebar transition lost the editor video.");
        window.Controls.Find("BackToLibrary", true).OfType<Button>().Single().PerformClick(); await transition.Completion;
        // Rapid reversals start from the current composited edge, not a stale width.
        var initial = sidebar.Width; toggle.PerformClick(); await Task.Delay(90); toggle.PerformClick();
        await transition.Completion.WaitAsync(TimeSpan.FromSeconds(3));
        Require(sidebar.Width == initial && !transition.CoversNativeVideo, "Rapid reversal lost the final sidebar request.");
        toggle.PerformClick(); await Task.Delay(80); window.ClientSize = new Size(1520, 860); await Task.Delay(80);
        Require(!transition.CoversNativeVideo && !transition.Animating, "Resize left a stale sidebar cover.");
        await Slide();
        toggle.PerformClick(); await Task.Delay(80); window.Hide(); await Task.Delay(80);
        Require(!transition.CoversNativeVideo, "Hidden app retained its sidebar cover.");
        window.Show(); await Task.Delay(120); await Slide();
        // Remap an isolated diagnostic context; never alter the installed app's binding.
        var until = DateTime.UtcNow.AddSeconds(5);
        while (!context.IsRecording && DateTime.UtcNow < until) await Task.Delay(50);
        var binding = new ReplayShortcut(0x77, 7);
        Require(await context.ChangeShortcutAsync(binding), "Diagnostic shortcut rebind failed.");
        Require(status.ShortcutName == binding.Name && status.ShortcutHint == $"{binding.Name} saves replay" &&
            status.AccessibleName!.Contains(status.ShortcutHint) && !status.AccessibleName.Contains("saves 30 seconds"), "Footer did not follow the remapped shortcut.");
        var duration = Descendants(window).OfType<ComboBox>().Single(box => box.AccessibleName == "Replay duration to save");
        duration.SelectedIndex = 2;
        Require(status.ShortcutHint == $"{binding.Name} saves replay", "Duration selection left a stale footer duration.");
        duration.SelectedIndex = 0;
        File.WriteAllLines(Path.Combine(evidence, "sidebar-pacing.txt"), reports);
        foreach (var report in reports) Console.WriteLine(report);
        if (!strictPacing) Console.WriteLine("NOTE live-game pacing is reported, not certified to the controlled-test 50 ms budget.");
        await CaptureSlideAsync(window, toggle, transition, evidence);
        PaintRefresh(evidence);
        Console.WriteLine("PASS sidebar/content sliding on Home, Clips, Settings and editor; monotonic synchronized geometry, rapid reversal, resize/hide cleanup, dynamic remapped footer and duration-neutral wording.");
    }
    private static bool _activeHomePage(RecorderWindow window) => window.DashboardVisible;
    private static void CheckHomeWidgetGeometry(RecorderWindow window, DashboardView dashboard, DashboardWidgetColumn column, AudioDevicesCard audio)
    {
        Require(column.Visible && audio.Visible && ReferenceEquals(audio.Parent, column.Content),
            $"Home's Audio widget left its right-hand column at {window.ClientSize}.");
        Require(audio.Left >= 0 && audio.Top >= 0 && audio.Right <= column.Content.ClientSize.Width && audio.Bottom <= column.Content.ClientSize.Height,
            $"Home's Audio card is outside its column at {window.ClientSize}: {audio.Bounds} in {column.Content.ClientSize}.");
        if (!column.HasOverflow)
            Require(column.ContentWidth == column.Width && audio.Right == column.ContentWidth,
                $"Home reserved an invisible scrollbar gutter at {window.ClientSize}: column={column.Width}px, content={column.ContentWidth}px, audio={audio.Width}px.");
        foreach (Control child in audio.Controls)
            if (child.Visible)
                Require(child.Left >= 0 && child.Top >= 0 && child.Right <= audio.ClientSize.Width && child.Bottom <= audio.ClientSize.Height,
                    $"Audio control {child.Name} is clipped at {window.ClientSize}: {child.Bounds} in {audio.ClientSize}.");
        var specs = dashboard.Controls.Find("DashboardSystemSpecs", true).OfType<SystemSpecsCard>().FirstOrDefault();
        if (specs is not null)
            foreach (Control child in specs.Controls)
                if (child.Visible)
                    Require(child.Left >= 0 && child.Top >= 0 && child.Right <= specs.ClientSize.Width && child.Bottom <= specs.ClientSize.Height,
                        $"Specs control {child.Name} is clipped at {window.ClientSize}: {child.Bounds} in {specs.ClientSize}.");
    }
    private static async Task CaptureSlideAsync(RecorderWindow window, Button toggle, UiTransition transition, string evidence)
    {
        toggle.PerformClick();
        var clock = Stopwatch.StartNew();
        while (!transition.Animating && clock.ElapsedMilliseconds < 1000) await Task.Delay(5);
        await Task.Delay(55);
        var frame = transition.CaptureFrame();
        if (frame is not null)
        {
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(frame));
            using var file = File.Create(Path.Combine(evidence, "sidebar-mid-slide.png")); encoder.Save(file);
        }
        await transition.Completion;
    }
    private static void PaintRefresh(string evidence)
    {
        using var image = new Bitmap(480, 160); using var g = Graphics.FromImage(image); g.Clear(WindowTheme.Background);
        foreach (var (x, size) in new[] { (20, 24), (90, 40), (180, 64), (300, 112) })
        {
            var state = g.Save(); var scale = size / 28f; g.TranslateTransform(x, (160-size)/2f); g.ScaleTransform(scale, scale);
            AppIcons.Draw(g, "\uE72C", new Rectangle(0, 0, 28, 28), WindowTheme.Text); g.Restore(state);
        }
        image.Save(Path.Combine(evidence, "refresh-icons.png"));
    }
    private static IEnumerable<Control> Descendants(Control parent) => parent.Controls.Cast<Control>().SelectMany(child => new[] { child }.Concat(Descendants(child)));
}
