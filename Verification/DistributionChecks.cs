using System.Reflection;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using InstantReplay.Tray;

internal static class DistributionChecks
{
    private sealed class TourPaintProbe : NativeWindow, IDisposable
    {
        private readonly long _start = System.Diagnostics.Stopwatch.GetTimestamp();
        internal List<double[]> Frames { get; } = [];
        internal TourPaintProbe(Control overlay) => AssignHandle(overlay.Handle);
        protected override void WndProc(ref Message message)
        {
            var paint = message.Msg == 0xF;
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            base.WndProc(ref message);
            if (paint) Frames.Add([System.Diagnostics.Stopwatch.GetElapsedTime(_start, start).TotalMilliseconds,
                System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds]);
        }
        public void Dispose() => ReleaseHandle();
    }

    internal static void State()
    {
        using var fixture = new Fixture(); var root = fixture.Root;
        var preferences = Path.Combine(root, "settings.json");
        void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
        Require(FirstRunState.NeedsSetup(root) && !FirstRunState.RecordOnLaunch(root), "New installation records before setup.");
        RecorderPreferences.Save(preferences, 30, false);
        Require(!FirstRunState.NeedsSetup(root) && FirstRunState.RecordOnLaunch(root), "Existing user startup changed.");
        Require(FirstRunState.Begin(root) && !FirstRunState.Begin(root), "Resuming setup replayed the first-launch splash.");
        Require(FirstRunState.NeedsSetup(root) && !FirstRunState.RecordOnLaunch(root), "Partial preferences bypass setup.");
        FirstRunState.Complete(root, false);
        Require(!FirstRunState.NeedsSetup(root) && !FirstRunState.RecordOnLaunch(root), "Library-only choice lost.");
        FirstRunState.Complete(root, true);
        Require(FirstRunState.RecordOnLaunch(root), "Recording-on-open choice lost.");
        foreach (var bad in new[] { "{", "null", "{}", "{\"Version\":2,\"Completed\":true,\"RecordOnLaunch\":true}", new string(' ', 1025) })
        {
            File.WriteAllText(Path.Combine(root, FirstRunState.FileName), bad);
            Require(FirstRunState.NeedsSetup(root) && !FirstRunState.RecordOnLaunch(root), "Corrupt setup enabled recording.");
        }
        FirstRunState.Begin(root);
        using (var locked = new FileStream(Path.Combine(root, FirstRunState.FileName), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            try { FirstRunState.Complete(root, true); throw new InvalidDataException("Locked setup save accepted."); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        Require(FirstRunState.NeedsSetup(root) && !FirstRunState.RecordOnLaunch(root), "Failed save enabled capture.");
        Require(!Directory.EnumerateFiles(root, "*.tmp").Any(), "Failed save left temporary data.");
        var log = new JsonLog(TextWriter.Null);
        RecorderPreferences.Save(preferences, 30, false, displayName: "DISPLAY-test");
        RecorderPreferences.Save(preferences, 60, false);
        Require(RecorderPreferences.LoadDisplayName(preferences, log) == "DISPLAY-test", "Display lost on settings update.");
        var original = File.ReadAllText(preferences);
        try { RecorderPreferences.Save(preferences, 30, false, displayName: "bad\nname"); throw new InvalidDataException("Invalid display accepted."); }
        catch (ArgumentException) { }
        Require(File.ReadAllText(preferences) == original, "Invalid display changed preferences.");
    }

    internal static async Task ProbeAsync(string executable)
    {
        var report = await SystemCompatibility.CheckAsync(CancellationToken.None, executable);
        if (!report.CanRecord || report.Checks.Count < 3) throw new InvalidDataException(System.Text.Json.JsonSerializer.Serialize(report));
        Console.WriteLine("PASS isolated generated-video encode/decode: " + report.Gpu + " / " + report.Encoder);
        var missing = await SystemCompatibility.CheckAsync(CancellationToken.None, executable + ".missing");
        if (missing.CanRecord) throw new InvalidDataException("Missing probe executable enabled recording.");
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        try { await SystemCompatibility.CheckAsync(cancelled.Token, executable); throw new InvalidDataException("Pre-cancelled probe started."); }
        catch (OperationCanceledException) { }
        Console.WriteLine("PASS missing worker and cancelled check keep recording off.");
        var worker = Path.Combine(AppContext.BaseDirectory, "BufferChecks.exe");
        var before = System.Diagnostics.Process.GetProcessesByName("BufferChecks").Select(process => { using (process) return process.Id; }).ToHashSet();
        using var stopping = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        try { await SystemCompatibility.CheckAsync(stopping.Token, worker); throw new InvalidDataException("Running probe ignored cancellation."); }
        catch (OperationCanceledException) { }
        var timeout = await SystemCompatibility.CheckAsync(CancellationToken.None, worker);
        if (timeout.CanRecord || !timeout.Checks.Any(check => check.Detail.Contains("timed out"))) throw new InvalidDataException("Hung worker did not time out safely.");
        if (System.Diagnostics.Process.GetProcessesByName("BufferChecks").Any(process => { using (process) return !before.Contains(process.Id); }))
            throw new InvalidDataException("Probe cancellation left its child running.");
        Console.WriteLine("PASS running probe cancellation, 30-second timeout and child cleanup.");
    }

    internal static Task WelcomeAsync(string evidence)
    {
        if (Directory.Exists(evidence)) throw new IOException("Choose a new evidence directory.");
        Directory.CreateDirectory(evidence);
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Exception? failure = null;
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles();
                using var fixture = new Fixture(); FirstRunState.Begin(fixture.Root);
                var secondary = Screen.AllScreens.FirstOrDefault(screen => !screen.Primary)
                    ?? throw new InvalidOperationException("Onboarding QA requires a secondary display.");
                var area = secondary.WorkingArea;
                void Place(Form form)
                {
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(area.Left + 18, area.Top + 30);
                }
                using var window = new WelcomeDialog(fixture.Root) { TopMost = true };
                Place(window);
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                T Field<T>(string name) => (T)typeof(WelcomeDialog).GetField(name, flags)!.GetValue(window)!;
                async Task Step(int step) => await (Task)typeof(WelcomeDialog).GetMethod("ShowStepAsync", flags)!.Invoke(window, [step])!;
                void CaptureSetup(string path)
                {
                    window.Update();
                    var bounds = TransitionSurface.VisibleWindowBounds(window);
                    if (!area.Contains(bounds)) throw new InvalidDataException("Setup capture crossed the secondary display.");
                    using var image = new Bitmap(bounds.Width, bounds.Height);
                    using var graphics = Graphics.FromImage(image);
                    graphics.CopyFromScreen(bounds.Location, Point.Empty, image.Size);
                    image.Save(path);
                }
                window.Shown += async (_, _) =>
                {
                    try
                    {
                        await Task.Delay(200);
                        if (WindowTheme.ActivePresetName != "Night toast") throw new InvalidDataException("First-run setup did not open in Night toast.");
                        if (Field<CheckBox>("_mic").Checked || File.Exists(Path.Combine(fixture.Root, "settings.json")))
                            throw new InvalidDataException("New setup enabled microphone or wrote settings early.");
                        typeof(WelcomeDialog).GetField("_report", flags)!.SetValue(window,
                            new CompatibilityReport(false, "Test GPU", "Unavailable", [new("Hardware video", false, "Test unsupported encoder")]));
                        Field<CheckBox>("_start").Checked = false;
                        var windowsStartup = window.Controls.Find("SetupWindowsStartup", true).OfType<CheckBox>().Single();
                        if (!windowsStartup.Checked) throw new InvalidDataException("First-run Windows startup is not preselected.");
                        windowsStartup.Checked = false;
                        typeof(WelcomeDialog).GetField("_binding", flags)!.SetValue(window, new ReplayShortcut((uint)Keys.F12, 1u | 2u | 4u));
                        for (var step = 0; step < 12; step++)
                        {
                            if (step > 0) await Step(step);
                            await Task.Delay(100);
                            CaptureSetup(Path.Combine(evidence, $"setup-{step + 1}.png"));
                        }
                        await Step(1);
                        var themes = Field<ThemePresetPicker>("_themes");
                        if (Environment.GetEnvironmentVariable("BREADCLIP_SETUP_THEME_MATRIX") == "1")
                        {
                            foreach (var preset in new[] { "Breadify", "Blurple Night", "Matcha", "Daylight", "OLED" })
                            {
                                await Step(1);
                                themes.Controls.OfType<Button>().Single(button => button.Text.StartsWith(preset + ",")).PerformClick();
                                var themed = Path.Combine(evidence, preset);
                                Directory.CreateDirectory(themed);
                                var size = window.ClientSize;
                                for (var step = 0; step < 12; step++)
                                {
                                    await Step(step);
                                    if (WindowTheme.ActivePresetName != preset || window.ClientSize != size)
                                        throw new InvalidDataException($"Theme {preset} did not persist through setup step {step + 1}.");
                                    await Task.Delay(130);
                                    CaptureSetup(Path.Combine(themed, $"setup-{step + 1}.png"));
                                }
                            }
                            await Step(1);
                        }
                        themes.Controls.OfType<Button>().Single(button => button.Text.StartsWith("Daylight,")).PerformClick();
                        if (!WindowTheme.Light) throw new InvalidDataException("Selecting a theme did not preview it.");

                        await Step(4);
                        var monitors = Field<DisplaySelectionPanel>("_monitors");
                        var toggles = monitors.Controls.Find("DisplayMap", true).Single().Controls.OfType<Button>().ToArray();
                        foreach (var toggle in toggles)
                        {
                            var beforeCount = monitors.SelectedDisplays.Length;
                            toggle.PerformClick();
                            if (beforeCount == monitors.SelectedDisplays.Length)
                                throw new InvalidDataException("The display diagram did not select a monitor.");
                            toggle.PerformClick();
                        }
                        var extra = toggles.FirstOrDefault(toggle => !((RoundedButton)toggle).Emphasized);
                        extra?.PerformClick();

                        await Step(5);
                        window.Controls.Find("RecordingQualityUhd", true).OfType<Button>().Single().PerformClick();
                        if (Field<ComboBox>("_fps").Items.OfType<int>().Any(rate => rate > 60))
                            throw new InvalidDataException("The 4K profile offered an unsupported frame rate.");

                        await Step(7);
                        Field<ComboBox>("_durationStops").SelectedIndex = RecorderWindow.Durations.Length;
                        Field<NumericUpDown>("_duration").Value = 125;
                        await Step(6);
                        var fps = Field<ComboBox>("_fps");
                        var slider = window.Controls.Find("SetupFpsSlider", true).Single().Controls.OfType<TrackBar>().Single();
                        slider.Value = fps.Items.Count - 1;
                        var chosenRate = (int)fps.Items[^1]!;
                        if (!Equals(fps.SelectedItem, chosenRate)) throw new InvalidDataException("Setup frame-rate slider did not change the chosen rate.");
                        await Step(8);
                        var input = Field<ComboBox>("_input");
                        if (!Equals(input.SelectedItem, "No microphone")) throw new InvalidDataException("Setup did not retain the microphone-off choice.");
                        await Step(9);
                        var shortcut = Field<ShortcutInput>("_shortcut");
                        typeof(ShortcutInput).GetMethod("OnKeyDown", flags)!.Invoke(shortcut,
                            [new KeyEventArgs(Keys.Control | Keys.Alt | Keys.Shift | Keys.F12)]);
                        var chosenShortcut = new ReplayShortcut((uint)Keys.F12, 1u | 2u | 4u);
                        if (shortcut.Text != chosenShortcut.Name) throw new InvalidDataException("Setup shortcut did not record the binding.");
                        await Step(10);
                        var chosenFolder = Directory.CreateDirectory(Path.Combine(fixture.Root, "Tour QA Clips")).FullName;
                        using (var picker = ClipFolderPicker.Create(chosenFolder))
                            if (!picker.AutoUpgradeEnabled || picker.SelectedPath != chosenFolder)
                                throw new InvalidDataException("Setup did not use the native folder picker configuration.");
                        Field<TextBox>("_folder").Text = chosenFolder;
                        if (Field<TextBox>("_folder").Text != chosenFolder)
                            throw new InvalidDataException("Setup did not adopt the chosen clips folder.");
                        await Step(11);
                        if (Field<NumericUpDown>("_duration").Value != 125)
                            throw new InvalidDataException("Back navigation lost replay duration.");
                        window.ClientSize = new Size(620, 620);
                        foreach (var step in new[] { 4, 5 })
                        {
                            await Step(step);
                            var page = Field<SmoothPanel[]>("_pages")[step];
                            if (page.VerticalScroll.Visible || page.HorizontalScroll.Visible)
                                throw new InvalidDataException($"Setup step {step} required scrolling at the compact size.");
                            var options = step == 4 ? window.Controls.Find("DisplayMap", true).Single().Controls.OfType<Button>()
                                : window.Controls.Find("RecordingQualityPicker", true).Single().Controls.Find("RecordingQualityUhd", true).OfType<Button>();
                            foreach (var option in options)
                                if (!page.ClientRectangle.Contains(page.RectangleToClient(option.RectangleToScreen(option.ClientRectangle))))
                                    throw new InvalidDataException($"Setup option {option.Text} was clipped.");
                            using var compactOption = new Bitmap(window.Width, window.Height);
                            window.DrawToBitmap(compactOption, new Rectangle(Point.Empty, compactOption.Size));
                            compactOption.Save(Path.Combine(evidence, $"setup-compact-step-{step}.png"));
                        }
                        await Step(11);
                        var editDuration = window.Controls.Find("SetupEdit7", true).OfType<Button>().Single();
                        var previousEstimate = Field<Label>("_finalEstimate").Text;
                        editDuration.PerformClick();
                        var popup = Field<CaptureOptionsDropdown>("_editPopup");
                        var duration = Field<NumericUpDown>("_duration");
                        var host = popup?.Items.OfType<ToolStripControlHost>().SingleOrDefault()?.Control;
                        if (popup is not { Visible: true } || host is null ||
                            !host.Controls.Find(duration.Name, true).Contains(duration))
                            throw new InvalidDataException("The replay length editor did not open in its summary dropdown.");
                        duration.Value = duration.Value == 135 ? 145 : 135;
                        popup.Close();
                        if (Field<Label>("_finalEstimate").Text == previousEstimate)
                            throw new InvalidDataException("Editing the replay length from the summary did not refresh the estimate.");
                        Field<NumericUpDown>("_duration").Value = 125;
                        var next = Field<Button>("_next");
                        var nextBounds = window.RectangleToClient(next.RectangleToScreen(next.ClientRectangle));
                        if (!window.ClientRectangle.Contains(nextBounds)) throw new InvalidDataException("Setup action clipped in compact window.");
                        foreach (var action in next.Parent!.Controls.OfType<Button>().Where(button => button.Visible))
                            if (!next.Parent.ClientRectangle.Contains(action.Bounds))
                                throw new InvalidDataException($"Setup footer clipped {action.Text}.");
                        using (var compact = new Bitmap(window.Width, window.Height))
                        { window.DrawToBitmap(compact, new Rectangle(Point.Empty, compact.Size)); compact.Save(Path.Combine(evidence, "setup-compact.png")); }
                        var folder = Field<TextBox>("_folder");
                        var validPath = folder.Text;
                        folder.Text = "relative-folder";
                        await (Task)typeof(WelcomeDialog).GetMethod("NextAsync", flags)!.Invoke(window, null)!;
                        if (!FirstRunState.NeedsSetup(fixture.Root) || !Field<Label>("_error").Text.Contains("full Windows path"))
                            throw new InvalidDataException("An invalid destination completed setup.");
                        folder.Text = validPath;
                        await (Task)typeof(WelcomeDialog).GetMethod("NextAsync", flags)!.Invoke(window, null)!;
                        if (!window.WantsTour || FirstRunState.NeedsSetup(fixture.Root) || FirstRunState.RecordOnLaunch(fixture.Root))
                            throw new InvalidDataException("Library-only setup did not complete safely: " + Field<Label>("_error").Text);
                        var savedAppearance = AppearancePreferences.Load(fixture.Root, new JsonLog(TextWriter.Null));
                        if (!AppearancePresets.Themes.Single(theme => theme.Name == "Daylight").Matches(savedAppearance))
                            throw new InvalidDataException("Setup did not save the selected theme.");
                        if (!FirstRunState.IsTourPending(fixture.Root))
                            throw new InvalidDataException("Setup did not save the required first-run tour.");
                        var savedPreferences = Path.Combine(fixture.Root, "settings.json");
                        var savedLog = new JsonLog(TextWriter.Null);
                        if (RecorderPreferences.LoadFrameRate(savedPreferences, savedLog) != chosenRate ||
                            RecorderPreferences.LoadShortcut(savedPreferences, savedLog) != chosenShortcut ||
                            RecorderPreferences.LoadClipsDirectory(savedPreferences, savedLog) != chosenFolder)
                            throw new InvalidDataException("Setup did not persist the selected frame rate, shortcut, or folder.");
                        var selected = Field<DisplaySelectionPanel>("_monitors").SelectedDisplays.Select(display => display.Name);
                        if (!RecorderPreferences.LoadDisplayNames(Path.Combine(fixture.Root, "settings.json"), new JsonLog(TextWriter.Null)).SequenceEqual(selected))
                            throw new InvalidDataException("Setup did not save all selected displays.");
                        if (RecorderPreferences.LoadMicrophone(Path.Combine(fixture.Root, "settings.json"), new JsonLog(TextWriter.Null)))
                            throw new InvalidDataException("Finishing setup enabled microphone.");
                        if (RecorderPreferences.LoadReplaySeconds(Path.Combine(fixture.Root, "settings.json"), new JsonLog(TextWriter.Null)) != 125)
                            throw new InvalidDataException("Setup replay duration did not reach recorder preferences.");
                    }
                    catch (Exception error) { failure = error; window.Close(); }
                };
                window.ShowDialog(); if (failure is not null) throw failure;
                using (var cancelled = new Fixture())
                {
                    FirstRunState.Begin(cancelled.Root); using var cancelWindow = new WelcomeDialog(cancelled.Root);
                    Place(cancelWindow);
                    cancelWindow.Shown += (_, _) => cancelWindow.Close(); cancelWindow.ShowDialog();
                    FirstRunState.SaveDraft(cancelled.Root, new(3, null, 0, 30, 125, false, null, cancelled.Root, 83, 1, false));
                    FirstRunState.Begin(cancelled.Root);
                    using var resumed = new WelcomeDialog(cancelled.Root);
                    if ((int)typeof(WelcomeDialog).GetField("_step", flags)!.GetValue(resumed)! != 4 ||
                        ((NumericUpDown)typeof(WelcomeDialog).GetField("_duration", flags)!.GetValue(resumed)!).Value != 125)
                        throw new InvalidDataException("Interrupted setup did not restore progress.");
                    if (!FirstRunState.NeedsSetup(cancelled.Root) || FirstRunState.RecordOnLaunch(cancelled.Root)) throw new InvalidDataException("Cancel bypassed setup.");
                }
                using (var skipped = new Fixture())
                {
                    FirstRunState.Begin(skipped.Root);
                    using var skipWindow = new WelcomeDialog(skipped.Root);
                    Place(skipWindow);
                    skipWindow.Shown += (_, _) => typeof(WelcomeDialog).GetMethod("Skip", flags)!.Invoke(skipWindow, null);
                    if (skipWindow.ShowDialog() != DialogResult.OK || FirstRunState.NeedsSetup(skipped.Root) ||
                        FirstRunState.RecordOnLaunch(skipped.Root) || RecorderPreferences.LoadMicrophone(
                            Path.Combine(skipped.Root, "settings.json"), new JsonLog(TextWriter.Null)))
                        throw new InvalidDataException("Skip Setup did not preserve safe defaults.");
                }
                var libraryDirectory = Path.Combine(evidence, "library-only");
                RecorderPreferences.Save(Path.Combine(libraryDirectory, "settings.json"), 30, captureMicrophone: false);
                using var context = new TrayApplicationContext(libraryDirectory, enableEdgeTab: false, startRecording: false);
                using var library = new RecorderWindow(context);
                Place(library);
                library.Show();
                library.BeginInvoke(async () =>
                {
                    try
                    {
                        await Task.Delay(700);
                        if (context.IsRecording) throw new InvalidDataException("Library-only startup began capture.");
                        context.SetRecordOnLaunch(true); context.SetRecordOnLaunch(false);
                        if (context.RecordOnLaunch) throw new InvalidDataException("Startup setting failed to persist.");
                        using var tour = new WelcomeDialog(context.AppDirectory, context);
                        Place(tour);
                        var before = File.ReadAllText(Path.Combine(context.AppDirectory, FirstRunState.FileName));
                        Exception? reviewFailure = null;
                        var originalLength = context.ReplaySeconds;
                        tour.Shown += async (_, _) =>
                        {
                            try
                            {
                                async Task ReviewStep(int step) => await (Task)typeof(WelcomeDialog).GetMethod("ShowStepAsync", flags)!.Invoke(tour, [step])!;
                                await ReviewStep(7);
                                var dial = tour.Controls.Find("ReplayDurationDial", true).OfType<RecordingDurationDial>().Single();
                                dial.Step(1);
                                await ReviewStep(11);
                                tour.Controls.Find("SetupWindowsStartup", true).OfType<CheckBox>().Single().Checked = WindowsStartup.IsEnabled(context.AppDirectory);
                                await (Task)typeof(WelcomeDialog).GetMethod("NextAsync", flags)!.Invoke(tour, null)!;
                                if (tour.DialogResult != DialogResult.OK || context.ReplaySeconds == originalLength ||
                                    RecorderPreferences.LoadReplaySeconds(Path.Combine(context.AppDirectory, "settings.json"), new JsonLog(TextWriter.Null)) != context.ReplaySeconds)
                                    throw new InvalidDataException("Review setup did not apply and persist the new replay length. " +
                                        ((Label)typeof(WelcomeDialog).GetField("_error", flags)!.GetValue(tour)!).Text);
                            }
                            catch (Exception error) { reviewFailure = error; tour.Close(); }
                        };
                        tour.ShowDialog(library);
                        if (reviewFailure is not null) throw reviewFailure;
                        await library.StartOnboardingTourAsync();
                        var overlay = library.Controls.Find("OnboardingTour", true).Single();
                        await Task.Delay(240);
                        using (var tourShot = new Bitmap(library.Width, library.Height))
                        {
                            using var graphics = Graphics.FromImage(tourShot);
                            graphics.CopyFromScreen(library.Location, Point.Empty, library.Size);
                            tourShot.Save(Path.Combine(evidence, "setup-tour.png"));
                        }
                        overlay.Controls[0].Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<Button>()
                            .Single(button => button.Text == "Skip tour").PerformClick();
                        if (library.Controls.Find("OnboardingTour", true).Length != 0) throw new InvalidDataException("The tour did not dismiss.");
                        if (File.ReadAllText(Path.Combine(context.AppDirectory, FirstRunState.FileName)) != before) throw new InvalidDataException("Tour changed startup preference.");
                        FirstRunState.Complete(context.AppDirectory, false, tourPending: true);
                        await library.StartOnboardingTourAsync(required: true);
                        var required = library.Controls.Find("OnboardingTour", true).Single();
                        static Button Action(Control tour, string label) => tour.Controls[0].Controls.OfType<FlowLayoutPanel>()
                            .Single().Controls.OfType<Button>().Single(button => button.Text == label);
                        async Task<Control> WaitForTour(string title)
                        {
                            var deadline = DateTime.UtcNow.AddSeconds(20);
                            while (DateTime.UtcNow < deadline)
                            {
                                var tour = library.Controls.Find("OnboardingTour", true).SingleOrDefault();
                                if (tour is not null && tour.Controls[0].Controls.OfType<Label>().Any(label => label.Text == title))
                                {
                                    var motion = (UiMotion)tour.GetType().GetField("_motion", flags)!.GetValue(tour)!;
                                    while (motion.Running && DateTime.UtcNow < deadline) await Task.Delay(16);
                                    await Task.Delay(90);
                                    return tour;
                                }
                                await Task.Delay(40);
                            }
                            throw new InvalidDataException($"The tour did not reach {title}.");
                        }
                        async Task ClickSpot(Control tour)
                        {
                            var type = tour.GetType();
                            var spot = (RectangleF)type.GetField("_spot", flags)!.GetValue(tour)!;
                            var camera = (RectangleF)type.GetField("_camera", flags)!.GetValue(tour)!;
                            var hit = (RectangleF)type.GetMethod("Project", flags)!.Invoke(tour, [spot, camera])!;
                            type.GetMethod("OnMouseClick", flags)!.Invoke(tour,
                                [new MouseEventArgs(MouseButtons.Left, 1, (int)(hit.Left + hit.Width / 2), (int)(hit.Top + hit.Height / 2), 0)]);
                            await Task.Delay(80);
                        }
                        void CaptureTour(string name)
                        {
                            using var shot = new Bitmap(library.Width, library.Height);
                            using var graphics = Graphics.FromImage(shot);
                            graphics.CopyFromScreen(library.Location, Point.Empty, library.Size);
                            shot.Save(Path.Combine(evidence, name + ".png"));
                        }
                        if (Action(required, "Skip tour").Visible)
                            throw new InvalidDataException("The required tour exposed a skip action.");
                        library.Width -= 12;
                        if (required.IsDisposed) throw new InvalidDataException("Resizing dismissed the required tour.");
                        required = await WaitForTour("Replay controls");
                        using (var paints = new TourPaintProbe(required.Controls.Find("TourCanvas", true).SingleOrDefault() ?? required))
                        {
                            Action(required, "Next").PerformClick();
                            required = await WaitForTour("Save a replay");
                            File.WriteAllText(Path.Combine(evidence, "tour-pacing.json"),
                                System.Text.Json.JsonSerializer.Serialize(paints.Frames));
                        }
                        Action(required, "Next").PerformClick();
                        required = await WaitForTour("Open Clips");
                        CaptureTour("tour-open-clips");
                        await ClickSpot(required);
                        required = await WaitForTour("Find a clip");
                        var sample = library.Gallery.Clips.Single();
                        if (!File.Exists(sample.Path) || !sample.Name.Contains("(sample)") ||
                            Path.GetDirectoryName(sample.Path) == context.ClipsDirectory)
                            throw new InvalidDataException("The tour sample leaked into the user's library.");
                        Action(required, "Next").PerformClick();
                        required = await WaitForTour("Open the sample clip");
                        if (library.Gallery.VisibleClipBounds(sample) is not { Height: >= 120 })
                            throw new InvalidDataException("The tour sample thumbnail is clipped.");
                        CaptureTour("tour-sample");
                        var route = (UiTransition)typeof(RecorderWindow).GetField("_transition", flags)!.GetValue(library)!;
                        var inspector = (Control)typeof(RecorderWindow).GetField("_inspectorHost", flags)!.GetValue(library)!;
                        var widths = new List<int>();
                        void NoteEditorFrame(object? sender, EventArgs args)
                        {
                            if (route.Kind == NavigationMotion.OpenClip && route.Entering) widths.Add(inspector.Width);
                        }
                        route.FramePresented += NoteEditorFrame;
                        try
                        {
                            await ClickSpot(required);
                            required = await WaitForTour("Trim the video");
                        }
                        finally { route.FramePresented -= NoteEditorFrame; }
                        if (UiMotion.Enabled && (widths.Count < 2 || widths.Any(width => width != inspector.Width)))
                            throw new InvalidDataException("The edit pane resized after the sample editor began to reveal.");
                        File.WriteAllText(Path.Combine(evidence, "tour-inspector-widths.json"),
                            System.Text.Json.JsonSerializer.Serialize(new { frames = widths, final = inspector.Width }));
                        CaptureTour("tour-trim");
                        Action(required, "Next").PerformClick();
                        var editor = (PreviewEditor)typeof(RecorderWindow).GetField("_editor", flags)!.GetValue(library)!;
                        foreach (var (section, title) in new[] { (ClipToolSection.Video, "Video tools"),
                            (ClipToolSection.Audio, "Audio tools"), (ClipToolSection.Captions, "Caption tools") })
                        {
                            required = await WaitForTour(title);
                            if (editor.SelectedSection != (int)section)
                                throw new InvalidDataException($"Tour did not open the {section} tab.");
                            CaptureTour("tour-" + section.ToString().ToLowerInvariant());
                            Action(required, "Next").PerformClick();
                        }
                        required = await WaitForTour("Save edited clip");
                        CaptureTour("tour-save");
                        Action(required, "Next").PerformClick();
                        required = await WaitForTour("Compress Clip");
                        CaptureTour("tour-compress");
                        Action(required, "Next").PerformClick();
                        required = await WaitForTour("Share to Discord");
                        CaptureTour("tour-share");
                        Action(required, "Done").PerformClick();
                        var cleanupDeadline = DateTime.UtcNow.AddSeconds(4);
                        while (File.Exists(sample.Path) && DateTime.UtcNow < cleanupDeadline) await Task.Delay(30);
                        if (FirstRunState.IsTourPending(context.AppDirectory) || !required.IsDisposed || File.Exists(sample.Path)
                            || library.Gallery.Clips.Any(clip => clip.Path == sample.Path))
                            throw new InvalidDataException("Finishing the tour did not clear its state and sample.");
                        if (!ReferenceEquals(typeof(RecorderWindow).GetField("_activePage", flags)!.GetValue(library),
                            typeof(RecorderWindow).GetField("_dashboard", flags)!.GetValue(library)))
                            throw new InvalidDataException("Finishing the tour did not return to Home.");
                        Directory.CreateDirectory(context.ClipsDirectory);
                        var fixturePath = Path.Combine(context.ClipsDirectory, "Tab motion sample.mp4");
                        using (var fixtureVideo = typeof(RecorderWindow).Assembly.GetManifestResourceStream("InstantReplay.Tray.Assets.tour-sample.mp4")!)
                        using (var file = File.Create(fixturePath)) fixtureVideo.CopyTo(file);
                        await library.RefreshClipsAsync();
                        library.OpenClip(library.Gallery.Clips.Single());
                        await library.PreviewLoad;
                        var toggle = library.Controls.Find("ToggleInspector", true).OfType<Button>().Single();
                        // Tools change without motion while the pane is hidden.
                        if (!library.InspectorExpanded) library.ToggleInspector();
                        await Task.Delay(30);
                        await route.Completion;
                        var tabMotion = (UiTransition)typeof(PreviewEditor).GetField("_sectionMotion", flags)!.GetValue(editor)!;
                        var frames = new List<long>();
                        var accelerated = false;
                        void NoteTabFrame(object? sender, EventArgs args)
                        {
                            if (tabMotion.Kind != NavigationMotion.ToolPage || !tabMotion.Entering) return;
                            frames.Add(System.Diagnostics.Stopwatch.GetTimestamp());
                            accelerated |= tabMotion.AcceleratedExpansion;
                        }
                        tabMotion.FramePresented += NoteTabFrame;
                        try
                        {
                            await editor.ShowSectionAsync((int)ClipToolSection.Audio);
                            var captions = editor.ShowSectionAsync((int)ClipToolSection.Captions);
                            await Task.Delay(40);
                            var video = editor.ShowSectionAsync((int)ClipToolSection.Video);
                            await Task.WhenAll(captions, video);
                        }
                        finally { tabMotion.FramePresented -= NoteTabFrame; }
                        if (editor.SelectedSection != (int)ClipToolSection.Video || UiMotion.Enabled && frames.Count < 2)
                            throw new InvalidDataException($"Rapid editor tab navigation did not land on Video: section {editor.SelectedSection}, {frames.Count} frames, pane {library.InspectorExpanded}.");
                        File.WriteAllText(Path.Combine(evidence, "editor-tab-pacing.json"),
                            System.Text.Json.JsonSerializer.Serialize(new { accelerated, frames }));
                    }
                    catch (Exception error) { failure = error; }
                    finally { await context.ExitAsync(); }
                });
                Application.Run(context);
            }
            catch (Exception error) { failure = error; }
            finally { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
            if (failure is null) completed.TrySetResult(); else completed.TrySetException(failure);
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return completed.Task.WaitAsync(TimeSpan.FromMinutes(2));
    }
}
