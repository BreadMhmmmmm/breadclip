using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Runtime.InteropServices;
using InstantReplay.Tray;

internal static class UiResponsivenessProfile
{
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, int message, nint wparam, nint lparam);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out NativeBounds bounds);
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeBounds { internal int Left, Top, Right, Bottom; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern uint DragQueryFile(nint drop, uint index, System.Text.StringBuilder? path, int length);
    [DllImport("ole32.dll")] private static extern void ReleaseStgMedium(ref System.Runtime.InteropServices.ComTypes.STGMEDIUM data);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    // Own window stays on the secondary display without taking game focus.
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowStyle(nint handle, int index, nint value);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowStyle(nint handle, int index);
    private sealed class Host : Form { protected override bool ShowWithoutActivation => true; }
    internal static Task RunAsync(string source, string evidence)
    {
        evidence = Path.GetFullPath(evidence);
        if (Directory.Exists(evidence)) throw new IOException("Choose a new evidence directory.");
        var clipRoute = Environment.GetEnvironmentVariable("BREADCLIP_PROFILE_CLIP_ROUTE") == "1";
        var preferences = Environment.GetEnvironmentVariable("BREADCLIP_PROFILE_PREFERENCES") == "1";
        var libraryMotion = Environment.GetEnvironmentVariable("BREADCLIP_PROFILE_LIBRARY_MOTION") == "1";
        var savedClips = Environment.GetEnvironmentVariable("BREADCLIP_PROFILE_SAVED_CLIPS") == "1";
        var folder = Directory.CreateDirectory(Path.Combine(evidence, "Clips")).FullName;
        var onboarding = Environment.GetEnvironmentVariable("BREADCLIP_CAPTURE_ONBOARDING") == "1";
        var requestedCount = Environment.GetEnvironmentVariable("BREADCLIP_PROFILE_CLIP_COUNT");
        var clipCount = clipRoute ? 6 : libraryMotion ? 30 : savedClips ? 9 : 96;
        if (requestedCount is not null && (!int.TryParse(requestedCount, out clipCount) || clipCount is < 30 or > 5000))
            throw new ArgumentOutOfRangeException(nameof(requestedCount), "Use a fixture clip count between 30 and 5000.");
        var originals = Directory.EnumerateFiles(source, "*.mp4").Take(6).ToArray();
        if (originals.Length == 0) throw new InvalidDataException("Supply synthetic test clips.");
        if (onboarding)
            foreach (var clip in originals) File.Copy(clip, Path.Combine(folder, Path.GetFileName(clip)));
        else
            for (var i = 0; i < clipCount; i++)
                File.Copy(originals[i % originals.Length], Path.Combine(folder, $"Replay-{i:D3}.mp4"));
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Exception? failure = null;
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles();
                var foreground = GetForegroundWindow(); GetWindowThreadProcessId(foreground, out var foregroundPid);
                using var foregroundProcess = Process.GetProcessById((int)foregroundPid);
                using var host = new Host { Text = "Bread Clip responsiveness check", TopMost = true, StartPosition = FormStartPosition.Manual };
                var secondary = Screen.AllScreens.FirstOrDefault(screen => !screen.Primary);
                if ((savedClips || libraryMotion || clipRoute) && secondary is null) throw new InvalidOperationException("The Saved Clips profile needs a secondary display.");
                var area = (secondary ?? Screen.PrimaryScreen!).WorkingArea;
                var previewY = (libraryMotion || Environment.GetEnvironmentVariable("BREADCLIP_PROFILE_REPLAY_SURFACE") == "1") && area.Height >= 1100
                    ? area.Y + 380 : area.Y + 20;
                host.Bounds = new Rectangle(preferences && secondary is null ? SystemInformation.VirtualScreen.Right + 64 : area.X + 20, previewY, Math.Min(1000, area.Width - 40), Math.Min(savedClips || preferences ? 540 : 780, area.Height - 40));
                using var hover = new ClipHoverPreview((_, error) => throw error);
                var gallery = new ClipGallery((_, error) => throw error, hover, new ClipThumbnailCache(Path.Combine(evidence, "Thumbnails")), compact: savedClips) { FlatDashboard = savedClips };
                host.Controls.Add(gallery);
                if (savedClips) gallery.AddFooterAction(() => { });
                gallery.SetClips(new ClipLibrary(folder).Read());
                host.Shown += async (_, _) =>
                {
                    try
                    {
                        if (savedClips && Screen.FromHandle(host.Handle).Primary)
                            throw new InvalidOperationException("The Saved Clips fixture is on the primary display.");
                        if (Environment.GetEnvironmentVariable("BREADCLIP_PROFILE_COMPRESSION_CHOICES") is { Length: > 0 } input)
                        {
                            await CheckCompressionChoicesAsync(host, input, evidence);
                            return;
                        }
                        if (onboarding)
                        {
                            await CaptureOnboardingScreensAsync(host, evidence);
                            return;
                        }
                        if (clipRoute)
                        {
                            await CheckClipRouteAsync(host, evidence);
                            if (GetForegroundWindow() != foreground) throw new InvalidDataException("The fixture changed foreground focus.");
                            return;
                        }
                        await gallery.PrepareVisibleThumbnailsAsync(); await Task.Delay(350);
                        if (libraryMotion)
                        {
                            if (Environment.GetEnvironmentVariable("BREADCLIP_PROFILE_NATIVE_LIST") == "1")
                            {
                                await CheckNativeListAsync(host, evidence);
                                return;
                            }
                            await CheckLibraryMotionAsync(gallery, evidence);
                            if (Environment.GetEnvironmentVariable("BREADCLIP_PROFILE_DURATION_WIDTH") == "1")
                                await CheckDurationWidthAsync(host, evidence);
                            await gallery.CancelAndWaitAsync();
                            return;
                        }
                        using (var warmup = new UiMotion()) { warmup.Start(100, _ => { }); await Task.Delay(250); }
                        var clock = Stopwatch.StartNew(); var ticks = new List<double>(); var previous = clock.Elapsed.TotalMilliseconds;
                        using var timer = new System.Windows.Forms.Timer { Interval = 15 };
                        timer.Tick += (_, _) => { var now = clock.Elapsed.TotalMilliseconds; ticks.Add(now - previous); previous = now; }; timer.Start();
                        var motionFrames = new List<double>(); var positions = new List<int>();
                        using var motion = new UiMotion(); using var scroll = new ScrollMotion(position => positions.Add(position));
                        motion.Start(3000, _ => motionFrames.Add(clock.Elapsed.TotalMilliseconds));
                        scroll.Move(0, 2000, 6000);
                        await Task.Delay(900);
                        var wheel = typeof(ClipGallery).GetMethod("OnMouseWheel", BindingFlags.Instance | BindingFlags.NonPublic)!;
                        var galleryFrames = new List<double>();
                        var lastOffset = gallery.AutoScrollPosition.Y;
                        void DrawFrame(object? _, PaintEventArgs args)
                        {
                            var offset = gallery.AutoScrollPosition.Y;
                            if (offset == lastOffset) return;
                            lastOffset = offset;
                            galleryFrames.Add(clock.Elapsed.TotalMilliseconds);
                        }
                        gallery.Paint += DrawFrame;
                        for (var i = 0; i < 28; i++)
                        { wheel.Invoke(gallery, [new HandledMouseEventArgs(MouseButtons.None, 0, 20, 20, savedClips && (i / 2) % 2 == 1 ? 120 : -120)]); await Task.Delay(65); }
                        await Task.Delay(520);
                        gallery.Paint -= DrawFrame;
                        timer.Stop();
                        if (savedClips)
                        {
                            if (galleryFrames.Count < 20) throw new InvalidDataException("Saved Clips did not scroll.");
                            gallery.ScrollTo(85);
                            await Task.Delay(100);
                            using var image = new Bitmap(gallery.Width, gallery.Height);
                            gallery.DrawToBitmap(image, gallery.ClientRectangle);
                            image.Save(Path.Combine(evidence, "saved-clips-edge.png"));
                            var action = gallery.Controls.Find("ShowAllSavedClipsFooter", false).Single();
                            gallery.ScrollTo(0);
                            if (action.Visible) throw new InvalidDataException("Saved Clips footer shows before scrolling.");
                            gallery.ScrollTo(int.MaxValue);
                            if (!action.Visible || action.Top < 0 || action.Bottom > gallery.Height)
                                throw new InvalidDataException("Saved Clips footer is inaccessible at bottom.");
                            await Task.Delay(120);
                            using var footerImage = new Bitmap(gallery.Width, gallery.Height);
                            gallery.DrawToBitmap(footerImage, gallery.ClientRectangle);
                            footerImage.Save(Path.Combine(evidence, "saved-clips-footer.png"));
                        }
                        var intervals = motionFrames.Zip(motionFrames.Skip(1), (a, b) => b - a).ToArray();
                        static object Timing(IEnumerable<double> values)
                        { var sorted = values.Order().ToArray(); return new { count = sorted.Length, p95Ms = sorted.Length == 0 ? 0 : sorted[(int)((sorted.Length - 1) * .95)], p99Ms = sorted.Length == 0 ? 0 : sorted[(int)((sorted.Length - 1) * .99)], maxMs = sorted.DefaultIfEmpty().Max() }; }
                        var report = JsonSerializer.Serialize(new
                        {
                            nativeOnlyWindow = true, secondaryDisplay = !Screen.FromHandle(host.Handle).Primary, foregroundPreserved = GetForegroundWindow() == foreground, foregroundProcess = foregroundProcess.ProcessName,
                            animation = Timing(intervals), scrollingCallbacks = positions.Count, scrollEnd = positions.LastOrDefault(),
                            scrollCompleted = !scroll.Running, uiDispatch = Timing(ticks), galleryScroll = gallery.AutoScrollPosition.Y,
                            scrollFrameIntervals = Timing(galleryFrames.Zip(galleryFrames.Skip(1), (a, b) => b - a)),
                            scrollPaintUpdates = galleryFrames.Count,
                            galleryPaints = gallery.PaintedFrames, averagePaintMs = gallery.TotalPaintMilliseconds / Math.Max(1, gallery.PaintedFrames),
                            maximumPaintMs = gallery.MaximumPaintMilliseconds, thumbnails = gallery.CachedThumbnailCount,
                            limits = "UI callbacks/paint time on a visible secondary-display window; not GPU-presented frames or gameplay FPS."
                        }, new JsonSerializerOptions { WriteIndented = true });
                        File.WriteAllText(Path.Combine(evidence, "responsiveness.json"), report); Console.WriteLine(report);
                        motion.Stop(); scroll.Stop();
                        if (savedClips && Environment.GetEnvironmentVariable("BREADCLIP_PROFILE_DURATION_DIAL") == "1")
                        {
                            using var selector = new ComboBox();
                            (string Name, int Seconds)[] stops = [("30 seconds", 30), ("1 min", 60), ("2 min", 120), ("3 min", 180), ("4 min", 240), ("5 min", 300)];
                            selector.Items.AddRange(stops.Select(stop => stop.Name).Append("Custom").ToArray());
                            selector.SelectedIndex = 0;
                            using var dial = new RecordingDurationDial(selector, stops, () => 30) { Bounds = new(10, 10, 350, 200) };
                            WindowTheme.Apply(dial);
                            host.Controls.Add(dial);
                            dial.BringToFront();
                            dial.Step(-1);
                            dial.Step(-1);
                            if (selector.SelectedIndex != stops.Length) throw new InvalidDataException("Backward Custom stop did not block a second backward step.");
                            await Task.Delay(440);
                            if (dial.DisplayPosition > .001) throw new InvalidDataException("The 30-second route did not settle at the start of the ring.");
                            dial.Step(1);
                            if (selector.SelectedIndex != 0) throw new InvalidDataException("Forward from Custom did not return to 30 seconds.");
                            selector.SelectedIndex = stops.Length - 2;
                            await Task.Delay(350);
                            var baseline = Stopwatch.StartNew();
                            dial.Step(1);
                            while (dial.DisplayPosition < 6d / 7 - .001) await Task.Delay(5);
                            var baselineMs = baseline.Elapsed.TotalMilliseconds;
                            var customFrames = new List<(long Time, double Position)>();
                            void DialFrame(object? _, PaintEventArgs args) => customFrames.Add((Stopwatch.GetTimestamp(), dial.DisplayPosition));
                            dial.Paint += DialFrame;
                            dial.Step(1);
                            dial.Step(1);
                            if (selector.SelectedIndex != stops.Length) throw new InvalidDataException("Forward Custom stop allowed overscroll.");
                            var settled = await dial.PresentSettledValueAsync(() => selector.SelectedIndex == stops.Length);
                            dial.Paint -= DialFrame;
                            var gaps = customFrames.Zip(customFrames.Skip(1), (a, b) => Stopwatch.GetElapsedTime(a.Time, b.Time).TotalMilliseconds).ToArray();
                            var customMs = Stopwatch.GetElapsedTime(customFrames[0].Time, customFrames.First(frame => frame.Position >= .999).Time).TotalMilliseconds;
                            if (Math.Abs(customMs - baselineMs) > 55) throw new InvalidDataException("Custom ring timing differs from the adjacent preset step.");
                            if (!settled || customFrames.Count < 12 || customFrames.Zip(customFrames.Skip(1), (a, b) => b.Position - a.Position).Any(delta => delta < -1e-6))
                                throw new InvalidDataException("The five-minute Custom transition did not paint a continuous sweep.");
                            File.WriteAllText(Path.Combine(evidence, "custom-motion.json"), JsonSerializer.Serialize(new
                            {
                                baselineMs, customMs,
                                frames = customFrames.Count,
                                frameGaps = Timing(gaps),
                                popupMayOpenAfterPosition = dial.DisplayPosition
                            }));
                            Console.WriteLine($"Custom sweep: {customFrames.Count} paints; max gap {gaps.Max():F1} ms; ring completed before popup.");
                            if (dial.DisplayPosition < .999) throw new InvalidDataException("The five-minute route did not settle at the end of the ring.");
                            using var shot = new Bitmap(dial.Width, dial.Height);
                            dial.DrawToBitmap(shot, dial.ClientRectangle);
                            shot.Save(Path.Combine(evidence, "custom-dial.png"));
                            dial.Step(-1);
                            if (selector.SelectedIndex != stops.Length - 1) throw new InvalidDataException("Custom did not return to five minutes.");
                            await dial.PresentSettledValueAsync(() => true);
                            dial.Step(1);
                            for (var checkpoint = 0; checkpoint < 4; checkpoint++)
                            {
                                using var frame = new Bitmap(dial.Width, dial.Height);
                                dial.DrawToBitmap(frame, dial.ClientRectangle);
                                frame.Save(Path.Combine(evidence, $"custom-frame-{checkpoint}.png"));
                                await Task.Delay(110);
                            }
                            using var picker = new CaptureOptionsDropdown(new RecordingQualityPicker(
                                Enum.GetValues<InstantReplay.Poc.Encoding.RecordingQuality>(), null, _ => { }));
                            picker.ShowAt(dial);
                            await Task.Delay(400);
                            if (picker.Region is null || picker.Region.IsVisible(0, 0) ||
                                picker.Region.IsVisible(picker.Width - 1, picker.Height - 1))
                                throw new InvalidDataException("The popup extends beyond its rounded corners.");
                            using var popupShot = new Bitmap(picker.Width, picker.Height);
                            picker.DrawToBitmap(popupShot, picker.ClientRectangle);
                            popupShot.Save(Path.Combine(evidence, "quality-popup.png"));
                            picker.Close();
                            Console.WriteLine("PASS both Custom routes and directional dead zones on the secondary display.");
                            await CheckSidebarAsync(host, evidence);
                            await CheckPresetWheelAndRoutesAsync(host, evidence);
                            using var selection = new ClipGallery((_, error) => throw error, hover, new ClipThumbnailCache(Path.Combine(evidence, "Thumbnails")));
                            selection.SetClips(new ClipLibrary(folder).Read());
                            selection.ToggleUnedited();
                            if (!selection.AllUneditedMarked) throw new InvalidDataException("Unedited selection did not select the visible clips.");
                            selection.ToggleUnedited();
                            if (selection.MarkedClips.Count != 0) throw new InvalidDataException("Unedited selection did not toggle off.");
                            selection.Bounds = new Rectangle(10, 10, 760, 380);
                            host.Controls.Add(selection);
                            selection.BringToFront();
                            var reversed = selection.Clips.Reverse().Select((clip, index) =>
                                clip with { Game = index < 4 ? "For Honor" : "Mouse Without Borders" }).ToArray();
                            selection.SetClips(reversed, animatedGrouping: false, groupByGame: true);
                            if (UiMotion.Enabled && !selection.Reflowing)
                                throw new InvalidDataException("Game order snapped instead of reflowing.");
                            await Task.Delay(450);
                            if (selection.Reflowing || selection.GroupByDate || !selection.GroupByGame || !selection.Clips.SequenceEqual(reversed))
                                throw new InvalidDataException("Game order did not settle in the correct grid.");
                            await selection.CancelAndWaitAsync();
                            Console.WriteLine("PASS physical reflow into game order.");
                        }
                        if (preferences)
                            await CheckPreferencesScrollAsync(host, evidence);
                        if (Environment.GetEnvironmentVariable("BREADCLIP_PROFILE_REPLAY_SURFACE") == "1")
                        {
                            gallery.Hide();
                            foreach (var name in new[] { "Night toast", "Breadify", "Rose milk" })
                            {
                                var palette = AppearancePresets.Themes.Single(theme => theme.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                                WindowTheme.Configure(palette.Apply(new AppearancePreferences()), refresh: false);
                                var paletteEvidence = Directory.CreateDirectory(Path.Combine(evidence, name)).FullName;
                                await CheckReplaySurfaceAsync(host, paletteEvidence);
                            }
                        }
                        await CheckClockLifecycleAsync();
                        await gallery.CancelAndWaitAsync();
                    }
                    catch (Exception error) { failure = error; }
                    finally { host.Close(); }
                };
                Application.Run(host);
            }
            catch (Exception error) { failure = error; }
            finally { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
            if (failure is null) done.TrySetResult(); else done.TrySetException(failure);
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        return done.Task.WaitAsync(TimeSpan.FromSeconds(45));
    }

    private static async Task CheckCompressionChoicesAsync(Form host, string input, string evidence)
    {
        using var context = new TrayApplicationContext(evidence, enableEdgeTab: false, startRecording: false);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var idle = typeof(TrayApplicationContext).GetMethod("StartOnIdle", flags)!;
        Application.Idle -= idle.CreateDelegate<EventHandler>(context);
        var file = new FileInfo(Path.GetFullPath(input));
        var clip = new SavedClip(file.FullName, file.Name, file.LastWriteTime, file.Length);
        T Field<T>(CompressionDialog dialog, string name) =>
            (T)typeof(CompressionDialog).GetField(name, flags)!.GetValue(dialog)!;
        var appearance = context.Appearance with { Mascot = "Blurple Night", Typeface = "Georgia" };
        context.SetAppearance(appearance);
        if (WindowTheme.ActiveMascotName != appearance.Mascot || UiFonts.StyleFamily != appearance.Typeface)
            throw new InvalidDataException("Mascot and typeface overrides did not apply live.");
        if (AppearancePreferences.Load(evidence, new InstantReplay.Poc.Diagnostics.JsonLog(TextWriter.Null)).Mascot != "Blurple Night")
            throw new InvalidDataException("The chosen mascot did not persist.");
        using var manual = new CompressionDialog(context, clip);
        if (!await Field<Task<bool>>(manual, "_optionsReady")) throw new InvalidDataException("Clip metadata did not load.");
        var fps = Field<CompressionChoices>(manual, "_frameRate");
        var hint = Field<Label>(manual, "_hint");
        var estimate = Field<ExportProgressBar>(manual, "_sizeEstimate");
        fps.SelectedItem = 55;
        var originalEstimate = hint.Text;
        var originalProgress = estimate.Value;
        fps.SelectedItem = 30;
        if (hint.Text == originalEstimate || estimate.Value >= originalProgress)
            throw new InvalidDataException("55 to 30 FPS did not lower the manual estimate.");
        using var discord = new CompressionDialog(context, clip, new SharingPreset("Discord free"), automatic: true);
        if (!await Field<Task<bool>>(discord, "_optionsReady")) throw new InvalidDataException("Discord metadata did not load.");
        var limits = Field<CompressionChoices>(discord, "_destination");
        if (!limits.Items.SequenceEqual(new object[] { "20 MB · Discord Free", "100 MB · Boosted Discord server" }))
            throw new InvalidDataException("The Discord dialog does not offer just the two labeled upload tiers.");
        var discordRate = Field<CompressionChoices>(discord, "_frameRate");
        var freeFps = discordRate.SelectedItem;
        limits.SelectedIndex = 1;
        if (!Equals(freeFps, 30) || !Equals(discordRate.SelectedItem, 55))
            throw new InvalidDataException("Discord tiers did not visibly update their frame rate selection.");
        if (!Field<Label>(discord, "_hint").Text.Contains("100 MB"))
            throw new InvalidDataException("Selecting the boosted tier did not update its estimate.");
        if (!Screen.FromControl(host).Primary && Environment.GetEnvironmentVariable("BREADCLIP_PROFILE_COMPRESSION_SCREEN") == "1")
        {
            var area = Screen.FromControl(host).WorkingArea;
            discord.StartPosition = FormStartPosition.Manual;
            discord.Location = new Point(area.Left + 24, area.Top + 24);
            discord.TopMost = true;
            SetWindowStyle(discord.Handle, -20, GetWindowStyle(discord.Handle, -20) | 0x08000000);
            discord.Show(host);
            await Task.Delay(450);
            using var image = new Bitmap(discord.Width, discord.Height);
            using var graphics = Graphics.FromImage(image);
            graphics.CopyFromScreen(discord.Location, Point.Empty, discord.Size);
            image.Save(Path.Combine(evidence, "discord-compression.png"));
            discord.Close();
        }
        Console.WriteLine($"PASS {originalEstimate} at 55 FPS; {hint.Text} at 30 FPS. Both Discord tiers verified.");
    }

    private static async Task CaptureOnboardingScreensAsync(Form host, string evidence)
    {
        var display = Screen.FromControl(host);
        if (display.Primary) throw new InvalidOperationException("Screenshot capture requires the secondary display.");
        var area = display.WorkingArea;
        using var context = new TrayApplicationContext(evidence, enableEdgeTab: false, startRecording: false);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        Application.Idle -= typeof(TrayApplicationContext).GetMethod("StartOnIdle", flags)!.CreateDelegate<EventHandler>(context);
        context.SetAppearance(AppearancePresets.Themes.Single(theme => theme.Name == "Night toast").Apply(context.Appearance));
        await (Task)typeof(TrayApplicationContext).GetMethod("InitializeAsync", flags)!.Invoke(context, null)!;
        using var window = new RecorderWindow(context) { StartPosition = FormStartPosition.Manual, TopMost = true };
        window.Bounds = new Rectangle(area.Left + 8, area.Top + 24, Math.Min(1060, area.Width - 12), Math.Min(1060, area.Height - 60));
        SetWindowStyle(window.Handle, -20, GetWindowStyle(window.Handle, -20) | 0x08000000);
        window.Show(host);
        window.ReloadSettings();
        await window.RefreshClipsAsync();
        var dashboard = (DashboardView)typeof(RecorderWindow).GetField("_dashboard", flags)!.GetValue(window)!;
        await dashboard.SavedClipsGallery.PrepareVisibleThumbnailsAsync(waitForCompletion: true);
        await Task.Delay(700);
        var toolbar = (Control)typeof(RecorderWindow).GetField("_recordingToolbar", flags)!.GetValue(window)!;
        Save("recording", toolbar, new Rectangle(0, 0, toolbar.Width, Math.Min(toolbar.Height, 590)));
        Save("home", window.Controls.Find("DashboardClips", true).Single(), maximumHeight: 500);
        var navigation = window.Controls.Find("Sidebar", true).OfType<NavigationSidebar>().Single();
        navigation.Controls.OfType<Button>().Single(button => button.Text == "Clips").PerformClick();
        var transition = (UiTransition)typeof(RecorderWindow).GetField("_transition", flags)!.GetValue(window)!;
        await transition.Completion;
        await window.Gallery.PrepareVisibleThumbnailsAsync(waitForCompletion: true);
        await Task.Delay(400);
        var clip = window.Gallery.Clips.First();
        window.OpenClip(clip, window.Gallery.VisibleClipBounds(clip));
        await window.PreviewLoad;
        await transition.Completion;
        await Task.Delay(400);
        Save("editor", window.Controls.Find("EditorPreviewFrame", true).Single(control => control.Visible));
        Console.WriteLine("Captured actual recorder controls from isolated sample clips on the secondary display.");

        void Save(string name, Control control, Rectangle? selection = null, int maximumHeight = 1000)
        {
            var screen = control.RectangleToScreen(selection ?? control.ClientRectangle);
            var visible = Rectangle.Intersect(Rectangle.Intersect(screen, area), window.RectangleToScreen(window.ClientRectangle));
            visible.Height = Math.Min(visible.Height, maximumHeight);
            if (visible.Width < 40 || visible.Height < 40) throw new InvalidDataException(name + " screenshot is too small.");
            using var image = new Bitmap(visible.Width, visible.Height);
            using var graphics = Graphics.FromImage(image);
            graphics.CopyFromScreen(visible.Location, Point.Empty, visible.Size);
            image.Save(Path.Combine(evidence, name + ".png"));
        }
    }

    private static async Task CheckNavigationAsync(RecorderWindow window, UiTransition route, string evidence)
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, flags)!.GetValue(owner)!;
        var game = Process.GetProcessesByName("forhonor").Length > 0;
        var captures = new HashSet<string>();
        var samples = new List<object>();
        var title = Field<Label>(window, "_pageTitle");
        var mode = new[] { "_dashboard", "_settingsPage", "_customisationPage", "_libraryPage" };
        async Task Measure(string name, UiTransition motion, Func<Task> go)
        {
            var watch = Stopwatch.StartNew();
            var frames = new List<double>();
            var titles = new List<string>();
            void Frame(object? sender, EventArgs args)
            {
                if (!motion.Entering) return;
                frames.Add(watch.Elapsed.TotalMilliseconds);
                if (titles.Count == 0 || titles[^1] != title.Text) titles.Add(title.Text);
            }
            motion.FramePresented += Frame;
            try { await go(); await motion.Completion; }
            finally { motion.FramePresented -= Frame; }
            samples.Add(new { name, titles, before = motion.BeforeCaptureMilliseconds, ready = motion.ReadyMilliseconds,
                paint = motion.MaximumPaintMilliseconds, frames, total = watch.Elapsed.TotalMilliseconds });
            if (Environment.GetEnvironmentVariable("BREADCLIP_NAV_SCREENSHOTS") == "1" && captures.Add(name))
            {
                using var shot = new Bitmap(window.Width, window.Height);
                using var graphics = Graphics.FromImage(shot);
                graphics.CopyFromScreen(window.Location, Point.Empty, window.Size);
                shot.Save(Path.Combine(evidence, name + ".png"));
            }
        }
        for (var pass = 0; pass < 3; pass++)
            foreach (var name in mode)
                await Measure(name, route, () => (Task)typeof(RecorderWindow).GetMethod("Navigate", flags)!
                    .Invoke(window, [Field<Control>(window, name), true, false, null])!);
        if (Environment.GetEnvironmentVariable("BREADCLIP_VERIFY_PAGE_FADE") == "1")
        {
            var sidebar = Field<NavigationSidebar>(window, "_sidebar");
            var cases = new[] { ("Home", "Bread Clip", "_homeNav"), ("Clips", "Clips", "_clipsNav"),
                ("Settings", "Settings", "_settingsNav"), ("Customisation", "Customisation", "_customisationNav"),
                ("Help", "Help & shortcuts", "_helpNav") };
            var proofs = new List<object>();
            var capturedFade = false;
            var position = sidebar.IndicatorBounds.Y;
            foreach (var repeat in Enumerable.Range(0, 3))
                foreach (var i in new[] { 0, 1, 0, 1, 2, 3, 2, 3, 4, 0, 2, 1, 3, 1 })
                {
                    var (name, expectedTitle, field) = cases[i];
                    var nav = Field<Button>(window, field);
                    var opacity = new List<double>();
                    var positions = new List<float>();
                    var watch = Stopwatch.StartNew();
                    double? titleMs = null, fadeStart = null;
                    void TrackTitle(object? sender, EventArgs args) { if (title.Text == expectedTitle) titleMs = watch.Elapsed.TotalMilliseconds; }
                    void TrackFrame(object? sender, EventArgs args)
                    {
                        if (route.LivePageOpacity is not { } alpha) return;
                        fadeStart ??= watch.Elapsed.TotalMilliseconds;
                        opacity.Add(alpha);
                        positions.Add(sidebar.IndicatorBounds.Y);
                        if (!capturedFade && name == "Clips" && alpha is > .42 and < .58)
                        {
                            capturedFade = true;
                            var bounds = route.CoveredBounds;
                            using var frame = new Bitmap(bounds.Width, bounds.Height);
                            using var graphics = Graphics.FromImage(frame);
                            graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
                            frame.Save(Path.Combine(evidence, "clips-mid-fade.png"));
                        }
                    }
                    title.TextChanged += TrackTitle;
                    route.FramePresented += TrackFrame;
                    try
                    {
                        nav.PerformClick();
                        await Task.Yield();
                        await route.Completion;
                        if (title.Text != expectedTitle || !sidebar.IsDestination(nav) || Math.Abs(sidebar.IndicatorBounds.Y - nav.Top) > 1)
                            throw new InvalidDataException($"Navigation to {name} did not settle on its title and highlight.");
                        var low = Math.Min(position, nav.Top) + 1;
                        var high = Math.Max(position, nav.Top) - 1;
                        var blends = opacity.Count(v => v is > .1 and < .9);
                        if (UiMotion.Enabled && (blends < 6 ||
                            opacity[^1] > .01 || !opacity.Zip(opacity.Skip(1)).All(pair => pair.First >= pair.Second) ||
                            positions.Count(y => y > low && y < high) < 5 ||
                            titleMs is null || fadeStart is null || titleMs > fadeStart))
                            throw new InvalidDataException($"Navigation to {name} did not produce a gradual fade and sliding highlight. Blends: {blends}/{opacity.Count}; final opacity: {opacity.LastOrDefault()}; intermediate positions: {positions.Count(y => y > low && y < high)}; title: {titleMs}; fade: {fadeStart}.");
                        proofs.Add(new { repeat, name, titleMs, fadeStart, opacity, positions });
                        position = nav.Top;
                    }
                    finally { title.TextChanged -= TrackTitle; route.FramePresented -= TrackFrame; }
                }
            for (var i = 0; i < 12; i++)
            {
                Field<Button>(window, i % 2 == 0 ? "_homeNav" : "_clipsNav").PerformClick();
                await Task.Delay(35);
            }
            await route.Completion;
            var clips = Field<Button>(window, "_clipsNav");
            if (!sidebar.IsDestination(clips) || title.Text != "Clips" || Math.Abs(sidebar.IndicatorBounds.Y - clips.Top) > 1)
                throw new InvalidDataException("Rapid Home and Clips navigation did not settle on Clips.");
            File.WriteAllText(Path.Combine(evidence, "page-fades.json"), JsonSerializer.Serialize(proofs));
        }
        var clip = window.Gallery.Clips.First();
        window.OpenClip(clip, window.Gallery.VisibleClipBounds(clip));
        await window.PreviewLoad;
        await (Task)typeof(RecorderWindow).GetMethod("ToggleInspectorAsync", flags)!.Invoke(window, [null])!;
        var editor = Field<PreviewEditor>(window, "_editor");
        var tool = Field<UiTransition>(editor, "_sectionMotion");
        for (var pass = 0; pass < 3; pass++)
            foreach (var tab in new[] { ClipToolSection.Audio, ClipToolSection.Captions, ClipToolSection.Video })
                await Measure(tab.ToString(), tool, () => editor.ShowSectionAsync((int)tab));
        File.WriteAllText(Path.Combine(evidence, "navigation.json"), JsonSerializer.Serialize(new { game, samples }));
    }

    private static async Task CheckClipRouteAsync(Form host, string evidence)
    {
        using var context = new TrayApplicationContext(evidence, enableEdgeTab: false, startRecording: false);
        var idle = typeof(TrayApplicationContext).GetMethod("StartOnIdle", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Application.Idle -= idle.CreateDelegate<EventHandler>(context);
        using var window = new RecorderWindow(context) { StartPosition = FormStartPosition.Manual, TopMost = true };
        var area = Screen.FromControl(host).WorkingArea;
        window.Bounds = new Rectangle(area.X + 24, area.Y + 24, Math.Min(1500, area.Width - 48), Math.Min(1000, area.Height - 48));
        SetWindowStyle(window.Handle, -20, GetWindowStyle(window.Handle, -20) | 0x08000000);
        window.Show(host);
        await window.RefreshClipsAsync();
        window.Gallery.SetClips(new ClipLibrary(Path.Combine(evidence, "Clips")).Read());
        var transition = (UiTransition)typeof(RecorderWindow).GetField("_transition", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        window.Controls.Find("Sidebar", true).OfType<NavigationSidebar>().Single().Controls.OfType<Button>().Single(button => button.Text == "Clips").PerformClick();
        await transition.Completion;
        await window.Gallery.PrepareVisibleThumbnailsAsync();
        await Task.Delay(500);
        if (Environment.GetEnvironmentVariable("BREADCLIP_PROFILE_NAVIGATION") == "1")
        {
            await CheckNavigationAsync(window, transition, evidence);
            return;
        }
        if (Environment.GetEnvironmentVariable("BREADCLIP_PROFILE_DROPDOWN_CORNERS") == "1")
        {
            await CheckDropdownCornersAsync(window, context, evidence);
            return;
        }
        var capture = Environment.GetEnvironmentVariable("BREADCLIP_PROFILE_ROUTE_IMAGES") == "1";
        var saveHistory = Environment.GetEnvironmentVariable("BREADCLIP_PROFILE_SAVE_HISTORY") == "1";
        if (saveHistory)
        {
            using var dialog = new ResetEditsDialog(replayHistory: true, replaySeconds: 300) { StartPosition = FormStartPosition.Manual };
            var toggle = dialog.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<ModernCheckBox>().Single();
            if (toggle.Text != "Save last 5 m" || dialog.SaveReplay)
                throw new InvalidDataException("Save replay is not opt-in or does not show the previous duration.");
            toggle.Checked = true;
            if (!dialog.SaveReplay) throw new InvalidDataException("Save previous replay does not follow the checkbox.");
            using var shot = new Bitmap(dialog.Width, dialog.Height);
            dialog.DrawToBitmap(shot, dialog.ClientRectangle);
            shot.Save(Path.Combine(evidence, "save-before-reset.png"));
            Console.WriteLine("PASS replay save-before-reset checkbox defaults off and shows configured duration.");

        }
        var position = (Control)typeof(RecorderWindow).GetField("_clipPosition", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        var readings = new List<object>();
        var ticks = new List<long>();
        RectangleF? last = null;
        void Frame(object? sender, EventArgs args)
        {
            if (!transition.Animating || transition.ClipExpansionBounds is not {} bounds || bounds == last) return;
            last = bounds;
            ticks.Add(Stopwatch.GetTimestamp());
            if (capture && ticks.Count is 12 or 26 or 40)
            {
                var windowBounds = window.Bounds;
                using var image = new Bitmap(windowBounds.Width, windowBounds.Height);
                using var graphics = Graphics.FromImage(image);
                graphics.CopyFromScreen(windowBounds.Location, Point.Empty, windowBounds.Size);
                image.Save(Path.Combine(evidence, $"{transition.Kind}-{ticks.Count}.png"));
            }
        }
        void Record(string direction, int run)
        {
            var gaps = ticks.Zip(ticks.Skip(1), (a, b) => Stopwatch.GetElapsedTime(a, b).TotalMilliseconds).Order().ToArray();
            if (gaps.Length < 8) throw new InvalidDataException($"Missing {direction} animation frames.");
            readings.Add(new { direction, run, frames = ticks.Count, p95Ms = gaps[(int)((gaps.Length - 1) * .95)], p99Ms = gaps[(int)((gaps.Length - 1) * .99)], maxMs = gaps[^1] });
            ticks.Clear();
            last = null;
        }
        transition.FramePresented += Frame;
        var clip = window.Gallery.Clips.First();
        for (var run = 0; run < (capture ? 1 : 5); run++)
        {
            window.OpenClip(clip, window.Gallery.VisibleClipBounds(clip));
            await window.PreviewLoad;
            await transition.Completion;
            Record("open", run);
            if (!position.Text.StartsWith("1 of ", StringComparison.Ordinal) ||
                position.Width < TextRenderer.MeasureText(position.Text, UiFonts.Present(position.Font)).Width)
                throw new InvalidDataException($"Clip count did not fit on first open: {position.Text}, {position.Width}px.");
            if (saveHistory && run == 0)
            {
                using var shot = new Bitmap(window.Width, window.Height);
                using var graphics = Graphics.FromImage(shot);
                graphics.CopyFromScreen(window.Location, Point.Empty, window.Size);
                shot.Save(Path.Combine(evidence, "editor-header.png"));
                if (window.Controls.Find("EditorTabExport", true).Any(tab => tab.Visible))
                    throw new InvalidDataException("The Export tab is visible.");
            }
            await Task.Delay(180);
            window.Controls.Find("BackToLibrary", true).OfType<Button>().Single().PerformClick();
            await transition.Completion;
            Record("close", run);
            await Task.Delay(180);
        }
        transition.FramePresented -= Frame;
        var report = JsonSerializer.Serialize(readings, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(evidence, "clip-route-paints.json"), report);
        Console.WriteLine(report);
    }

    private static async Task CheckDropdownCornersAsync(RecorderWindow window, TrayApplicationContext context, string evidence)
    {
        var tools = window.Controls.Find("LibraryToolbar", true).Single();
        var refresh = tools.Controls.OfType<RoundedButton>().Single(button => button.Text == "Refresh clips");
        var folder = tools.Controls.OfType<RoundedButton>().Single(button => button.Text == "Open folder");
        var game = tools.Controls.Find("GameFilter", true).Single();
        var select = tools.Controls.OfType<RoundedButton>().Single(button => button.Left == refresh.Left && button.Top > refresh.Top);
        if (refresh.Size != select.Size || folder.Size != game.Size || game.Left != folder.Left || select.Right >= game.Left)
            throw new InvalidDataException($"Clips toolbar alignment differs: {refresh.Bounds} {select.Bounds} {folder.Bounds} {game.Bounds}.");
        var shortcut = window.Controls.Find("ChangeReplayShortcut", true).Single();
        var displays = new DisplaySelectionPanel(context);
        var options = new (string Name, UserControl Panel)[]
        {
            ("displays", displays), ("shortcut", new ShortcutSelectionPanel(context)),
            ("duration", new ReplayDurationPanel(context)),
            ("quality", new RecordingQualityPicker(Enum.GetValues<InstantReplay.Poc.Encoding.RecordingQuality>(),
                InstantReplay.Poc.Encoding.RecordingQuality.Qhd, _ => { }))
        };
        foreach (var (name, panel) in options)
        {
            using var popup = new CaptureOptionsDropdown(panel);
            for (var opening = 0; opening < 2; opening++)
            {
                popup.ShowAt(shortcut);
                await Task.Delay(45);
                Capture($"{name}-{opening}-entry", popup.Bounds);
                await Task.Delay(410);
                Capture($"{name}-{opening}-rest", popup.Bounds);
                popup.Close();
                await Task.Delay(370);
            }
        }
        Capture("clips-toolbar", tools.RectangleToScreen(tools.ClientRectangle));
        using var folderDialog = new ClipFolderDialog(context.ClipsDirectory) { StartPosition = FormStartPosition.Manual };
        folderDialog.Location = new Point(window.Left + 40, window.Top + 60);
        SetWindowStyle(folderDialog.Handle, -20, GetWindowStyle(folderDialog.Handle, -20) | 0x08000000);
        folderDialog.Show(window);
        await Task.Delay(220);
        Capture("clip-folder-dialog", folderDialog.Bounds);
        Console.WriteLine("PASS matching toolbar bounds and two openings of each replay dropdown.");
        void Capture(string name, Rectangle bounds)
        {
            using var bitmap = new Bitmap(bounds.Width, bounds.Height);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            bitmap.Save(Path.Combine(evidence, name + ".png"));
        }
    }

    private static async Task CheckDurationWidthAsync(Form host, string evidence)
    {
        using var context = new TrayApplicationContext(Path.Combine(evidence, "DurationFixture"), enableEdgeTab: false, startRecording: false);
        var idle = typeof(TrayApplicationContext).GetMethod("StartOnIdle", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Application.Idle -= idle.CreateDelegate<EventHandler>(context);
        using var anchor = new Button { Bounds = new(18, 22, 180, 40), Text = "Custom" };
        host.Controls.Add(anchor);
        anchor.BringToFront();
        using var panel = new ReplayDurationPanel(context, estimateReplay: seconds => (seconds * 193_000_000L, 12)) { Width = 420 };
        using var popup = new CaptureOptionsDropdown(panel);
        popup.ShowAt(anchor);
        await Task.Delay(410);
        var body = panel.Controls.OfType<Panel>().Single();
        var minute = (DurationWheel)typeof(ReplayDurationPanel).GetField("_minutes", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(panel)!;
        var wheel = typeof(DurationWheel).GetMethod("OnMouseWheel", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var initialWidth = panel.ClientSize.Width;
        var initialBounds = minute.Bounds;
        var estimate = panel.Controls.Find("DurationEstimate", true).Single();
        if (!estimate.Visible || estimate.Height < 20 || estimate.AccessibleName?.Contains("MB total") != true)
            throw new InvalidDataException("The duration size estimate is not visible.");
        for (var value = 1; value <= 10; value++)
        {
            var previous = minute.Value;
            wheel.Invoke(minute, [new HandledMouseEventArgs(MouseButtons.None, 0, 10, 10, -120)]);
            await Task.Delay(30);
            if (minute.Value != Math.Min(59, previous + 1) || body.AutoScroll || body.VerticalScroll.Visible ||
                initialWidth != panel.ClientSize.Width || initialBounds != minute.Bounds)
                throw new InvalidDataException("The duration popup changed width or intercepted a wheel step.");
        }
        using var shot = new Bitmap(popup.Width, popup.Height);
        using (var graphics = Graphics.FromImage(shot))
            graphics.CopyFromScreen(popup.PointToScreen(Point.Empty), Point.Empty, shot.Size);
        shot.Save(Path.Combine(evidence, "stable-duration-popup.png"));
        popup.Close();
        Console.WriteLine("PASS ten duration wheel steps with fixed popup width and no outer scrollbar.");
    }

    private static async Task CheckNativeListAsync(Form host, string evidence)
    {
        using var combo = new ModernComboBox { Name = "GameFilter", Bounds = new Rectangle(290, 16, 200, 38), DropDownHeight = 258 };
        combo.Items.AddRange(Enumerable.Range(1, 42).Select(value => (object)$"Game {value:D2}").ToArray());
        combo.SelectedIndex = 0;
        host.Controls.Add(combo);
        combo.BringToFront();
        combo.DroppedDown = true;
        await Task.Delay(360);
        var skin = (NativeWindow)typeof(ModernComboBox).GetField("_popup", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(combo)!;
        if (!combo.DroppedDown || !GetWindowRect(skin.Handle, out var bounds)) throw new InvalidDataException("The game filter did not open.");
        int Top() => (int)SendMessage(combo.Handle, 0x15b, 0, 0);
        for (var step = 0; step < 3; step++)
        {
            var row = step * 9;
            SendMessage(combo.Handle, 0x15c, row, 0);
            await Task.Delay(130);
            if (Top() != row) throw new InvalidDataException("The popup did not scroll to the expected row.");
            using var image = new Bitmap(bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
            using var graphics = Graphics.FromImage(image);
            graphics.CopyFromScreen(new Point(bounds.Left, bounds.Top), Point.Empty, image.Size);
            image.Save(Path.Combine(evidence, $"game-list-{step}.png"));
        }
        combo.DroppedDown = false;
        Console.WriteLine("PASS game dropdown scroll positions 0, 9, and 18.");
    }

    private static async Task CheckLibraryMotionAsync(ClipGallery gallery, string evidence)
    {
        var clips = gallery.Clips.Select((clip, index) => clip with
            { Game = new[] { "For Honor", "Bread Clip", "Mouse Without Borders" }[index % 3] }).ToArray();
        gallery.SetClips(clips);
        await gallery.PrepareVisibleThumbnailsAsync();
        await Task.Delay(200);
        var ticks = new List<double>();
        var offsets = new List<int>();
        var watch = Stopwatch.StartNew();
        var previous = int.MinValue;
        void ScrollPaint(object? sender, PaintEventArgs args)
        {
            var offset = gallery.AutoScrollPosition.Y;
            if (offset == previous) return;
            previous = offset;
            ticks.Add(watch.Elapsed.TotalMilliseconds);
            offsets.Add(offset);
        }
        static object Stats(List<double> times)
        {
            var gaps = times.Zip(times.Skip(1), (a, b) => b - a).Order().ToArray();
            return new { frames = times.Count, p95Ms = gaps[(int)((gaps.Length - 1) * .95)], p99Ms = gaps[(int)((gaps.Length - 1) * .99)], maxMs = gaps.Max() };
        }
        gallery.SetDateGrouping(false);
        await Task.Delay(480);
        gallery.Paint += ScrollPaint;
        var wheel = typeof(ClipGallery).GetMethod("OnMouseWheel", BindingFlags.Instance | BindingFlags.NonPublic)!;
        for (var i = 0; i < 14; i++)
        {
            wheel.Invoke(gallery, [new HandledMouseEventArgs(MouseButtons.None, 0, 20, 20, -120)]);
            await Task.Delay(42);
        }
        gallery.Paint -= ScrollPaint;
        var scroll = Stats(ticks);
        if (offsets.Count < 25 || offsets[^1] >= -900) throw new InvalidDataException("The library did not scroll.");
        gallery.ScrollTo(0);
        await Task.Delay(220);
        ticks.Clear();
        void ReflowPaint(object? sender, PaintEventArgs args)
        {
            if (gallery.Reflowing) ticks.Add(watch.Elapsed.TotalMilliseconds);
        }
        gallery.Paint += ReflowPaint;
        gallery.SetClips(clips.OrderBy(clip => clip.Game, StringComparer.OrdinalIgnoreCase).ToArray(), animatedGrouping: false, groupByGame: true);
        await Task.Delay(470);
        gallery.Paint -= ReflowPaint;
        if (!gallery.GroupByGame || ticks.Count < 15) throw new InvalidDataException("The game layout did not animate.");
        var report = JsonSerializer.Serialize(new { scroll, reflow = Stats(ticks) });
        File.WriteAllText(Path.Combine(evidence, "library-motion.json"), report);
        Console.WriteLine(report);
        using var screenshot = new Bitmap(gallery.ClientSize.Width, gallery.ClientSize.Height);
        using (var graphics = Graphics.FromImage(screenshot))
            graphics.CopyFromScreen(gallery.PointToScreen(Point.Empty), Point.Empty, screenshot.Size);
        screenshot.Save(Path.Combine(evidence, "game-sections.png"));

        using var capture = Graphics.FromImage(screenshot);
        var origin = gallery.PointToScreen(Point.Empty);
        gallery.SetClips(clips, animatedGrouping: false);
        await Task.Delay(480);
        gallery.SetClips(clips.OrderBy(clip => clip.Game, StringComparer.OrdinalIgnoreCase).ToArray(),
            animatedGrouping: false, groupByGame: true);
        for (var frame = 0; frame < 13; frame++)
        {
            capture.CopyFromScreen(origin, Point.Empty, screenshot.Size);
            screenshot.Save(Path.Combine(evidence, $"game-frame-{frame:D2}.png"));
            await Task.Delay(24);
        }
        using var picker = new CaptureOptionsDropdown(new RecordingQualityPicker(
            Enum.GetValues<InstantReplay.Poc.Encoding.RecordingQuality>(), null, _ => { }));
        picker.ShowAt(gallery);
        await Task.Delay(410);
        using var popup = new Bitmap(picker.Width, picker.Height);
        picker.DrawToBitmap(popup, picker.ClientRectangle);
        popup.Save(Path.Combine(evidence, "shared-popup-border.png"));
        picker.Close();
    }

    private static async Task CheckPresetWheelAndRoutesAsync(Form host, string evidence)
    {
        using var selector = new ComboBox();
        selector.Items.AddRange(Enum.GetValues<InstantReplay.Poc.Encoding.RecordingQuality>().Cast<object>().ToArray());
        selector.SelectedItem = InstantReplay.Poc.Encoding.RecordingQuality.Qhd;
        using var quality = new RecordingQualityTile(selector) { Bounds = new(10, 10, 350, 175) };
        host.Controls.Add(quality);
        quality.BringToFront();
        var step = typeof(RecordingQualityTile).GetMethod("StepPreset", BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null, types: [typeof(int)], modifiers: null)!;
        var pickerField = typeof(RecordingQualityTile).GetField("_picker", BindingFlags.Instance | BindingFlags.NonPublic)!;
        step.Invoke(quality, [1]);
        await Task.Delay(680);
        if (pickerField.GetValue(quality) is not CaptureOptionsDropdown { Visible: true, WheelStep: { } wheel } picker)
            throw new InvalidDataException("Custom quality did not open with wheel input active.");
        wheel(-1);
        if (picker.Visible || selector.SelectedItem is not InstantReplay.Poc.Encoding.RecordingQuality.Qhd)
            throw new InvalidDataException("Wheel did not step from open Custom back to High.");
        step.Invoke(quality, [-1]);
        if (selector.SelectedIndex != 1) throw new InvalidDataException("Wheel did not continue from High to Balanced.");
        quality.Hide();

        using var area = new Panel { Bounds = new(15, 14, 320, 160), BackColor = Color.Maroon };
        using var transition = new UiTransition();
        host.Controls.Add(area);
        area.BringToFront();
        area.Update();
        var version = transition.Prepare(area);
        area.BackColor = Color.Teal;
        var first = transition.RevealAsync(area, version);
        await Task.Delay(100);
        if (!transition.Animating) throw new InvalidDataException("First route did not animate.");
        var visible = transition.CaptureFrame()!;
        version = transition.Prepare(area);
        var handoff = transition.CaptureFrame()!;
        var pixels = new byte[4];
        var actual = new byte[4];
        var sample = new System.Windows.Int32Rect(120, 90, 1, 1);
        visible.CopyPixels(sample, pixels, 4, 0);
        handoff.CopyPixels(sample, actual, 4, 0);
        if (!pixels.SequenceEqual(actual)) throw new InvalidDataException("Interrupted navigation jumped away from its presented frame.");
        area.BackColor = Color.Navy;
        await transition.RevealAsync(area, version);
        await first;
        if (transition.CoversNativeVideo) throw new InvalidDataException("Rapid navigation left its cover behind.");
        using var output = File.Create(Path.Combine(evidence, "interrupted-page-frame.png"));
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(handoff));
        png.Save(output);
        Console.WriteLine("PASS quality wheel leaves Custom, unbroken page handoff on rapid navigation.");
    }

    private static async Task CheckSidebarAsync(Form host, string evidence)
    {
        using var sidebar = new NavigationSidebar { Name = "Sidebar", Bounds = new(385, 10, 190, 180) };
        using var home = new RoundedButton("Home") { AutoSize = false, MinimumSize = Size.Empty, NavigationStyle = true, Bounds = new(10, 10, 170, 40) }.WithIcon("\uE80F");
        using var clips = new RoundedButton("Clips") { AutoSize = false, MinimumSize = Size.Empty, NavigationStyle = true, Bounds = new(10, 62, 170, 40) }.WithIcon("\uE8A5");
        using var settings = new RoundedButton("Settings") { AutoSize = false, MinimumSize = Size.Empty, NavigationStyle = true, Bounds = new(10, 114, 170, 40) }.WithIcon("\uE713");
        sidebar.Controls.AddRange([home, clips, settings]);
        WindowTheme.Apply(sidebar);
        host.Controls.Add(sidebar);
        sidebar.BringToFront();
        sidebar.Select(home);
        await Task.Delay(70);
        var origin = sidebar.PointToScreen(Point.Empty);
        var frames = new List<(float Y, Bitmap Image)>();
        sidebar.Select(settings);
        do
        {
            var shot = new Bitmap(sidebar.Width, sidebar.Height);
            using (var graphics = Graphics.FromImage(shot))
                graphics.CopyFromScreen(origin, Point.Empty, shot.Size);
            frames.Add((sidebar.IndicatorBounds.Top, shot));
            await Task.Delay(15);
        }
        while (sidebar.Moving);
        using var final = new Bitmap(sidebar.Width, sidebar.Height);
        using (var graphics = Graphics.FromImage(final))
            graphics.CopyFromScreen(origin, Point.Empty, final.Size);
        frames.Add((sidebar.IndicatorBounds.Top, (Bitmap)final.Clone()));
        try
        {
            if (frames.Count(frame => frame.Y > home.Top && frame.Y < settings.Top) < 3 ||
                frames.Zip(frames.Skip(1), (first, second) => second.Y - first.Y).Any(delta => delta < 0) ||
                sidebar.HighlightAmount(home) != 0 || sidebar.IndicatorBounds != settings.Bounds)
                throw new InvalidDataException("Sidebar highlight did not slide cleanly to Settings.");
            using var strip = new Bitmap(sidebar.Width * 5, sidebar.Height);
            using var graphics = Graphics.FromImage(strip);
            for (var i = 0; i < 5; i++)
                graphics.DrawImageUnscaled(frames[i * (frames.Count - 1) / 4].Image, i * sidebar.Width, 0);
            strip.Save(Path.Combine(evidence, "sidebar-slide.png"));
            Console.WriteLine($"PASS vertical sidebar slide, {frames.Count} screen samples.");
        }
        finally
        {
            foreach (var frame in frames) frame.Image.Dispose();
        }
    }

    private static async Task CheckPreferencesScrollAsync(Form host, string evidence)
    {
        using var context = new TrayApplicationContext(Path.Combine(evidence, "Preferences"), enableEdgeTab: false, startRecording: false);
        var idle = typeof(TrayApplicationContext).GetMethod("StartOnIdle", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Application.Idle -= idle.CreateDelegate<EventHandler>(context);
        using var page = new CustomisationPage(context) { Visible = true };
        host.Controls.Add(page);
        page.BringToFront();
        WindowTheme.Apply(page);
        var sourceClip = new ClipLibrary(Path.Combine(evidence, "Clips")).Read().First();
        var drop = ClipGallery.CreateFileDropData(sourceClip);
        var paths = drop.GetFileDropList();
        if (paths.Count != 1 || paths[0] != WindowsStorage.ResolveFile(sourceClip.Path) ||
            new FileInfo(paths[0]!).Length != sourceClip.Bytes ||
            drop.GetData("Preferred DropEffect") is not MemoryStream)
            throw new InvalidDataException("Library drag did not provide a readable native file-drop payload.");
        var format = new System.Runtime.InteropServices.ComTypes.FORMATETC
        {
            cfFormat = 15, lindex = -1, dwAspect = System.Runtime.InteropServices.ComTypes.DVASPECT.DVASPECT_CONTENT,
            tymed = System.Runtime.InteropServices.ComTypes.TYMED.TYMED_HGLOBAL
        };
        ((System.Runtime.InteropServices.ComTypes.IDataObject)drop).GetData(ref format, out var medium);
        try
        {
            var resolved = new System.Text.StringBuilder(checked((int)DragQueryFile(medium.unionmember, 0, null, 0) + 1));
            if (DragQueryFile(medium.unionmember, uint.MaxValue, null, 0) != 1 ||
                DragQueryFile(medium.unionmember, 0, resolved, resolved.Capacity) == 0 ||
                !string.Equals(resolved.ToString(), paths[0], StringComparison.Ordinal))
                throw new InvalidDataException("Native CF_HDROP omitted the clip path.");
        }
        finally { ReleaseStgMedium(ref medium); }
        var results = new List<object>();
        for (var index = 0; index < 2; index++)
        {
            await page.ShowSectionAsync(index);
            var viewport = (PreferenceViewport)page.Controls.Find($"CustomisationPage{index}", true).Single();
            viewport.ScrollTo(0);
            await Task.Delay(750);
            var frames = new List<(long At, int Offset)>();
            using var image = new Bitmap(viewport.ClientSize.Width, viewport.ClientSize.Height);
            using var screenCapture = Graphics.FromImage(image);
            if (Screen.FromControl(viewport).Primary)
                throw new InvalidDataException("Visual scrolling verification requires the secondary display.");
            var origin = viewport.PointToScreen(Point.Empty);
            var sampled = new List<(int Offset, Bitmap Image)>();
            void Frame(int offset)
            {
                if (frames.Count > 0 && frames[^1].Offset == offset) return;
                frames.Add((Stopwatch.GetTimestamp(), offset));
            }
            viewport.FramePainted += Frame;
            using var sampler = new System.Windows.Forms.Timer { Interval = 32 };
            sampler.Tick += (_, _) =>
            {
                if (frames.Count == 0 || sampled.Count >= 16 || sampled.LastOrDefault().Offset == frames[^1].Offset) return;
                screenCapture.CopyFromScreen(origin, Point.Empty, image.Size);
                sampled.Add((frames[^1].Offset, (Bitmap)image.Clone()));
            };
            sampler.Start();
            var firstWheel = Stopwatch.GetTimestamp();
            for (var tick = 0; tick < 6; tick++)
            {
                viewport.ScrollWheel(-120);
                await Task.Delay(55);
            }
            await Task.Delay(520);
            sampler.Stop();
            viewport.FramePainted -= Frame;
            var active = frames.Zip(frames.Skip(1), (a, b) =>
                    (Gap: Stopwatch.GetElapsedTime(a.At, b.At).TotalMilliseconds, Distance: b.Offset - a.Offset))
                .Where(frame => frame.Distance >= 3).Select(frame => frame.Gap).Order().ToArray();
            if (frames.Count < 20 || sampled.Count < 5 || frames[^1].Offset < 150 ||
                viewport.WheelOffset != -viewport.AutoScrollPosition.Y || active.Length < 15)
                throw new InvalidDataException("Customisation missed painted frames or did not hand off to native scrolling.");
            var intervals = active;
            var report = new { section = index == 0 ? "Appearance" : "Indicator", frames = frames.Count,
                p95Ms = intervals[(int)((intervals.Length - 1) * .95)], maxMs = intervals.Max(), pixels = frames[^1].Offset, screenSamples = sampled.Count, firstPaintMs = Stopwatch.GetElapsedTime(firstWheel, frames[0].At).TotalMilliseconds };
            for (var frame = 0; frame < sampled.Count; frame++)
            {
                using var shot = sampled[frame].Image;
                shot.Save(Path.Combine(evidence, $"preference-{index}-frame-{frame:D2}-{sampled[frame].Offset:D4}.png"));
            }
            screenCapture.CopyFromScreen(origin, Point.Empty, image.Size);
            image.Save(Path.Combine(evidence, $"preference-{index}-settled.png"));
            viewport.ScrollWheel(120);
            await Task.Delay(450);
            if (viewport.WheelOffset != 600 || -viewport.AutoScrollPosition.Y != 600)
                throw new InvalidDataException("Reverse scrolling did not settle at the correct native offset.");
            results.Add(report);
            Console.WriteLine(JsonSerializer.Serialize(report));
        }
        File.WriteAllText(Path.Combine(evidence, "preference-scroll.json"), JsonSerializer.Serialize(results));
    }

    private sealed class PaintCadence : NativeWindow, IDisposable
    {
        internal List<long> Frames { get; } = [];
        internal PaintCadence(Control control) => AssignHandle(control.Handle);
        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            if (message.Msg == 0xF) Frames.Add(Stopwatch.GetTimestamp());
        }
        public void Dispose() => ReleaseHandle();
    }

    private static async Task CheckReplaySurfaceAsync(Form host, string evidence)
    {
        if (Screen.FromControl(host).Primary) throw new InvalidDataException("Replay surface verification requires a secondary display.");
        ComboBox Choices(object[] items, int index)
        {
            var input = new ComboBox();
            input.Items.AddRange(items);
            input.SelectedIndex = index;
            return input;
        }

        var levels = Enum.GetValues<InstantReplay.Poc.Encoding.RecordingQuality>().Cast<object>().ToArray();
        (string Name, int Seconds)[] stops = [("30 seconds", 30), ("1 min", 60), ("2 min", 120), ("3 min", 180), ("4 min", 240), ("5 min", 300)];
        var save = new GlassPanel();
        var saveButton = new RoundedButton("Save Clip", true) { Dock = DockStyle.Fill, CornerRadius = 22, EnabledReveal = true, Enabled = false }.WithIcon(AppIcons.SaveReplay);
        save.Controls.Add(saveButton);
        var qualityChoices = Choices(levels, 1);
        var quality = new RecordingField("Quality", "", new RecordingQualityTile(qualityChoices), 300);
        var fpsChoices = Choices([30, 60, 120, 144, 240], 1);
        var rateSlider = new RecordingChoiceSlider(fpsChoices);
        var fps = new RecordingField("", "", rateSlider, 210);
        var duration = new RecordingField("", "", new RecordingDurationDial(
            Choices(stops.Select(stop => (object)stop.Name).Append("Custom").ToArray(), 5), stops, () => 300), 280);
        var estimate = new RecordingEstimate(new GlassLabel { Text = "≈ 320 MB" });
        var display = new ModernComboBox { Name = "QuickTarget", DropDownStyle = ComboBoxStyle.DropDownList };
        display.Items.Add("Display");
        display.SelectedIndex = 0;
        var target = new RecordingTargetSelector(display);
        var apply = new RoundedButton("Apply") { ReplayControlSurface = true }.WithIcon("\uE73E", true);
        var toggle = new RecordingSwitch();
        var record = new RecordingField("", "", toggle, 104);
        using var dock = new RecordingToolbar(save, record, target,
            new RecordingField("Game focus", "", new RecordingSwitch(compact: true), 130),
            new RecordingField("", "", new RoundedButton("Alt+S") { ReplayControlSurface = true }, 112),
            quality, fps, duration, estimate, apply)
            { Bounds = new(4, 10, host.ClientSize.Width - 8, 320) };
        host.Controls.Add(dock);
        dock.BringToFront();
        WindowTheme.Apply(dock);
        dock.PerformLayout();
        await Task.Delay(120);
        if (save.Top != target.Top || save.Bottom != estimate.Bottom)
            throw new InvalidDataException("Save Clip does not line up with the header and estimate.");
        Bitmap Capture()
        {
            var image = new Bitmap(dock.Width, dock.Height);
            using var graphics = Graphics.FromImage(image);
            graphics.CopyFromScreen(dock.PointToScreen(Point.Empty), Point.Empty, image.Size);
            return image;
        }
        if (apply.Right != duration.Right) throw new InvalidDataException("Apply overhangs Replay length.");
        using var off = Capture();
        dock.SetRecording(true);
        saveButton.Enabled = true;
        toggle.Checked = true;
        await Task.Delay(120);
        using var charging = Capture();
        charging.Save(Path.Combine(evidence, "replay-deck-charging.png"));
        await Task.Delay(480);
        using var first = Capture();
        await Task.Delay(620);
        using var second = Capture();
        first.Save(Path.Combine(evidence, "replay-deck-a.png"));
        second.Save(Path.Combine(evidence, "replay-deck-b.png"));
        foreach (var field in new[] { quality, fps, duration })
        {
            var corner = second.GetPixel(field.Left + 1, field.Top + 1);
            if (corner.ToArgb() != WindowTheme.Background.ToArgb())
                throw new InvalidDataException("A square surface is showing at a replay tile corner.");
            var changed = 0;
            for (var y = field.Top + 30; y < field.Bottom - 4; y++)
                for (var x = field.Left + 6; x < field.Right - 6; x++)
                    if (first.GetPixel(x, y) != second.GetPixel(x, y)) changed++;
            if (UiMotion.Enabled && changed < 6)
                throw new InvalidDataException($"{field.TileTitle} did not animate ({changed} changed pixels).");
        }
        var estimateBackdrop = second.GetPixel(estimate.Right - 8, estimate.Top + 3);
        if (estimateBackdrop.ToArgb() != WindowTheme.Background.ToArgb())
            throw new InvalidDataException("The estimate backdrop does not match the page.");
        using var recording = Capture();
        recording.Save(Path.Combine(evidence, "replay-deck-recording.png"));
        if (UiMotion.Enabled &&
            Enumerable.Range(quality.Left + 12, quality.Width - 24).All(x =>
                off.GetPixel(x, quality.Top + 1) == recording.GetPixel(x, quality.Top + 1)))
            throw new InvalidDataException("Recording did not animate the card border.");
        if (UiMotion.Enabled &&
            Enumerable.Range(record.Left + 12, record.Width - 24).All(x =>
                off.GetPixel(x, record.Top + 3) == recording.GetPixel(x, record.Top + 3)))
            throw new InvalidDataException("Recording did not animate the replay switch border.");
        if (Environment.GetEnvironmentVariable("BREADCLIP_PROFILE_SHIMMER_CADENCE") == "1")
        {
            var selected = dock.Controls.Find("RecordingPresetBalanced", true).Single();
            using var cadence = new PaintCadence(selected);
            var watch = Stopwatch.StartNew();
            await Task.Delay(1600);
            watch.Stop();
            var times = cadence.Frames.Zip(cadence.Frames.Skip(1), (a, b) => Stopwatch.GetElapsedTime(a, b).TotalMilliseconds).Order().ToArray();
            var report = JsonSerializer.Serialize(new
            {
                frames = cadence.Frames.Count, elapsedMs = watch.Elapsed.TotalMilliseconds,
                p95Ms = times.Length == 0 ? 0 : times[(int)((times.Length - 1) * .95)],
                maxMs = times.LastOrDefault()
            });
            File.WriteAllText(Path.Combine(evidence, "quality-shimmer-cadence.json"), report);
            Console.WriteLine("Quality shimmer: " + report);
        }
        dock.SetRecording(false);
        await Task.Delay(540);
        using var stopped = Capture();
        if (Enumerable.Range(quality.Left + 12, quality.Width - 24).Any(x =>
            off.GetPixel(x, quality.Top + 1) != stopped.GetPixel(x, quality.Top + 1)))
            throw new InvalidDataException("The recording border lingered after stopping.");
        qualityChoices.SelectedIndex = 0;
        await Task.Delay(400);
        using var compact = Capture();
        compact.Save(Path.Combine(evidence, "quality-compact.png"));
        qualityChoices.SelectedItem = InstantReplay.Poc.Encoding.RecordingQuality.Qhd;
        fpsChoices.SelectedItem = 240;
        await Task.Delay(180);
        fpsChoices.Items.Remove(240);
        fpsChoices.SelectedItem = 144;
        await Task.Delay(100);
        if (UiMotion.Enabled && rateSlider.StopFraction(3) is <= .75 or >= 1)
            throw new InvalidDataException("The FPS stops did not travel during range adjustment.");
        await Task.Delay(40);
        using var sliding = Capture();
        sliding.Save(Path.Combine(evidence, "quality-slide.png"));
        await Task.Delay(280);
        using var high = Capture();
        high.Save(Path.Combine(evidence, "quality-high.png"));
        fpsChoices.SelectedItem = 60;
        await Task.Delay(220);
        var slider = rateSlider.Controls.OfType<ModernSlider>().Single();
        var readouts = new List<double>();
        var notches = new List<double>();
        var updateFps = typeof(RecorderWindow).GetMethod("UpdateFpsChoices", BindingFlags.Static | BindingFlags.NonPublic)!;
        for (var attempt = 0; attempt < 6; attempt++)
        {
            var expanding = attempt % 2 == 0;
            qualityChoices.SelectedItem = expanding
                ? InstantReplay.Poc.Encoding.RecordingQuality.Balanced
                : InstantReplay.Poc.Encoding.RecordingQuality.Qhd;
            updateFps.Invoke(null, [qualityChoices, fpsChoices, null]);
            readouts.Clear();
            notches.Clear();
            for (var sample = 0; sample < 36; sample++)
            {
                readouts.Add(slider.PresentedFraction ?? slider.DisplayValue / slider.Maximum);
                notches.Add(rateSlider.StopFraction(1));
                if (attempt == 0 && sample is 1 or 5 or 10 or 20)
                {
                    using var shot = Capture();
                    shot.Save(Path.Combine(evidence, $"fps-high-to-balanced-{sample}.png"));
                }
                await Task.Delay(10);
            }
            var expected = expanding ? .25 : 1d / 3;
            if (Math.Abs(readouts[^1] - expected) > .001 ||
                readouts.Zip(readouts.Skip(1)).Concat(notches.Zip(notches.Skip(1)))
                    .Any(pair => expanding ? pair.Second > pair.First + .001 : pair.Second < pair.First - .001))
                throw new InvalidDataException("The FPS thumb reversed direction or jumped on range handoff.");
        }
        Console.WriteLine("PASS six monotonic 60 FPS notch and thumb transitions across High and Balanced.");
        Console.WriteLine("PASS clean tile backgrounds, header alignment, and recording-only perimeter.");
    }

    private static async Task CheckClockLifecycleAsync()
    {
        using var first = new UiMotion(); using var second = new UiMotion();
        var retired = false; var completed = false; var updates = 0;
        first.Start(200, _ => { }, () => retired = true);
        first.Start(100, _ => updates++, () => { completed = true; second.Start(100, _ => { }); });
        await Task.Delay(400);
        if (retired || !completed || updates < 3 || first.Running || second.Running)
            throw new InvalidDataException("Shared motion clock lost retargeting, completion or cleanup.");
        var frames = UiFrameClock.Current;
        var callbacks = (ICollection<Action>)typeof(UiFrameClock).GetField("_callbacks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(frames)!;
        if (callbacks.Count != 0 || (bool)typeof(UiFrameClock).GetField("_precision", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(frames)!)
            throw new InvalidDataException("Idle animation clock retains callbacks or high-resolution wakeups.");
        Console.WriteLine("PASS motion retargeting, nested completion, scrolling cleanup and idle timer-resolution release.");
    }
}
