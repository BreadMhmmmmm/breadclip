using System.Drawing;
using System.Diagnostics;
using System.Reflection;
using System.Windows.Forms;
using InstantReplay.Tray;

internal static class ScalingRegressionChecks
{
    private static void Check(bool cond, string message) { if (!cond) throw new InvalidDataException(message); }

    internal static Task VisualProofAsync(string sourceMp4, string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                var appDir = Path.Combine(outputDir, "_fixture");
                Directory.CreateDirectory(appDir);
                var audit = Environment.GetEnvironmentVariable("BREADCLIP_PRE_RELEASE_UI") == "1";
                if (audit)
                {
                    var work = Screen.PrimaryScreen!.WorkingArea;
                    File.WriteAllText(Path.Combine(appDir, "window.json"),
                        System.Text.Json.JsonSerializer.Serialize(new
                        {
                            Bounds = new Rectangle(work.Left + 24, work.Top + 24, 1280, 960),
                            Maximized = false,
                            Opened = Array.Empty<string>()
                        }));
                }
                using var context = new TrayApplicationContext(appDir, enableEdgeTab: false, startRecording: false);
                if (File.Exists(sourceMp4))
                {
                    var sampleDest = Path.Combine(context.ClipsDirectory, "Replay-sample.mp4");
                    if (!File.Exists(sampleDest)) File.Copy(sourceMp4, sampleDest);
                }
                context.ShowWindow();
                var window = Application.OpenForms.OfType<RecorderWindow>().Single();
                window.BeginInvoke(async () =>
                {
                    try
                    {
                        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                        T Field<T>(string name) => (T)typeof(RecorderWindow).GetField(name, flags)!.GetValue(window)!;
                        async Task Settle()
                        {
                            await Task.Delay(250);
                            await Field<UiTransition>("_transition").Completion.WaitAsync(TimeSpan.FromSeconds(5));
                            Application.DoEvents();
                            await Task.Delay(120);
                        }
                        async Task NavigateTo(Control page)
                        {
                            var navigate = typeof(RecorderWindow).GetMethod("Navigate", flags)!;
                            await ((Task)navigate.Invoke(window, [page, true, false, null])!).WaitAsync(TimeSpan.FromSeconds(8));
                            await Settle();
                        }
                        void SetViewport(int w, int h)
                        {
                            window.WindowState = FormWindowState.Normal;
                            window.FormBorderStyle = FormBorderStyle.None;
                            window.MinimumSize = Size.Empty;
                            window.MaximumSize = Size.Empty;
                            window.SetBounds(0, 0, w, h);
                            window.PerformLayout();
                            typeof(RecorderWindow).GetMethod("LayoutShell", flags)!.Invoke(window, [false]);
                            window.PerformLayout();
                            Application.DoEvents();
                        }
                        void Capture(string name)
                        {
                            using var bmp = new Bitmap(window.Width, window.Height);
                            window.DrawToBitmap(bmp, new Rectangle(Point.Empty, bmp.Size));
                            bmp.Save(Path.Combine(outputDir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                        }
                        void CheckCompactSettingsIcon()
                        {
                            var status = Field<RecorderStatusBar>("_shellStatus");
                            var icon = status.SettingsButtonBounds;
                            Check(icon.Left >= 0 && icon.Top >= 0 && icon.Right <= status.ClientSize.Width && icon.Bottom <= status.ClientSize.Height,
                                $"The compact status-bar Settings icon is clipped at {window.ClientSize.Width}x{window.ClientSize.Height}: {icon} in {status.ClientSize}.");
                            Check(icon.Width >= UiScale.Px(28, 24),
                                $"The compact status-bar Settings icon is too narrow at {window.ClientSize.Width}x{window.ClientSize.Height}: {icon.Width}px.");
                        }

                        var resizeSamples = new List<double>();
                        void ResizeTo(int w, int h)
                        {
                            var timer = Stopwatch.StartNew();
                            SetViewport(w, h);
                            timer.Stop();
                            resizeSamples.Add(timer.Elapsed.TotalMilliseconds);
                        }
                        void ResizeContinuously((int W, int H) from, (int W, int H) to, int steps)
                        {
                            for (var i = 1; i <= steps; i++)
                            {
                                var t = i / (double)steps;
                                ResizeTo((int)Math.Round(from.W + (to.W - from.W) * t),
                                    (int)Math.Round(from.H + (to.H - from.H) * t));
                            }
                        }

                        var dashboard = Field<DashboardView>("_dashboard");
                        await dashboard.PrepareVisibleAsync(waitForCompletion: true);
                        await Settle();
                        if (audit)
                        {
                            Check(window.WindowState == FormWindowState.Normal &&
                                Screen.FromControl(window).WorkingArea.Contains(window.Bounds),
                                "A saved normal window did not reopen inside the monitor work area.");
                            Capture("restored-window");
                        }

                        File.WriteAllText(Path.Combine(outputDir, "main-window-minimum.txt"), window.MinimumSize.ToString());

                        // Exact requested logical client sizes, including short, narrow, and portrait windows.
                        var viewports = new[]
                        {
                            ("1920x1080", 1920, 1080), ("1600x900", 1600, 900),
                            ("1280x800", 1280, 800), ("1200x700", 1200, 700),
                            ("1024x768", 1024, 768), ("960x1080", 960, 1080),
                            ("960x700-minimum", 960, 700), ("800x600", 800, 600),
                            ("1094x939-user-minimum", 1094, 939)
                        };
                        foreach (var (label, w, h) in viewports)
                        {
                            ResizeTo(w, h);
                            await Settle();
                            if (w <= 1024 && h <= 768) CheckCompactSettingsIcon();
                            Capture($"home-{label}");
                        }

                        // Resize through Snap-like widths and restore sizes without pausing the layout path.
                        var resizePath = new[] { (1920, 1080), (960, 1080), (1280, 800), (800, 600), (1600, 900), (1920, 1080) };
                        for (var i = 1; i < resizePath.Length; i++)
                            ResizeContinuously(resizePath[i - 1], resizePath[i], 24);
                        var orderedResize = resizeSamples.Order().ToArray();
                        var resizeReport = new
                        {
                            count = resizeSamples.Count,
                            p50Ms = orderedResize[orderedResize.Length / 2],
                            p95Ms = orderedResize[(int)Math.Ceiling(orderedResize.Length * .95) - 1],
                            maxMs = resizeSamples.Max(),
                            samplesMs = resizeSamples
                        };
                        File.WriteAllText(Path.Combine(outputDir, "resize-timings.json"),
                            System.Text.Json.JsonSerializer.Serialize(resizeReport, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));

                        // Exercise the library at every target size.
                        Field<Button>("_clipsNav").PerformClick();
                        foreach (var (label, w, h) in viewports)
                        {
                            ResizeTo(w, h); await Settle(); Capture($"clips-{label}");
                        }

                        // Dense settings and Customisation surfaces at representative compact and portrait sizes.
                        Field<Button>("_settingsNav").PerformClick();
                        foreach (var (label, w, h) in new[] { viewports[4], viewports[5], viewports[6], viewports[7] })
                        {
                            ResizeTo(w, h); await Settle(); Capture($"settings-{label}");
                        }

                        Field<Button>("_customisationNav").PerformClick();
                        foreach (var (label, w, h) in new[] { viewports[4], viewports[5], viewports[6], viewports[7] })
                        {
                            ResizeTo(w, h); await Settle(); Capture($"customisation-{label}");
                        }

                        if (File.Exists(sourceMp4))
                        {
                            Field<Button>("_clipsNav").PerformClick();
                            await Settle();
                            var gallery = Field<ClipGallery>("_gallery");
                            if (gallery.Clips.Count > 0)
                            {
                                gallery.SelectPath(gallery.Clips[0].Path, open: true);
                                await Settle();
                                foreach (var (label, w, h) in new[] { viewports[2], viewports[4], viewports[5], viewports[6], viewports[7], viewports[8] })
                                {
                                    ResizeTo(w, h); await Settle();
                                    if (w <= 1024 && h <= 768)
                                    {
                                        var workspace = Field<TimelineWorkspace>("_editorWorkspace");
                                        Check(workspace.PreviewHeight >= UiScale.DevPx(230),
                                            $"The editor preview lost priority at {label}: preview={workspace.PreviewHeight}px, timeline={workspace.TimelineHeight}px.");
                                    }
                                    if (label == "1094x939-user-minimum")
                                    {
                                        var workspace = Field<TimelineWorkspace>("_editorWorkspace");
                                        Check(workspace.PreviewHeight > workspace.TimelineHeight && workspace.TimelineHeight <= UiScale.DevPx(300),
                                            $"The editor did not prioritize video at the user minimum: preview={workspace.PreviewHeight}px, timeline={workspace.TimelineHeight}px.");
                                    }
                                    Capture($"editor-{label}");
                                }
                            }
                        }

                        // Full-size regression matrix: every primary destination uses
                        // the same live form and isolated generated clip at both target sizes.
                        var referenceViewports = new[]
                        {
                            ("1920x1080", 1920, 1080),
                            ("2560x1440", 2560, 1440)
                        };
                        var homePage = Field<DashboardView>("_dashboard");
                        var specs = (SystemSpecsCard)typeof(DashboardView).GetField("_specs", flags)!.GetValue(homePage)!;
                        var audio = (AudioDevicesCard)typeof(DashboardView).GetField("_devices", flags)!.GetValue(homePage)!;
                        foreach (var (label, w, h) in referenceViewports)
                        {
                            await NavigateTo(homePage);
                            ResizeTo(w, h); await Settle(); Capture($"matrix-home-{label}");
                            var microphone = audio.Controls.Find("MicrophoneDevice", true).OfType<ModernComboBox>().Single();
                            Check(microphone.ItemHeight == UiScale.Px(32, 24),
                                $"Microphone dropdown row did not match shared UI density at {label}: {microphone.ItemHeight}px");
                            Check(microphone.DropDownHeight == UiScale.Px(280, 210),
                                $"Microphone dropdown popup did not match shared UI density at {label}: {microphone.DropDownHeight}px");
                            static bool Fits(Control parent, Control child) => child.Bounds.Left >= 0 && child.Bounds.Top >= 0 &&
                                child.Bounds.Right <= parent.ClientSize.Width && child.Bounds.Bottom <= parent.ClientSize.Height;
                            Check(specs.Controls.Cast<Control>().Where(control => control.Visible).All(control => Fits(specs, control)),
                                $"A visible Specs control falls outside its card at {label}.");
                            Check(audio.Controls.Cast<Control>().Where(control => control.Visible).All(control => Fits(audio, control)),
                                $"A visible Audio control falls outside its card at {label}.");
                            var microphoneSwitch = audio.Controls.Find("QuickIncludeMicrophone", true).OfType<RecordingSwitch>().Single();
                            Check(microphoneSwitch.Bounds.Left >= UiScale.Px(18, 12) &&
                                microphoneSwitch.Bounds.Right <= audio.ClientSize.Width - UiScale.Px(20, 12),
                                $"The Include microphone switch is too close to the Audio card edge at {label}: {microphoneSwitch.Bounds}.");
                            if (label == "1920x1080")
                            {
                                var originalState = microphoneSwitch.Checked;
                                microphoneSwitch.Checked = true;
                                await Task.Delay(300); Capture("home-microphone-on-1920x1080");
                                microphoneSwitch.Checked = false;
                                await Task.Delay(300); Capture("home-microphone-off-1920x1080");
                                microphoneSwitch.Checked = originalState;
                                await Task.Delay(300);
                                Check(microphoneSwitch.Checked == originalState,
                                    "The microphone switch did not restore the model state after the on/off visual proof.");
                            }
                            var widgetMetrics = new
                            {
                                viewport = label,
                                deviceDpi = window.DeviceDpi,
                                density = UiScale.Scale,
                                fontScale = UiScale.FontScale,
                                specs = new
                                {
                                    bounds = specs.Bounds,
                                    values = specs.Controls.OfType<RichTextBox>().Select(control => new
                                    { control.Name, control.Bounds, fontPixels = control.Font.SizeInPoints, textLength = control.Text.Length })
                                },
                                audio = new
                                {
                                    bounds = audio.Bounds,
                                    controls = audio.Controls.Cast<Control>().Where(control => control.Visible)
                                        .Select(control => new { control.Name, control.Bounds, fontPixels = control.Font.SizeInPoints, textLength = control.Text.Length })
                                },
                                microphoneDropdown = new { microphone.ItemHeight, microphone.DropDownHeight, fontPixels = microphone.Font.SizeInPoints }
                            };
                            File.WriteAllText(Path.Combine(outputDir, $"home-widget-metrics-{label}.json"),
                                System.Text.Json.JsonSerializer.Serialize(widgetMetrics, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));

                            await NavigateTo(Field<Control>("_libraryPage"));
                            ResizeTo(w, h); await Settle(); Capture($"matrix-clips-{label}");
                            await NavigateTo(Field<Control>("_settingsPage"));
                            ResizeTo(w, h); await Settle(); Capture($"matrix-settings-{label}");
                            await NavigateTo(Field<Control>("_customisationPage"));
                            ResizeTo(w, h); await Settle(); Capture($"matrix-customisation-{label}");
                            await NavigateTo(Field<Control>("_storagePage"));
                            ResizeTo(w, h); await Settle(); Capture($"matrix-storage-{label}");
                            await NavigateTo(Field<Control>("_helpPage"));
                            ResizeTo(w, h); await Settle(); Capture($"matrix-help-{label}");

                            if (File.Exists(sourceMp4))
                            {
                                await NavigateTo(Field<Control>("_libraryPage"));
                                var gallery = Field<ClipGallery>("_gallery");
                                if (gallery.Clips.Count > 0)
                                {
                                    gallery.SelectPath(gallery.Clips[0].Path, open: true);
                                    await Settle(); ResizeTo(w, h); await Settle(); Capture($"matrix-editor-{label}");
                                }
                            }
                        }

                        // The Displays pill shares a row with Power supply on machines
                        // that report one. Exercise 1–4 displays at 1080p so its custom
                        // chip grid is measured, laid out, and painted as a real widget.
                        await NavigateTo(homePage);
                        ResizeTo(1920, 1080);
                        var detectedSpecs = homePage.CurrentSpecifications;
                        var widgetColumn = (DashboardWidgetColumn)typeof(DashboardView).GetField("_widgetColumn", flags)!.GetValue(homePage)!;
                        for (var count = 1; count <= 4; count++)
                        {
                            var monitors = string.Join("\n", Enumerable.Range(1, count)
                                .Select(index => $"DISPLAY{index} · 1920 × 1080 · {index switch { 1 => 60, 2 => 120, 3 => 144, _ => 240 }} Hz"));
                            specs.UpdateSpecs(detectedSpecs with { Monitors = monitors, PowerSupply = "850 W" });
                            homePage.PerformLayout(); window.PerformLayout();
                            await Settle();
                            Check(widgetColumn.HasOverflow && audio.Top < specs.Top && specs.Top == widgetColumn.Height - HomeLayoutPlan.SpecsPreviewHeight,
                                $"Home Specs were not below Audio and peeking into the initial viewport with {count} displays.");
                            var bounds = (List<Rectangle>)typeof(SystemSpecsCard).GetField("_pillBounds", flags)!.GetValue(specs)!;
                            Check(bounds.Count >= 5 && bounds[4].Bottom + UiScale.Px(12, 10) <= specs.Height,
                                $"The {count}-display pill is clipped or lacks bottom clearance: {bounds.ElementAtOrDefault(4)} in {specs.ClientSize}.");
                            Capture($"home-displays-{count}-1920x1080");
                        }
                        specs.UpdateSpecs(detectedSpecs);
                        homePage.PerformLayout(); window.PerformLayout();
                        await Settle();

                        var previousAppearance = context.Appearance;
                        var toaster = AppearancePresets.Themes.Single(theme => theme.Name == "Toaster");
                        ResizeTo(2560, 1440);
                        await Settle();
                        var specValue = specs.Controls.Find("SpecCPU", true).Single();
                        var audioInput = audio.Controls.Find("MicrophoneDevice", true).Single();
                        var micCaption = audio.Controls.OfType<GlassLabel>().Single(control => control.Text == "Microphone");
                        var micMeter = audio.Controls.OfType<MicrophoneMeter>().Single();
                        void CheckMicrophoneRow()
                        {
                            Check(micCaption.Bottom <= audioInput.Top && micMeter.Bottom <= audioInput.Top &&
                                !micCaption.Bounds.IntersectsWith(micMeter.Bounds),
                                "Home microphone caption or meter overlaps the device selector.");
                        }
                        CheckMicrophoneRow();
                        var includeLabel = audio.Controls.Cast<Control>().Single(control => control.Text == "Include microphone in clips");
                        var gainLabel = audio.Controls.Cast<Control>().Single(control => control.Text == "Mic volume");
                        var specSize = specValue.Font.Size;
                        var inputSize = audioInput.Font.Size;
                        var includeLeft = includeLabel.Left;
                        var gainTrack = audio.Controls.Find("QuickMicrophoneVolume", true).Single();
                        context.SetAppearance(toaster.Apply(previousAppearance));
                        await Settle();
                        Check(WindowTheme.ActivePresetName == "Toaster", "Toaster preset did not become active.");
                        CheckMicrophoneRow();
                        Check(Math.Abs(specValue.Font.Size - specSize * .75f) <= .25f,
                            "Toaster hardware values did not shrink by 25%.");
                        Check(Math.Abs(audioInput.Font.Size - inputSize * .8f) <= .25f &&
                            includeLabel.Left > includeLeft && gainLabel.Bottom <= gainTrack.Top &&
                            gainLabel is Label { TextAlign: ContentAlignment.MiddleLeft },
                            "Toaster audio typography or row spacing did not update.");
                        var switches = new[] { Field<RecordingSwitch>("_recordingSwitch"),
                            Field<RecordingSwitch>("_gameFocus"),
                            (RecordingSwitch)audio.Controls.Find("QuickIncludeMicrophone", true).Single() };
                        var originalSwitches = switches.Select(toggle => toggle.Checked).ToArray();
                        var originalMicrophone = context.CaptureMicrophone;
                        var save = Field<Button>("_save");
                        var saveEnabled = save.Enabled;
                        Check(await audio.ApplyMicrophoneAsync(false), "Could not turn the microphone off in the isolated profile.");
                        switches[0].Checked = switches[1].Checked = false;
                        await Settle();
                        Check(switches.All(toggle => !toggle.Checked), "The inactive switch proof lost its requested state.");
                        Capture("toaster-switches-off-2560x1440");
                        Check(await audio.ApplyMicrophoneAsync(true), "Could not turn the microphone on in the isolated profile.");
                        switches[0].Checked = switches[1].Checked = true;
                        save.Enabled = true;
                        await Settle();
                        await Task.Delay(250);
                        Check(switches.All(toggle => toggle.Checked), "The active switch proof lost its requested state.");
                        Capture("toaster-switches-on-2560x1440");
                        Check(await audio.ApplyMicrophoneAsync(originalMicrophone), "Could not restore the isolated microphone setting.");
                        for (var i = 0; i < 2; i++) switches[i].Checked = originalSwitches[i];
                        save.Enabled = saveEnabled;
                        ResizeTo(1920, 1080);
                        await Settle();
                        Check(specValue.Font.SizeInPoints >= 7.25f - 0.25f,
                            $"Toaster hardware values became unreadable at 1080p: {specValue.Font.SizeInPoints:F2}pt.");
                        Check(audioInput.Font.SizeInPoints >= 7.5f - 0.25f,
                            $"Toaster audio device text became unreadable at 1080p: {audioInput.Font.SizeInPoints:F2}pt.");
                        Capture("toaster-home-1920x1080");
                        context.SetAppearance(previousAppearance);
                        await Settle();
                        Check(!DashboardWidgetSurface.Toaster, "Toaster material remained after changing presets.");

                        if (audit)
                        {
                            foreach (var (w, h) in new[] { (1440, 900), (1280, 720) })
                            {
                                foreach (var page in new[] { homePage, Field<Control>("_libraryPage"),
                                    Field<Control>("_settingsPage"), Field<Control>("_customisationPage") })
                                {
                                    await NavigateTo(page);
                                    ResizeTo(w, h); await Settle();
                                    Capture($"extra-{page.Name}-{w}x{h}");
                                }
                            }
                            await NavigateTo(homePage);
                            foreach (var preset in AppearancePresets.Themes)
                            {
                                context.SetAppearance(preset.Apply(previousAppearance));
                                foreach (var (w, h) in new[] { (1920, 1080), (2560, 1440) })
                                {
                                    ResizeTo(w, h); await Settle();
                                    Check(WindowTheme.ActivePresetName == preset.Name &&
                                        WindowTheme.Contrast(WindowTheme.Text, WindowTheme.Surface) >= 4.5,
                                        $"Preset {preset.Name} did not apply or lost primary text contrast.");
                                    Capture($"theme-{preset.Name}-{w}x{h}");
                                }
                            }
                            context.SetAppearance(previousAppearance);
                        }

                        window.Close();
                        done.TrySetResult();
                        Application.ExitThread();
                    }
                    catch (Exception ex)
                    {
                        done.TrySetException(ex);
                        Application.ExitThread();
                    }
                });
                Application.Run();
            }
            catch (Exception ex) { done.TrySetException(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    internal static void Core()
    {
        var originalTypeface = UiFonts.StyleFamily;
        try
        {
            UiFonts.StyleFamily = "Inter";
            using (var picker = new ThemePresetPicker())
            {
                UiFonts.StyleFamily = "Segoe UI";
                picker.PerformLayout();
                UiFonts.StyleFamily = "Inter";
                picker.PerformLayout();
                Check(picker.Controls.OfType<GlassLabel>().All(label => UiScale.IsFontRenderable(label.Font)),
                    "Switching back to a theme must keep its cached heading fonts renderable.");
            }
            Check(UiScale.IsFontRenderable(UiScale.DensityFont(9.5f, 1f, FontStyle.Bold, minPt: 8f)),
                "Disposing the theme picker must leave shared fonts renderable.");
        }
        finally { UiFonts.StyleFamily = originalTypeface; }

        using (var validFont = new Font("Segoe UI", 10f))
        {
            Check(UiScale.IsFontRenderable(validFont), "A valid Windows UI font could not create its GDI handle.");
            var disposedFont = new Font("Segoe UI", 10f);
            disposedFont.Dispose();
            Check(!UiScale.IsFontRenderable(disposedFont), "A disposed font was accepted for a WinForms layout update.");
        }
        using (var specs = new SystemSpecsCard())
        {
            var bodyField = typeof(SystemSpecsCard).GetField("_body", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var staleFont = new Font("Segoe UI", 10f);
            staleFont.Dispose();
            bodyField.SetValue(specs, staleFont);
            specs.SetDensity(1f);
            Check(UiScale.IsFontRenderable((Font)bodyField.GetValue(specs)!), "System Specs did not recover from an invalid cached font during layout.");
        }
        if (!SystemInformation.HighContrast)
        {
            var metricTints = new[] { DashboardWidgetSurface.CpuAccent, DashboardWidgetSurface.GpuAccent,
                DashboardWidgetSurface.MemoryAccent, DashboardWidgetSurface.BoardAccent };
            Check(metricTints.Select(color => color.ToArgb()).Distinct().Count() == 4,
                "CPU, GPU, memory, and motherboard accents must remain distinct outside High Contrast.");
        }
        // 1. Master reference: 2560x1400 (2560x1440 maximized work area @ 100% DPI) must be exact 1.00
        var master = UiScale.Compute(new Size(2560, 1400), 96);
        Check(Math.Abs(master.Scale - 1.0f) < 0.001f && Math.Abs(master.FontScale - 1.0f) < 0.001f,
            $"Master 2560x1440 @ 100% DPI drifted from 1.00: scale={master.Scale}, font={master.FontScale}");

        // 2. Zero double-scaling across Windows DPI levels (100%, 125%, 150%, 175%, 200%)
        // 3840x2100 @ 150% DPI (144) has logical viewport 2560x1400 -> logical scale 1.00 and physical LayoutScale 1.50!
        var uhd150 = UiScale.Compute(new Size(3840, 2100), 144);
        Check(Math.Abs(uhd150.Scale - 1.0f) < 0.01f, $"4K @ 150% DPI logical scale double-scaled: {uhd150.Scale}");
        foreach (var dpi in new[] { 96, 120, 144, 168, 192 })
        {
            var scaled = UiScale.Compute(new Size((int)(2560 * dpi / 96f), (int)(1400 * dpi / 96f)), dpi);
            Check(Math.Abs(scaled.Scale - 1.0f) < 0.01f, $"DPI {dpi} double-scaled logical 2560x1400: {scaled.Scale}");
        }

        // 3. Normalized viewport proportion + non-clipping checks across 1440p, 1080p, 4K@150%, and 1280x720
        UiScale.Update(new Size(2560, 1400), 96);
        var refSidebarPct = UiScale.SidebarExpandedWidth / 2560.0;
        var refDockPct = UiScale.DockTotalHeight / 1400.0;
        var refTilePct = UiScale.DockTileHeight / 1400.0;
        Check(UiScale.SidebarExpandedWidth == 188 && UiScale.DockTileHeight == 236 && AudioDevicesCard.HomeHeight == 376,
            "1440p master reference dimensions drifted.");

        UiScale.Update(new Size(1920, 1040), 96);
        var fhdSidebarPct = UiScale.SidebarExpandedWidth / 1920.0;
        var fhdDockPct = UiScale.DockTotalHeight / 1040.0;
        var fhdTilePct = UiScale.DockTileHeight / 1040.0;

        Check(UiScale.Scale is >= 0.92f and <= 0.96f, $"1080p scale did not receive +25% legibility boost: {UiScale.Scale}");
        Check(UiScale.FontScale is >= 0.94f and <= 1.00f, $"1080p font scale drifted outside expected legibility range: {UiScale.FontScale}");
        Check(fhdSidebarPct <= 0.11, $"1080p sidebar proportion exceeded 11%: {fhdSidebarPct:P1} vs {refSidebarPct:P1}");
        Check(fhdDockPct <= 0.36, $"1080p dock height proportion exceeded 36%: {fhdDockPct:P1} vs {refDockPct:P1}");
        Check(fhdTilePct <= 0.25, $"1080p tile height proportion exceeded 25%: {fhdTilePct:P1} vs {refTilePct:P1}");

        // Sidebar button & collapse toggle must fit completely inside SidebarExpandedWidth on all resolutions/DPIs
        foreach (var (phys, dpi) in new[] { (new Size(2560, 1400), 96), (new Size(1920, 1040), 96), (new Size(1920, 1040), 120), (new Size(1600, 860), 96), (new Size(1280, 680), 96), (new Size(3840, 2100), 144) })
        {
            UiScale.Update(phys, dpi);
            var sbW = UiScale.SidebarExpandedWidth;
            var padX = UiScale.Px(14, 10);
            var btnW = sbW - padX * 2;
            var textLeft = UiScale.Px(10, 7) + UiScale.Px(28, 20) + UiScale.Px(10, 5);
            var textRightPad = UiScale.Px(6, 4);
            var availTextW = btnW - textLeft - textRightPad;
            var navFont = UiScale.Font(10f, minPt: 7.5f);
            var customW = System.Windows.Forms.TextRenderer.MeasureText("Customisation", navFont, Size.Empty, System.Windows.Forms.TextFormatFlags.NoPadding).Width;
            Check(customW <= availTextW, $"Sidebar label 'Customisation' clipped at {phys.Width}x{phys.Height}@{dpi}: need {customW}px > {availTextW}px");
            var toggleSize = UiScale.Px(32, 24);
            var toggleLeft = Math.Max(padX, sbW - toggleSize - UiScale.Px(18, 12));
            Check(toggleLeft >= padX && toggleLeft + toggleSize <= sbW, $"Sidebar toggle clipped at {phys.Width}x{phys.Height}@{dpi}: [{toggleLeft}..{toggleLeft + toggleSize}] in {sbW}");
            Check(UiScale.DockEstPillHeight + UiScale.DockTileHeight + UiScale.DockHeaderHeight < UiScale.DockTotalHeight,
                $"Dock rows overflow DockTotalHeight at {phys.Width}x{phys.Height}@{dpi}");
        }

        // 4. All 9 required resolutions stay within accessibility bounds (0.68..1.35)
        var resolutions = new[]
        {
            new Size(1280, 680), new Size(1366, 728), new Size(1600, 860),
            new Size(1920, 1040), new Size(1920, 1160), new Size(2560, 1400),
            new Size(2560, 1560), new Size(3440, 1400), new Size(3840, 2120)
        };
        foreach (var size in resolutions)
        {
            var r = UiScale.Compute(size, 96);
            Check(r.Scale is >= 0.68f and <= 1.35f && r.FontScale is >= 0.74f and <= 1.28f,
                $"Resolution {size.Width}x{size.Height} produced out-of-bounds scale: {r.Scale}/{r.FontScale}");
        }

        // 5. Ultrawide 3440x1400 preserves 1.00 height-anchored scale (no horizontal bloat)
        Check(Math.Abs(UiScale.Compute(new Size(3440, 1400), 96).Scale - 1.0f) < 0.01f, "Ultrawide 3440x1440 did not anchor to height.");

        // 6. Optional density modes override cleanly without mutating DPI
        Check(UiScale.Compute(new Size(1920, 1040), 96, UiDensityMode.Compact).Scale < UiScale.Compute(new Size(1920, 1040), 96, UiDensityMode.Automatic).Scale, "Compact mode did not reduce density.");
        Check(UiScale.Compute(new Size(1920, 1040), 96, UiDensityMode.Comfortable).Scale > UiScale.Compute(new Size(1920, 1040), 96, UiDensityMode.Automatic).Scale, "Comfortable mode did not increase density.");
        Check(Math.Abs(UiScale.Compute(new Size(1920, 1040), 96, UiDensityMode.Custom, 0.85f).Scale - 0.85f) < 0.001f, "Custom density mode did not apply exact factor.");

        // Restore master reference
        UiScale.Update(new Size(2560, 1400), 96);
    }
}
