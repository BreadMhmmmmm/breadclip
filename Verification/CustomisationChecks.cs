using System.Reflection;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using InstantReplay.Tray;

internal static class CustomisationChecks
{
    internal static void Preferences()
    {
        using var fixture = new Fixture(); var log = new JsonLog(TextWriter.Null);
        var chosen = new AppearancePreferences { Theme = AppTheme.Light, Accent = 0x6750A4, IndicatorVisible = false, IndicatorX = .1, IndicatorY = .8, IndicatorScale = 125,
            Home = [new(HomeWidget.System, true, true), new(HomeWidget.Latest), new(HomeWidget.Clips, false), new(HomeWidget.Audio), new(HomeWidget.Specs)] };
        chosen.Save(fixture.Root); var loaded = AppearancePreferences.Load(fixture.Root, log);
        Require(!loaded.EnableAnimationsWhenWindowsDisablesThem, "Windows motion preferences were overridden by default.");
        (loaded with { EnableAnimationsWhenWindowsDisablesThem = true }).Save(fixture.Root);
        Require(AppearancePreferences.Load(fixture.Root, log).EnableAnimationsWhenWindowsDisablesThem, "Bread Clip's animation preference did not persist.");
        Require(loaded.Theme == AppTheme.Light && loaded.Accent == chosen.Accent && !loaded.IndicatorVisible && loaded.Home.SequenceEqual(chosen.Validate().Home), "Appearance settings did not round trip.");
        Require(!loaded.Home.Single(item=>item.Widget==HomeWidget.Latest).Visible,"Retired Latest clip remained enabled.");
        Require(loaded.Home.Single(item=>item.Widget==HomeWidget.Specs).Visible,"Specs widget was removed from saved Home settings.");
        var legacyHome = chosen with { Home = chosen.Home.Where(item => item.Widget != HomeWidget.Specs).ToArray() };
        Require(legacyHome.Validate().Home.Single(item => item.Widget == HomeWidget.Specs).Visible,
            "Legacy Home settings did not restore Specs as its own visible card.");
        File.WriteAllText(Path.Combine(fixture.Root,"appearance.json"),System.Text.Json.JsonSerializer.Serialize(chosen));
        var migrated=AppearancePreferences.Load(fixture.Root,log);
        Require(migrated.Home.SequenceEqual(chosen.Validate().Home)&&migrated.Accent==chosen.Accent,"Legacy Home layout migration lost other preferences.");
        migrated.Save(fixture.Root);
        var toaster = AppearancePresets.Themes.Single(preset => preset.Name == "Toaster");
        var legacyToaster = toaster.Apply(chosen) with { Accent = 0x10B981 };
        legacyToaster.Save(fixture.Root);
        var upgradedToaster = AppearancePreferences.Load(fixture.Root, log);
        Require(toaster.Matches(upgradedToaster) && upgradedToaster.Accent == 0xC2C7D2,
            "The previous green Toaster preset did not load as silver.");
        chosen.Save(fixture.Root);
        var path = Path.Combine(fixture.Root, "appearance.json"); var before = File.ReadAllText(path);
        foreach (var bad in new[] { chosen with { IndicatorX = double.NaN }, chosen with { IndicatorScale = 0 }, chosen with { Accent = -1 }, chosen with { Home = [new(HomeWidget.Clips)] } })
        { try { bad.Save(fixture.Root); throw new InvalidDataException("Invalid appearance accepted."); } catch (ArgumentException) { } Require(File.ReadAllText(path) == before, "Rejected preferences changed the file."); }
        using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        { try { new AppearancePreferences().Save(fixture.Root); throw new InvalidDataException("Locked settings were overwritten."); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } }
        Require(File.ReadAllText(path) == before && !Directory.EnumerateFiles(fixture.Root, "*.tmp").Any(), "Failed preference publication lost settings or left a temporary file.");
        File.WriteAllText(path, "{broken"); Require(AppearancePreferences.Load(fixture.Root, log).IndicatorVisible, "Corrupt preferences hid the indicator by default.");
        var moved = new AppearancePreferences().Move(HomeWidget.System, HomeWidget.Clips);
        Require(moved.Home[0].Widget == HomeWidget.System && moved.Home.Select(item => item.Widget).Distinct().Count() == 5, "Widget move lost an entry.");
        foreach (var background in new[] { 0x0D0E10, 0xFFFFFF, 0x757575, 0xFAC9D6, 0x102045 })
        {
            WindowTheme.Configure(new() { Theme = AppTheme.Light, CustomBackground = true, Background = background }, refresh: false);
            Require(WindowTheme.Contrast(WindowTheme.Text, WindowTheme.Background) >= 4.5, "Custom background text lost contrast.");
            Require(WindowTheme.Contrast(WindowTheme.Text, WindowTheme.Surface) >= 4.5, "Custom panel text lost contrast.");
            Require(WindowTheme.Contrast(WindowTheme.Accent, WindowTheme.AccentForeground) >= 4.5, "Primary button text lost contrast.");
        }
        WindowTheme.Configure(new(), refresh: false);
        using var nominal = new Font(UiFonts.Family, 12, FontStyle.Bold);
        var interfaceFont = UiFonts.Present(nominal)!;
        Require(interfaceFont.Unit == GraphicsUnit.Pixel && Math.Abs(interfaceFont.Size - 16) < .01 &&
            Math.Abs(interfaceFont.GetHeight(96) - interfaceFont.GetHeight(120)) < .01,
            "Interface text grew between 100% and 125%.");
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    internal static Task RunAsync(string source, string evidence)
    {
        if (Directory.Exists(evidence)) throw new IOException("Choose a new evidence directory.");
        Directory.CreateDirectory(evidence); var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Exception? failure = null;
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles();
                using var context = new TrayApplicationContext(Path.GetFullPath(evidence), enableEdgeTab: false, startRecording: false);
                var first = Path.Combine(context.ClipsDirectory, "Replay-first.mp4"); File.Copy(source, first); File.SetLastWriteTime(first, DateTime.Now.AddMinutes(-1));
                context.ShowWindow(); var window = Application.OpenForms.OfType<RecorderWindow>().Single();
                window.BeginInvoke(async () =>
                {
                    var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                    T Field<T>(string name) => (T)typeof(RecorderWindow).GetField(name, flags)!.GetValue(window)!;
                    async Task Settle() { await Task.Delay(100); await Field<UiTransition>("_transition").Completion.WaitAsync(TimeSpan.FromSeconds(5)); }
                    void Screenshot(string name)
                    { using var image = new Bitmap(window.Width, window.Height); window.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); image.Save(Path.Combine(evidence, name + ".png")); }
                    async Task Until(Func<bool> ready)
                    { var until = DateTime.UtcNow.AddSeconds(20); while (!ready()) { if (DateTime.UtcNow > until) throw new TimeoutException("Latest clip did not update."); await Task.Delay(100); } }
                    try
                    {
                        await Task.Delay(700); Require(!context.IsRecording, "Appearance test started recording.");
                        Field<Button>("_customisationNav").PerformClick(); await Settle(); Screenshot("customisation-dark");
                        await CustomisationStudioChecks.SoundImportAsync();
                        await CustomisationStudioChecks.InspectAsync(window, context, evidence);
                        var placement = window.Controls.Find("IndicatorPlacement", true).Single();
                        typeof(IndicatorPlacement).GetMethod("OnKeyDown", flags)!.Invoke(placement, [new KeyEventArgs(Keys.Right | Keys.Shift)]);
                        Require(Math.Abs(context.Appearance.IndicatorX - .55) < .001, "Indicator keyboard placement did not save.");
                        typeof(IndicatorPlacement).GetMethod("OnMouseDown", flags)!.Invoke(placement, [new MouseEventArgs(MouseButtons.Left, 1, 20, 20, 0)]);
                        typeof(IndicatorPlacement).GetMethod("OnMouseMove", flags)!.Invoke(placement, [new MouseEventArgs(MouseButtons.Left, 0, 200, 100, 0)]);
                        Require(Math.Abs(context.Appearance.IndicatorX - .55) < .001, "Unfinished indicator drag was persisted.");
                        typeof(IndicatorPlacement).GetMethod("OnKeyDown", flags)!.Invoke(placement, [new KeyEventArgs(Keys.Escape)]);
                        Require(Math.Abs(context.Appearance.IndicatorX - .55) < .001, "Cancelled indicator drag changed preferences.");
                        context.SetAppearance(context.Appearance with { Theme = AppTheme.Light }); await Settle(); Screenshot("customisation-light");
                        Field<Button>("_homeNav").PerformClick(); await Settle(); Screenshot("home-light");
                        var layout = context.Appearance with { Home = [new(HomeWidget.Latest, true, true), new(HomeWidget.Clips), new(HomeWidget.System), new(HomeWidget.Audio, false), new(HomeWidget.Specs)] };
                        context.SetAppearance(layout); await Settle(); Screenshot("home-rearranged");
                        var dashboard = Field<DashboardView>("_dashboard");
                        var grid = dashboard.Controls.Find("DashboardClips", true).Single().Parent!;
                        File.WriteAllText(Path.Combine(evidence, "widget-state.json"), System.Text.Json.JsonSerializer.Serialize(grid.Controls.Cast<Control>().Select(control => new { control.Name, control.Text, control.Visible, control.Bounds, z = grid.Controls.GetChildIndex(control) }), new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
                        Require(!dashboard.Controls.Find("DashboardRecent",true).Any()&&!dashboard.Controls.Find("PopOutLatestClip",true).Any(),"Retired latest-clip card remains on Home.");
                        Require(!dashboard.Controls.Find("DashboardUtilityBand", true).Single().Visible, "Custom layout retained joined utility panel.");
                        var widgets = new[] { "DashboardClips", "DashboardPerformance", "DashboardSpecifications" }.Select(name => dashboard.Controls.Find(name, true).Single()).ToArray();
                        Require(widgets[0].Top<=widgets[1].Top,"Home ordering changed after retiring Latest clip.");
                        foreach (var card in widgets) Require(card.Left >= 0 && card.Width > 200 && card.Right <= card.Parent!.ClientSize.Width + 1, "Custom layout overflows horizontally.");
                        var bounds = window.Bounds; window.Size = new Size(1060, 760); await Settle();
                        foreach (var card in widgets) Require(card.Left >= 0 && card.Right <= card.Parent!.ClientSize.Width + 1, "Compact Home layout overflows.");
                        Screenshot("home-compact"); window.Bounds = bounds; await Settle();
                        // The header launcher is hidden until arrangement is active. Exercise its retained controller directly.
                        await (Task)typeof(RecorderWindow).GetMethod("ArrangeHomeAsync", flags)!.Invoke(window, null)!;
                        await Settle(); Require(dashboard.ArrangingHome, "Home edit mode did not open.");
                        Require(dashboard.Controls.Find("MoveClips", true).Single().Visible, "Home drag handle is hidden."); Screenshot("home-arranging");
                        var arrange = Field<RoundedButton>("_arrangeHome"); Require(arrange.Width <= 48 && arrange.Glyph == "\uE73E", "Edit Home is not a compact active icon.");
                        foreach (var widget in new[] { HomeWidget.Clips, HomeWidget.System, HomeWidget.Specs })
                        {
                            var remove = dashboard.Controls.Find("RemoveHome" + widget, true).OfType<Button>().Single();
                            var handle = dashboard.Controls.Find("Move" + widget, true).Single();
                            Require(remove.Visible && !remove.Bounds.IntersectsWith(handle.Bounds), "Home remove button is hidden or overlaps the drag handle.");
                            remove.PerformClick(); await Settle();
                            Require(!context.Appearance.Home.Single(item => item.Widget == widget).Visible &&
                                !AppearancePreferences.Load(context.AppDirectory, new JsonLog(TextWriter.Null)).Home.Single(item => item.Widget == widget).Visible,
                                "Removing a Home card did not persist its hidden state.");
                        }
                        Require(File.Exists(first), "Removing a Home card deleted a clip.");
                        var restore = dashboard.Controls.Find("RestoreHomeWidgets", true).OfType<Button>().Single(); Require(restore.Visible, "Removing all cards left no recovery action.");
                        restore.PerformClick(); await Settle(); Require(context.Appearance.Home.Where(item=>item.Widget!=HomeWidget.Latest).All(item => item.Visible), "Restore Home did not bring back removed cards.");
                        dashboard.Controls.Cast<Control>().SelectMany(control => control.Controls.OfType<Button>())
                            .Single(button => button.Text == "Done arranging").PerformClick();
                        await Settle(); Require(!dashboard.ArrangingHome && arrange.Glyph == "\uE70F" && !dashboard.Controls.Find("RemoveHomeClips", true).Single().Visible, "Finishing Home edits left remove controls or an active icon behind.");
                        context.SetAppearance(context.Appearance with { Home = context.Appearance.Home.Select(item => item with { Visible = false }).ToArray() });
                        Require(dashboard.Controls.Find("DashboardClips", true).Single().Visible == false, "Hidden Home widget still visible.");
                        context.SetAppearance(new()); window.ShowLatestClipWindow();
                        var latest = Application.OpenForms.OfType<LatestClipWindow>().Single();
                        await Until(() => latest.PreviewPath == first); Require(latest.CaptureExcluded, "Latest-clip pop-out is included in screen capture.");
                        var preview = latest.Preview;
                        await Until(() => preview.Duration > TimeSpan.Zero);
                        var shareCopy=Path.Combine(context.ClipsDirectory,"Share-newer.mp4");File.Copy(first,shareCopy);File.SetLastWriteTime(shareCopy,DateTime.Now);
                        await latest.RefreshLatestAsync();Require(latest.LatestPath==first,"Latest-recorded pop-out selected an export instead of a recording.");
                        Require(!preview.IsPlaying, "Latest-clip pop-out autoplays before the user presses Play.");
                        preview.Play(); Require(preview.IsPlaying, "Latest-clip pop-out cannot play on request.");
                        latest.Controls.Find("VideoFullscreen", true).OfType<Button>().Single().PerformClick();
                        var fullscreen = Application.OpenForms.OfType<VideoFullscreen>().Single(); fullscreen.Close();
                        Require(preview.FindForm() == latest && preview.LoadedPath == first, "Latest-clip fullscreen did not restore its player.");
                        window.Hide(); var second = Path.Combine(context.ClipsDirectory, "Replay-new.mp4");
                        var temporary = Path.Combine(context.ClipsDirectory, "Replay-new.partial.mp4"); File.Copy(source, temporary); File.Move(temporary, second); File.SetLastWriteTime(second, DateTime.Now);
                        await Until(() => latest.PreviewPath == second && latest.LatestPath == second);
                        await Until(() => preview.Duration > TimeSpan.Zero); Require(!preview.IsPlaying, "A newly saved clip continued playing without a new Play click.");
                        Require(!window.Visible && latest.Visible, "Latest pop-out depends on visible main window.");
                        var renamed = Path.Combine(context.ClipsDirectory, "Replay-renamed.mp4");
                        using (latest.PauseFiles([second]))
                        { Require(latest.PreviewPath is null, "File mutation did not release latest playback."); File.Move(second, renamed); }
                        await Until(() => latest.PreviewPath == renamed);
                        var nextFolder = Path.Combine(evidence, "Other clips"); Directory.CreateDirectory(nextFolder); var third = Path.Combine(nextFolder, "Replay-third.mp4"); File.Copy(source, third);
                        Require(await context.ChangeClipsDirectoryAsync(nextFolder), "Could not change isolated clip folder.");
                        await Until(() => latest.PreviewPath == Path.GetFullPath(third));
                        latest.Close(); window.Show();
                        using var edge = new RecordingEdgeTab(() => .8f);
                        var display = Displays.Enumerate().First(item => item.IsPrimary);
                        Require(edge.Prepare(display), "Indicator could not prepare."); edge.ConfirmRecording("Alt+S");
                        edge.Configure(new() { IndicatorVisible = false }); Require(!edge.Visible && !edge.Pulsing, "Invisible indicator still renders or runs animation.");
                        edge.Configure(new() { IndicatorX = .1, IndicatorY = .8, IndicatorShape = IndicatorShape.Pill, IndicatorOpacity = 80, IndicatorScale = 125 });
                        Require(edge.Visible && edge.SurfaceOpacity == 204, "Indicator custom size/opacity did not apply.");
                        using (var image = edge.RenderFrame()) image.Save(Path.Combine(evidence, "indicator-pill.png"));
                        foreach (var angle in new[] { -180, -90, -45, 45, 90, 180 })
                        {
                            edge.Configure(new() { IndicatorRotation = angle, IndicatorX = .5, IndicatorY = .5 });
                            var canvas = edge.ClientSize; edge.Reveal(saved: true); await Task.Delay(520);
                            Require(edge.ClientSize == canvas && !edge.Animating, "Rotated expansion resized its window or did not settle.");
                            using var image = edge.RenderFrame(); image.Save(Path.Combine(evidence, $"indicator-{angle}.png"));
                            var painted = new List<Point>();
                            for (var y = 0; y < image.Height; y++) for (var x = 0; x < image.Width; x++) if (image.GetPixel(x, y).A > 100) painted.Add(new(x, y));
                            Require(painted.Count > 500, "Rotated indicator has no visible content.");
                            var width = painted.Max(p => p.X) - painted.Min(p => p.X); var height = painted.Max(p => p.Y) - painted.Min(p => p.Y);
                            Require(Math.Abs(angle) == 90 ? height > width * 2 : Math.Abs(angle) != 180 || width > height * 2, "Painted indicator did not rotate with its canvas.");
                        }
                        edge.Configure(new() { IndicatorPulse = false, IndicatorWaveform = false }); Require(!edge.Pulsing, "Static indicator retains polling timer."); edge.EndRecording();
                        Require(!context.IsRecording, "Appearance changes accidentally enabled recording.");
                        await CustomisationStudioChecks.IndicatorCornersAsync(edge, display, evidence);
                        await context.ApplySettingsAsync(display, 30, false);
                        Require(await context.SetRecordingAsync(true), "Could not start isolated capture test.");
                        var session = typeof(TrayApplicationContext).GetField("_session", flags)!.GetValue(context);
                        context.SetAppearance(new() { Theme = AppTheme.Light, IndicatorVisible = false, SaveSound = false, Home = layout.Home });
                        Require(ReferenceEquals(session, typeof(TrayApplicationContext).GetField("_session", flags)!.GetValue(context)), "Customisation restarted capture.");
                        await Task.Delay(6500); var saved = await context.SaveAsync(30);
                        Require(saved is not null && saved.Result.Duration.TotalSeconds > 2 && new FileInfo(saved.Path).Length > 0, "Replay save failed after live customisation.");
                        Require(await context.SetRecordingAsync(false), "Isolated capture did not stop.");
                        Console.WriteLine("PASS light/dark customisation, compact-safe widget layouts, hide/restore, Home arrangement, hidden-main live latest updates, folder switching, capture exclusion and invisible/static indicator cleanup.");
                        Console.WriteLine("PASS live appearance changes retain the capture session and save a non-empty replay.");
                    }
                    catch (Exception error) { failure = error; }
                    finally { await context.ExitAsync(); }
                });
                Application.Run(context);
            }
            catch (Exception error) { failure = error; }
            finally { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
            if (failure is null) done.TrySetResult(); else done.TrySetException(failure);
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return done.Task.WaitAsync(TimeSpan.FromMinutes(3));
    }
}
