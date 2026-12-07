using System.Reflection;
using System.Runtime.InteropServices;
using InstantReplay.Poc;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Tray;
using Windows.Graphics.Capture;

internal static class EdgeTabSmoke
{
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(nint window, out uint affinity);
    [DllImport("user32.dll")] private static extern uint GetGuiResources(nint process, uint flags);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool PostThreadMessage(uint thread, uint message, nuint id, nint data);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetStyle(nint window, int index);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    internal static Task RunAsync(string evidence,bool welcome=false)
    {
        evidence = Path.GetFullPath(evidence);
        if (Directory.Exists(evidence)) throw new IOException("Choose a new evidence directory.");
        Directory.CreateDirectory(evidence);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Exception? failure = null;
            var originalCursor = Cursor.Position;
            var fixtureCursor = originalCursor;
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var monitor = Screen.PrimaryScreen!.Bounds;
                using var marker = new Marker { Bounds = new Rectangle(monitor.Left + monitor.Width / 2 - 220, monitor.Top, 440, 130) };
                marker.Show();
                SetWindowPos(marker.Handle, new nint(-1), marker.Left, marker.Top, marker.Width, marker.Height, 0x0010 | 0x0040);
                // WGC includes the hardware pointer. Keep it outside the exclusion colour probe.
                fixtureCursor = new Point(monitor.Left + monitor.Width / 2, monitor.Top + 240);
                Cursor.Position = fixtureCursor;
                using var context = new TrayApplicationContext(evidence);
                var capturedDuringWelcome=false;
                if(welcome)
                {
                    context.ShowLaunchWindow();
                    var splash=(LaunchSplash?)typeof(TrayApplicationContext).GetField("_launchSplash",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(context);
                    if(splash is not{Visible:true})throw new InvalidDataException("Startup welcome did not appear.");
                    splash.FramePresented+=()=>capturedDuringWelcome|=context.IsRecording;
                }
                using var start = new System.Windows.Forms.Timer { Interval = 100 };
                var until = DateTime.UtcNow.AddSeconds(20);
                start.Tick += async (_, _) =>
                {
                    if (!context.IsRecording && DateTime.UtcNow < until) return;
                    start.Stop();
                    try
                    {
                        if (!context.IsRecording) throw new IOException("Recorder did not start.");
                        if(capturedDuringWelcome)throw new InvalidDataException("Capture initialization ran during the welcome animation.");
                        AssertWaveform(evidence);
                        AssertClipIcon(evidence);
                        var tab = (RecordingEdgeTab)typeof(TrayApplicationContext).GetField("_edgeTab", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(context)!;
                        var screen = Screen.AllScreens.Single(screen => screen.DeviceName == context.ActiveDisplay!.Name);
                        if (!tab.Visible || !tab.CaptureExcluded || !GetWindowDisplayAffinity(tab.Handle, out var affinity) || affinity != 0x11)
                            throw new InvalidDataException("Edge Tab is not visible and excluded from capture.");
                        if (GetForegroundWindow() == tab.Handle || (GetStyle(tab.Handle, -20).ToInt64() & 0x080800A0) != 0x080800A0)
                            throw new InvalidDataException("Edge Tab can activate, intercept input or enter the task switcher.");
                        if (tab.SurfaceOpacity != (SystemInformation.HighContrast ? 255 : 153))
                            throw new InvalidDataException("Edge Tab did not apply its translucent window surface.");
                        tab.Reveal(); await WaitUntil(() => !tab.Animating, "Expansion did not settle.");
                        AssertSymmetricSlant(tab);
                        AssertSmoothSurface(tab, 405, 81.6);
                        using (var expanded = tab.RenderFrame())
                        {
                            expanded.Save(Path.Combine(evidence, "expanded.png"));
                            AssertClearBackdrop(expanded, tab, evidence);
                            var warm = 0;
                            for (var y = 25 * tab.DeviceDpi / 96; y < 51 * tab.DeviceDpi / 96; y++)
                                for (var x = 16 * tab.DeviceDpi / 96; x < 42 * tab.DeviceDpi / 96; x++)
                                { var pixel = expanded.GetPixel(x, y); if (pixel.R > pixel.B + 20 && pixel.G > pixel.B + 10) warm++; }
                            if (warm != 0 || tab.AccessibleName!.Contains("30 seconds"))
                                throw new InvalidDataException("Startup status retained its mascot or duration number.");
                        }
                        await WaitUntil(() => !tab.Animating && !tab.DetailsPending, "Contraction did not settle.");
                        if (tab.Animating || tab.DetailsPending || tab.Top != screen.Bounds.Top || Math.Abs(tab.Left + tab.Width / 2 - (screen.Bounds.Left + screen.Bounds.Width / 2)) > 1)
                            throw new InvalidDataException("Edge Tab did not settle at the recorded monitor's top centre without layout/detail timers.");
                        if (WindowFromPoint(new Point(tab.Left + tab.Width / 2, tab.Top + tab.TabBounds.Height / 2)) == tab.Handle)
                            throw new InvalidDataException("Edge Tab intercepted the window hit test.");
                        AssertSmoothSurface(tab, 95, 28.8);
                        using (var compact = tab.RenderFrame()) compact.Save(Path.Combine(evidence, "compact.png"));
                        AssertSymmetricSlant(tab);
                        if (tab.Pulsing != UiMotion.Enabled) throw new InvalidDataException("Recording pulse does not respect reduced motion.");
                        if (UiMotion.Enabled)
                        {
                            var samples = new List<int>();
                            var glowPixels = new List<int>();
                            for (var sample = 0; sample < 6; sample++)
                            {
                                using var frame = new Bitmap(tab.Width, tab.Height); tab.DrawToBitmap(frame, tab.ClientRectangle);
                                var green = 0;
                                var glowing = 0;
                                for (var y = 3; y < frame.Height - 3; y++) for (var x = 3; x < frame.Width / 2; x++)
                                {
                                    var pixel = frame.GetPixel(x, y); green = Math.Max(green, pixel.G);
                                    if (pixel.G > pixel.R + 10 && pixel.G > pixel.B + 10) glowing++;
                                }
                                samples.Add(green); glowPixels.Add(glowing); await Task.Delay(230);
                            }
                            if (samples.Max() - samples.Min() < 12) throw new InvalidDataException("The green recording circle did not visibly pulse.");
                            if (glowPixels.Max() < 70 || glowPixels.Max() - glowPixels.Min() < 20)
                                throw new InvalidDataException("The pulse did not produce a visible changing halo beyond the green dot.");
                        }
                        var shortcut = new InstantReplay.Poc.Platform.ReplayShortcut(0x87, 7);
                        if (!await context.ChangeShortcutAsync(shortcut) || !tab.AccessibleName!.Contains(shortcut.Name))
                            throw new InvalidDataException("Edge Tab did not track the configured shortcut.");
                        var hotkeys = typeof(TrayApplicationContext).GetField("_hotkeys", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(context)!;
                        var hotkeyType = hotkeys.GetType();
                        var nativeThread = (uint)hotkeyType.GetField("_threadId", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(hotkeys)!;
                        var primaryId = (int)hotkeyType.GetField("_primaryId", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(hotkeys)!;
                        if (!PostThreadMessage(nativeThread, 0x0312, (nuint)primaryId, 0))
                            throw new IOException("Could not deliver the diagnostic shortcut event to its registered hotkey queue.");
                        await WaitUntil(() => tab.AccessibleName!.Contains("Clip saved"), "Shortcut did not save a recording.");
                        if (!tab.DetailsPending)
                            throw new InvalidDataException("Successful save did not briefly reveal Edge Tab confirmation.");
                        await ObserveMorph(tab, evidence);
                        AssertSmoothSurface(tab, 210.672, 45.22);
                        using (var frame = tab.RenderFrame())
                        using (var notice = frame.Clone(tab.TabBounds, frame.PixelFormat))
                            notice.Save(Path.Combine(evidence, "save-notice.png"));
                        AssertContinuousContent(tab, evidence);
                        var saved = Directory.GetFiles(context.ClipsDirectory, "*.mp4").Single();
                        var thumbnail = ClipMediaAnalysis.Thumbnail(saved, CancellationToken.None);
                        using (var image = new Bitmap(thumbnail.Width, thumbnail.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
                        {
                            var bits = image.LockBits(new Rectangle(0, 0, image.Width, image.Height), System.Drawing.Imaging.ImageLockMode.WriteOnly, image.PixelFormat);
                            try { for (var row = 0; row < image.Height; row++) Marshal.Copy(thumbnail.Bgra, row * image.Width * 4, bits.Scan0 + row * bits.Stride, image.Width * 4); }
                            finally { image.UnlockBits(bits); }
                            image.Save(Path.Combine(evidence, "captured-thumbnail.png"));
                        }
                        Console.WriteLine($"Capture exclusion marker: {marker.Bounds}; monitor {screen.Bounds}; marker hit: {WindowFromPoint(new Point(tab.Left + tab.Width / 2, tab.Top + tab.Height / 2)) == marker.Handle}.");
                        var offset = ((int)(12.0 / screen.Bounds.Height * thumbnail.Height) * thumbnail.Width + thumbnail.Width / 2) * 4;
                        if (thumbnail.Bgra[offset] < 140 || thumbnail.Bgra[offset + 1] > 110 || thumbnail.Bgra[offset + 2] < 170)
                            throw new InvalidDataException($"Saved video did not expose the coloured desktop under the excluded tab: BGR {thumbnail.Bgra[offset]}, {thumbnail.Bgra[offset + 1]}, {thumbnail.Bgra[offset + 2]}.");
                        var present = typeof(RecordingEdgeTab).GetMethod("Present", BindingFlags.Instance | BindingFlags.NonPublic)!;
                        var surface = typeof(RecordingEdgeTab).GetField("_surfaceBitmap", BindingFlags.Instance | BindingFlags.NonPublic)!;
                        var surfaceHandle = (nint)surface.GetValue(tab)!;
                        using var process = System.Diagnostics.Process.GetCurrentProcess();
                        var before = GetGuiResources(process.Handle, 0);
                        var renderClock = System.Diagnostics.Stopwatch.StartNew();
                        for (var frame = 0; frame < 100; frame++) present.Invoke(tab, null);
                        renderClock.Stop();
                        if (!tab.CaptureExcluded || GetGuiResources(process.Handle, 0) > before + 2 ||
                            surfaceHandle == 0 || (nint)surface.GetValue(tab)! != surfaceHandle)
                            throw new InvalidDataException("Layered presentation failed or leaked GDI resources.");
                        Console.WriteLine($"Persistent native surface: 100 frames, {renderClock.Elapsed.TotalMilliseconds / 100:F2} ms mean; same bitmap handle.");
                        Console.WriteLine("PASS shortcut queue to saved MP4/confirmation, continuous morph/fades without HWND resizing or midpoint jump, symmetric antialiased slants, retained size/opacity, pulse, capture exclusion, focus/input transparency, placement and 100 native presents without GDI leaks");
                        var animate = typeof(RecordingEdgeTab).GetMethod("AnimateTo", BindingFlags.Instance | BindingFlags.NonPublic)!;
                        tab.Reveal(); await WaitUntil(() => !tab.Animating, "Status details did not settle.");
                        var details = tab.TabBounds;
                        tab.Reveal(saved: true);
                        if (tab.TabBounds != details) throw new InvalidDataException("Switching from status details to saved notice jumped the shape.");
                        await ObserveMorph(tab, evidence, expanding: false);
                        AssertSmoothSurface(tab, 210.672, 45.22);
                        animate.Invoke(tab, [0d]); await ObserveMorph(tab, evidence, expanding: false);
                        tab.Reveal(saved: true); await Task.Delay(120);
                        animate.Invoke(tab, [0d]); await Task.Delay(100);
                        var interrupted = tab.TabBounds;
                        tab.Reveal(saved: true);
                        if (tab.TabBounds != interrupted) throw new InvalidDataException("Retargeting jumped the current shape.");
                        if (!await context.SetRecordingAsync(false) || tab.Visible || tab.Animating || tab.DetailsPending || tab.Pulsing ||
                            (nint)surface.GetValue(tab)! != 0)
                            throw new InvalidDataException("Recording off retained the Edge Tab or its timers.");
                        if (!await context.SetRecordingAsync(true) || !tab.Visible || tab.Pulsing != UiMotion.Enabled)
                            throw new InvalidDataException("Recording restart did not restore Edge Tab.");
                        var unavailable = (Action<Exception>)typeof(RecordingEdgeTab).GetField("Unavailable", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tab)!;
                        unavailable(new IOException("Injected indicator failure"));
                        var session = (RollingSession)typeof(TrayApplicationContext).GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(context)!;
                        var capture = typeof(RollingSession).GetField("_capture", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session)!;
                        var native = (GraphicsCaptureSession)capture.GetType().GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(capture)!;
                        if (tab.Visible || tab.Pulsing || !context.IsRecording || !native.IsBorderRequired)
                            throw new InvalidDataException("Indicator failure did not restore the Windows border while recording continued.");
                        Console.WriteLine("PASS recording off/restart, indicator-failure border fallback, saved replay and cleanup");
                    }
                    catch (Exception error) { failure = error; }
                    finally { await context.ExitAsync(); }
                };
                start.Start(); Application.Run(context);
            }
            catch (Exception error) { failure = error; }
            finally
            {
                if (Cursor.Position == fixtureCursor) Cursor.Position = originalCursor;
                System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown();
            }
            if (failure is null) finished.TrySetResult(); else finished.TrySetException(failure);
        }) { IsBackground = true, Name = "Edge Tab verification" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return finished.Task;
    }
    private static void AssertSymmetricSlant(RecordingEdgeTab tab)
    {
        var bounds = tab.TabBounds;
        using var path = (System.Drawing.Drawing2D.GraphicsPath)typeof(RecordingEdgeTab).GetMethod("Shape", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(tab, [0f])!;
        var insets = new List<int>();
        foreach (var y in new[] { 2, bounds.Height / 4, bounds.Height / 2, 3 * bounds.Height / 4, bounds.Height - 2 })
        {
            var left = 0; var right = tab.Width - 1;
            while (left < tab.Width && !path.IsVisible(left + .5f, y + .5f)) left++;
            while (right >= 0 && !path.IsVisible(right + .5f, y + .5f)) right--;
            if (Math.Abs(left - (tab.Width - 1 - right)) > 1)
                throw new InvalidDataException("The two tab sides/corners are not mirrored.");
            insets.Add(left);
        }
        if (insets[2] <= insets[0]) throw new InvalidDataException("Edge Tab sides are not slanted.");
    }
    private static void AssertSmoothSurface(RecordingEdgeTab tab, double logicalWidth, double logicalHeight)
    {
        var bounds = tab.TabBounds;
        if (bounds.Width != (int)Math.Round(logicalWidth * tab.DeviceDpi / 96.0) ||
            bounds.Height != (int)Math.Round(logicalHeight * tab.DeviceDpi / 96.0) || tab.Region is not null)
            throw new InvalidDataException("Edge Tab size is wrong or a binary window Region still clips its edges.");
        using var frame = tab.RenderFrame();
        var softLeft = 0; var softRight = 0;
        var edgeWidth = (int)Math.Ceiling(bounds.Height * .18 + 6 * tab.DeviceDpi / 96.0) + 2;
        for (var y = 1; y < bounds.Height; y++) for (var x = bounds.Left; x < bounds.Right; x++)
        {
            var alpha = frame.GetPixel(x, y).A;
            if (alpha > 0 && alpha < tab.SurfaceOpacity)
            { if (x < bounds.Left + edgeWidth) softLeft++; else if (x >= bounds.Right - edgeWidth) softRight++; }
        }
        if (softLeft < bounds.Height / 2 || softRight < bounds.Height / 2 || frame.GetPixel(bounds.Left, bounds.Bottom - 1).A != 0 ||
            frame.GetPixel(frame.Width / 2, bounds.Height - 4).A != tab.SurfaceOpacity)
            throw new InvalidDataException("Both silhouette edges need fractional coverage, transparent outer corners and the intended interior opacity.");
    }
    private static async Task WaitUntil(Func<bool> ready, string failure)
    {
        var until = DateTime.UtcNow.AddSeconds(8);
        while (!ready()) { if (DateTime.UtcNow >= until) throw new TimeoutException(failure); await Task.Delay(15); }
    }
    private static async Task ObserveMorph(RecordingEdgeTab tab, string evidence, bool expanding = true)
    {
        var native = tab.Bounds;
        var rows = new List<string> { "milliseconds,width,height" };
        var widths = new HashSet<int>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var previous = tab.TabBounds.Width;
        while (tab.Animating)
        {
            var bounds = tab.TabBounds;
            if (tab.Bounds != native || (expanding ? bounds.Width < previous : bounds.Width > previous))
                throw new InvalidDataException("Save morph resized the HWND or reversed direction.");
            widths.Add(bounds.Width); previous = bounds.Width;
            rows.Add($"{clock.Elapsed.TotalMilliseconds:F2},{bounds.Width},{bounds.Height}");
            await Task.Delay(15);
        }
        File.WriteAllLines(Path.Combine(evidence, expanding ? "save-motion.csv" : "contract-motion.csv"), rows);
        if (UiMotion.Enabled && widths.Count < 6) throw new InvalidDataException("Save morph did not produce enough intermediate frames.");
    }
    private static void AssertContinuousContent(RecordingEdgeTab tab, string evidence)
    {
        var expansion = typeof(RecordingEdgeTab).GetField("_expansion", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var size = typeof(RecordingEdgeTab).GetField("_visualSize", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var dot = typeof(RecordingEdgeTab).GetMethod("DotBounds", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var original = (double)expansion.GetValue(tab)!;
        var originalSize = (SizeF)size.GetValue(tab)!;
        try
        {
            expansion.SetValue(tab, .549); var before = (RectangleF)dot.Invoke(tab, null)!;
            expansion.SetValue(tab, .551); var after = (RectangleF)dot.Invoke(tab, null)!;
            if (Math.Abs(before.X - after.X) > 2 || Math.Abs(before.Y - after.Y) > 2)
                throw new InvalidDataException("The recording dot still jumps at the old layout threshold.");
            size.SetValue(tab, new SizeF(140.1f, 35.1f));
            using var firstShape = (System.Drawing.Drawing2D.GraphicsPath)typeof(RecordingEdgeTab).GetMethod("Shape", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(tab, [0f])!;
            size.SetValue(tab, new SizeF(140.2f, 35.2f));
            using var secondShape = (System.Drawing.Drawing2D.GraphicsPath)typeof(RecordingEdgeTab).GetMethod("Shape", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(tab, [0f])!;
            var delta = secondShape.GetBounds().Width - firstShape.GetBounds().Width;
            if (delta <= 0 || delta >= 1) throw new InvalidDataException("Subpixel shape changes were rounded away.");
            using var strip = new Bitmap(tab.Width, tab.Height * 6);
            using var graphics = Graphics.FromImage(strip);
            graphics.Clear(Color.FromArgb(28, 45, 64));
            for (var index = 0; index < 6; index++)
            {
                expansion.SetValue(tab, index / 5d);
                size.SetValue(tab, new SizeF(95 + 115.672f * index / 5f, 28.8f + 16.42f * index / 5f));
                using var frame = tab.RenderFrame(); graphics.DrawImageUnscaled(frame, 0, index * tab.Height);
            }
            strip.Save(Path.Combine(evidence, "motion-strip.png"));
        }
        finally { expansion.SetValue(tab, original); size.SetValue(tab, originalSize); }
    }
    private static void AssertWaveform(string evidence)
    {
        var level = 0f;
        using var wave = new RecordingEdgeTab(() => level) { ClientSize = new Size(405, 82) };
        var type = typeof(RecordingEdgeTab);
        var sample = type.GetMethod("SampleAudio", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var at = type.GetField("_waveAt", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var history = (float[])type.GetField("_wave", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(wave)!;
        void Step() { at.SetValue(wave, 0L); sample.Invoke(wave, null); }
        for (var index = 0; index < 12; index++) Step();
        if (history.Any(value => value != 0)) throw new InvalidDataException("Silent audio produced a fake animated wave.");
        using (var silence = wave.RenderFrame()) silence.Save(Path.Combine(evidence, "wave-silent.png"));
        level = .64f;
        for (var index = 0; index < 12; index++) Step();
        if (history.Max() < .7f || history.Any(value => !float.IsFinite(value))) throw new InvalidDataException("Waveform did not follow real signal levels.");
        using (var active = wave.RenderFrame()) active.Save(Path.Combine(evidence, "wave-active.png"));
        level = 0;
        for (var index = 0; index < 35; index++) Step();
        if (history.Max() > .01f) throw new InvalidDataException("Waveform did not settle back to silence.");
        level = float.NaN; Step();
        if (history.Any(value => !float.IsFinite(value))) throw new InvalidDataException("Invalid level corrupted waveform geometry.");
        Console.WriteLine("PASS audio waveform follows levels, stays flat in silence, decays smoothly and rejects invalid levels");
    }
    private static void AssertClipIcon(string evidence)
    {
        foreach (var selected in new[] { false, true })
        {
            using var bitmap = new Bitmap(64, 64, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(bitmap))
                AppIcons.Draw(graphics, AppIcons.ClipsVideo, new Rectangle(0, 0, 64, 64), selected ? WindowTheme.AccentSelected : WindowTheme.Secondary);
            var visible = 0;
            for (var y = 0; y < 64; y++) for (var x = 0; x < 64; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                if (pixel.A < 32) continue;
                visible++;
                if (pixel.R > 245 && pixel.G > 245 && pixel.B > 245) throw new InvalidDataException("Clips icon retained white background pixels.");
            }
            var expected = selected ? WindowTheme.AccentSelected : WindowTheme.Secondary;
            var play = bitmap.GetPixel(32, 32);
            if (visible < 80 || bitmap.GetPixel(0, 0).A != 0 || bitmap.GetPixel(25, 32).A != 0 || bitmap.GetPixel(32, 32).A < 200 ||
                Math.Abs(play.R - expected.R) > 4 || Math.Abs(play.G - expected.G) > 4 || Math.Abs(play.B - expected.B) > 4)
                throw new InvalidDataException("Clips icon is missing its frame/play shape, transparency, or active/inactive colours.");
            bitmap.Save(Path.Combine(evidence, selected ? "clips-icon-selected.png" : "clips-icon-inactive.png"));
        }
        Console.WriteLine("PASS reference Clips icon: play-in-frame shape, transparent exterior and theme-correct active/inactive colours");
    }
    private static void AssertClearBackdrop(Bitmap frame, RecordingEdgeTab tab, string evidence)
    {
        var backdrop = frame.GetPixel(frame.Width / 2, frame.Height / 2);
        if (Math.Abs(backdrop.R - backdrop.G) > 1 || Math.Abs(backdrop.G - backdrop.B) > 1 || backdrop.R > 10)
            throw new InvalidDataException("Backdrop has a grey/coloured wash instead of a neutral near-black tint.");
        var readable = 0;
        var contentOffset = (tab.Height - (int)Math.Round(68 * tab.DeviceDpi / 96.0)) / 2;
        for (var y = contentOffset + 9 * tab.DeviceDpi / 96; y < contentOffset + 34 * tab.DeviceDpi / 96; y++)
            for (var x = 54 * tab.DeviceDpi / 96; x < 130 * tab.DeviceDpi / 96; x++)
                if (frame.GetPixel(x, y).A > 220) readable++;
        if (readable < 40) throw new InvalidDataException("Text faded with the background or lost alpha during rendering.");
        foreach (var light in new[] { false, true })
        {
            using var composite = new Bitmap(frame.Width, frame.Height);
            using (var graphics = Graphics.FromImage(composite))
            {
                var color = light ? Color.FromArgb(220, 225, 235) : Color.FromArgb(28, 45, 64);
                graphics.Clear(color); graphics.DrawImageUnscaled(frame, Point.Empty);
                if (!SystemInformation.HighContrast)
                {
                    var shown = composite.GetPixel(frame.Width / 2, frame.Height / 2);
                    var expected = color.B * .4 + 8 * .6;
                    if (Math.Abs(shown.B - expected) > 2) throw new InvalidDataException("The backdrop did not apply the intended 60% tint.");
                }
            }
            composite.Save(Path.Combine(evidence, light ? "on-light.png" : "on-dark.png"));
        }
    }
    private sealed class Marker : Form
    {
        internal Marker() { FormBorderStyle = FormBorderStyle.None; BackColor = Color.Magenta; TopMost = true; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; }
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams { get { var value = base.CreateParams; value.ExStyle |= 0x08000080; return value; } }
    }
}
