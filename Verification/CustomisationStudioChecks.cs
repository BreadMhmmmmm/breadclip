using System.Reflection;
using NAudio.Wave;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Tray;

internal static class CustomisationStudioChecks
{
    internal static void PreferencesAndLayout()
    {
        using var fixture = new Fixture();
        Require(AppearancePreferences.Load(fixture.Root, new JsonLog(TextWriter.Null)).SaveSoundCue == SaveCue.Arcade,
            "Fresh appearance preferences do not default to Arcade.");
        Require(System.Text.Json.JsonSerializer.Deserialize<AppearancePreferences>("{}")!.SaveSoundCue == SaveCue.Arcade &&
            System.Text.Json.JsonSerializer.Deserialize<AppearancePreferences>("{\"SaveSoundCue\":0}")!.SaveSoundCue == SaveCue.System,
            "Sound defaults override a saved choice or fail for older preferences.");
        var selected = new AppearancePreferences { IndicatorRotation = 90, SaveSoundCue = SaveCue.Pop, SaveSoundVolume = 37 };
        selected.Save(fixture.Root); var loaded = AppearancePreferences.Load(fixture.Root, new JsonLog(TextWriter.Null));
        Require(loaded.IndicatorRotation == 90 && loaded.SaveSoundCue == SaveCue.Pop && loaded.SaveSoundVolume == 37, "Rotation/sound settings lost.");
        foreach (var bad in new[] { selected with { IndicatorRotation = 181 }, selected with { SaveSoundVolume = 401 }, selected with { SaveSoundCue = SaveCue.Custom }, selected with { SaveSoundFile = "../source.wav" }, selected with { SaveSoundFile = "Custom-" + new string('A',64) + ".wav\n" } })
        { try { bad.Validate(); throw new InvalidDataException("Unsafe studio preferences accepted."); } catch (ArgumentException) { } }
        foreach (var width in new[] { 600, 1060, 1440, 2560 })
        foreach (var layout in Enumerable.Range(0, 4).Select(index => AppearancePresets.Layout(selected, index)))
        {
            var plan = HomeLayoutPlan.Build(layout.Home, width, 720);
            Require(!plan.Cards.ContainsKey(HomeWidget.Latest),"Retired Latest clip remains in a Home layout.");
            foreach (var box in plan.Cards.Values) Require(box.Left >= 0 && box.Right <= width && box.Top >= 0 && box.Bottom <= plan.Height, "Layout diagram plan overflows.");
            foreach (var a in plan.Cards) foreach (var b in plan.Cards) if (a.Key != b.Key) Require(!a.Value.IntersectsWith(b.Value), "Home cards overlap.");
        }
        var defaultHome = HomeLayoutPlan.Build(new AppearancePreferences().Home, 1440, 900);
        Require(defaultHome.Cards.TryGetValue(HomeWidget.System, out var systemCard) &&
            systemCard.Height == (int)Math.Ceiling(DashboardTile.SummaryHeight*HomeLayoutPlan.DensityForWidth(1440)) &&
            defaultHome.Cards.TryGetValue(HomeWidget.Specs, out var specsCard) &&
            defaultHome.Cards[HomeWidget.Audio].Top == systemCard.Bottom + 8 &&
            specsCard.Top == defaultHome.Cards[HomeWidget.Audio].Bottom + 8 && specsCard.Top == 900 - HomeLayoutPlan.SpecsPreviewHeight && specsCard.Height >= (int)Math.Ceiling(SystemSpecsCard.CardHeight*HomeLayoutPlan.DensityForWidth(1440)),
            "Home must show Audio after System & Storage, with Specs partly visible at the bottom of the initial viewport.");
        var pickerOrder = AppearancePresets.ThemePickerOrder();
        var firstLight = Array.FindIndex(pickerOrder, preset => preset.Theme == AppTheme.Light);
        Require(firstLight > 0 && pickerOrder.Take(firstLight).All(preset => preset.Theme == AppTheme.Dark) &&
            pickerOrder.Skip(firstLight).All(preset => preset.Theme == AppTheme.Light) &&
            pickerOrder.Take(firstLight).Select(preset => preset.Name).SequenceEqual(pickerOrder.Take(firstLight).Select(preset => preset.Name).Order(StringComparer.OrdinalIgnoreCase)) &&
            pickerOrder.Skip(firstLight).Select(preset => preset.Name).SequenceEqual(pickerOrder.Skip(firstLight).Select(preset => preset.Name).Order(StringComparer.OrdinalIgnoreCase)),
            "Theme picker order must group Dark before Light and sort names alphabetically within each group.");
        WindowTheme.Configure(new() { Theme = AppTheme.Dark }, refresh: false);
        var darkPalette = (WindowTheme.Background, WindowTheme.Shell, WindowTheme.Surface, WindowTheme.Text,
            WindowTheme.Accent, WindowTheme.TimelineBackground, WindowTheme.TimelineText, WindowTheme.TimelineAccent);
        WindowTheme.Configure(new() { Theme = AppTheme.Light }, refresh: false);
        Require(WindowTheme.Light && WindowTheme.Background == Color.FromArgb(247, 246, 243) &&
            WindowTheme.Text == Color.FromArgb(37, 35, 32), "Light appearance did not select the Soft Studio palette.");
        foreach (var (foreground, background, label) in new[]
        {
            (WindowTheme.Text, WindowTheme.Background, "primary text"),
            (WindowTheme.Secondary, WindowTheme.Surface, "secondary text"),
            (WindowTheme.Muted, WindowTheme.Surface, "muted text"),
            (WindowTheme.AccentForeground, WindowTheme.Accent, "accent text"),
            (WindowTheme.TimelineText, WindowTheme.TimelineBackground, "timeline text"),
            (WindowTheme.TimelineSecondary, WindowTheme.TimelineSurface, "timeline secondary text"),
            (WindowTheme.TimelineMuted, WindowTheme.TimelineSurface, "timeline muted text")
        })
            Require(WindowTheme.Contrast(foreground, background) >= 4.5, $"Light palette {label} fails WCAG AA contrast.");
        var lightPalette = (WindowTheme.Background, WindowTheme.Shell, WindowTheme.Surface, WindowTheme.Text,
            WindowTheme.Accent, WindowTheme.TimelineBackground, WindowTheme.TimelineText, WindowTheme.TimelineAccent);
        WindowTheme.Configure(new() { Theme = AppTheme.Dark }, refresh: false);
        Require(!WindowTheme.Light && darkPalette == (WindowTheme.Background, WindowTheme.Shell, WindowTheme.Surface,
            WindowTheme.Text, WindowTheme.Accent, WindowTheme.TimelineBackground, WindowTheme.TimelineText, WindowTheme.TimelineAccent),
            "Dark palette changed while applying the light redesign.");
        Require(lightPalette.Background != darkPalette.Background && lightPalette.TimelineBackground != darkPalette.TimelineBackground,
            "The light editor did not retain a distinct dark media workspace.");
        foreach (var preset in AppearancePresets.Themes)
        {
            var value = preset.Apply(selected).Validate(); Require(value.SaveSoundCue == selected.SaveSoundCue, "Theme preset changed the sound.");
            WindowTheme.Configure(value, refresh:false);
            Require(WindowTheme.Contrast(WindowTheme.Text, WindowTheme.Surface) >= 4.5 && WindowTheme.Contrast(WindowTheme.AccentForeground, WindowTheme.Accent) >= 4.5, "Preset text is unreadable.");
            var badge = ClipGallery.UnreadBadgePalette;
            if (preset.Name == "Breadify")
                Require(badge.Fill == Color.FromArgb(28,127,72) && badge.Edge == Color.FromArgb(86,201,141), "Midnight's New badge is not green.");
            if (preset.Name == "Toaster")
                Require(badge.Fill == WindowTheme.Raised && badge.Edge == WindowTheme.Accent, "Toaster's silver New badge changed unexpectedly.");
        }

        WindowTheme.Configure(AppearancePresets.Themes.Single(preset => preset.Name == "Daylight").Apply(selected), refresh:false);
        if (!SystemInformation.HighContrast)
        {
            using var card = new Bitmap(100,100);
            using (var graphics = Graphics.FromImage(card))
            {
                graphics.Clear(WindowTheme.Background);
                var bounds = new RectangleF(20,20,56,56);
                using var shape = WindowTheme.Round(bounds,12);
                RecordingControlSurface.PaintNeumorphicCard(graphics,shape,bounds,densityScale:1);
            }
            static double Luminance(Color color) => .2126 * color.R + .7152 * color.G + .0722 * color.B;
            Require(Luminance(card.GetPixel(48,48)) - Luminance(card.GetPixel(78,48)) >= 50,
                "Light Replay Controls card shadow is too flat to read as a raised surface.");
        }
        WindowTheme.Configure(new() { Theme = AppTheme.Dark }, refresh:false);
        var rotated = IndicatorGeometry.RotatedSize(405, 82, 90); Require(Math.Abs(rotated.Width - 82) < .001 && Math.Abs(rotated.Height - 405) < .001, "Rotation bounds are wrong.");
        foreach (var angle in new[] { -180, -90, -45, 0, 45, 90, 180 })
        foreach (var shape in Enum.GetValues<IndicatorShape>())
        foreach (var scale in new[] { .75f, 1f, 1.5f, 2f })
        foreach (var progress in new[] { 0f, .25f, .5f, .75f, 1f })
        foreach (var x in new[] { 0d, .5, 1d }) foreach (var y in new[] { 0d, .5, 1d })
        {
            var extent = IndicatorGeometry.RotatedSize(405 * scale, 81.6f * scale, angle);
            var area = new SizeF((float)Math.Ceiling(extent.Width) + 2, (float)Math.Ceiling(extent.Height) + 2);
            using var path = IndicatorGeometry.Shape(new RectangleF(155 * (1 - progress) * scale, 0,
                (95 + 310 * progress) * scale, (28.8f + 52.8f * progress) * scale), shape);
            using var transform = IndicatorGeometry.AlignedTransform(path, area, angle, x, y); path.Transform(transform);
            var bounds = path.GetBounds();
            Require(Math.Abs(bounds.Left - (area.Width - bounds.Width) * x) < .01 && Math.Abs(bounds.Top - (area.Height - bounds.Height) * y) < .01,
                "Visible indicator does not follow its position anchor during rotation/expansion.");
        }
    }
    internal static async Task IndicatorCornersAsync(RecordingEdgeTab edge, InstantReplay.Poc.Platform.Display display, string evidence)
    {
        var monitor = Screen.AllScreens.Single(screen => screen.DeviceName == display.Name).Bounds;
        void Check(double x, double y, string name)
        {
            using var image = edge.RenderFrame(); var points = new List<Point>();
            for (var py = 0; py < image.Height; py++) for (var px = 0; px < image.Width; px++)
                if (image.GetPixel(px, py).A >= edge.SurfaceOpacity / 2) points.Add(new(px, py));
            Require(points.Count > 100, "Corner indicator is invisible.");
            var bounds = Rectangle.FromLTRB(points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X) + 1, points.Max(p => p.Y) + 1);
            Require(Math.Abs(edge.Left + bounds.Left - (monitor.Left + (monitor.Width - bounds.Width) * x)) <= 2 &&
                Math.Abs(edge.Top + bounds.Top - (monitor.Top + (monitor.Height - bounds.Height) * y)) <= 2,
                "Visible indicator remains inset from the selected screen corner.");
            image.Save(Path.Combine(evidence, name + ".png"));
        }
        foreach (var angle in new[] { 0, 45, 90, 180 })
        foreach (var x in new[] { 0d, 1d }) foreach (var y in new[] { 0d, 1d })
        {
            edge.EndRecording(); edge.Configure(new() { IndicatorX = x, IndicatorY = y, IndicatorRotation = angle });
            Require(edge.Prepare(display), "Corner indicator could not prepare."); Check(x, y, $"corner-{angle}-{x}-{y}-compact");
            if (angle != 0) continue;
            edge.ConfirmRecording("Alt+S"); var canvas = edge.ClientSize; edge.Reveal(saved: true);
            for (var frame = 0; frame < 12; frame++)
            { await Task.Delay(45); Require(edge.ClientSize == canvas, "Corner expansion reallocated its canvas."); Check(x, y, $"corner-{x}-{y}-frame-{frame}"); }
        }
        edge.EndRecording();
        Console.WriteLine("PASS visible indicator reaches all screen corners at 0/45/90/180 degrees; save animation keeps corner alignment and fixed window size.");
    }
    internal static async Task SoundImportAsync()
    {
        using var fixture = new Fixture(); using var sounds = new ConfirmationSounds(fixture.Root);
        var source = Path.Combine(fixture.Root, "source.wav"); var original = ConfirmationSounds.BuiltIn(SaveCue.SoftChime, 1); File.WriteAllBytes(source, original);
        var imported = await sounds.ImportAsync(source, CancellationToken.None);
        Require(File.ReadAllBytes(source).SequenceEqual(original), "Sound import changed its original."); File.Move(source, source + ".moved");
        var value = new AppearancePreferences { SaveSoundCue = SaveCue.Custom, SaveSoundFile = imported.File, SaveSoundLabel = imported.Label, SaveSoundVolume = 50 };
        using (var reader = new WaveFileReader(new MemoryStream(sounds.Audio(value)))) Require(reader.TotalTime.TotalSeconds is > .1 and < 1, "Imported sound did not survive moving its source.");
        foreach (var cue in new[] { SaveCue.SoftChime, SaveCue.Pop, SaveCue.Arcade })
        {
            using var reader = new WaveFileReader(new MemoryStream(ConfirmationSounds.BuiltIn(cue, 0)));
            var data = new byte[reader.Length]; reader.ReadExactly(data); Require(data.All(value => value == 0), "Zero-volume preset is audible.");
        }
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        try { await sounds.ImportAsync(source + ".moved", cancelled.Token); throw new InvalidDataException("Cancelled import started."); } catch (OperationCanceledException) { }
        var longSound = Path.Combine(fixture.Root, "too-long.wav");
        using (var writer = new WaveFileWriter(longSound, new WaveFormat(48000, 16, 1))) writer.Write(new byte[48000 * 2 * 9]);
        try { await sounds.ImportAsync(longSound, CancellationToken.None); throw new InvalidDataException("Overlong sound was accepted."); } catch (IOException) { }
    }
    internal static async Task InspectAsync(RecorderWindow window, TrayApplicationContext context, string evidence)
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var studio = (CustomisationPage)typeof(RecorderWindow).GetField("_customisationPage", flags)!.GetValue(window)!;
        var picker = (ThemePresetPicker)studio.Controls.Find("ThemePresets", true).Single();
        var headings = picker.Controls.OfType<GlassLabel>().Where(label => label.Text is "Dark" or "Light").ToArray();
        Require(headings.Select(label => label.Text).SequenceEqual(new[] { "Dark", "Light" }) &&
            headings.All(label => label.AccessibleRole == AccessibleRole.StaticText && !label.TabStop),
            "Atmosphere groups are missing or not accessible static headings.");
        static string PresetName(Button button) => (button.AccessibleName ?? "").Split(',')[0];
        var actualNames = picker.Controls.OfType<Button>().Select(PresetName).ToArray();
        Require(actualNames.SequenceEqual(AppearancePresets.ThemePickerOrder().Select(preset => preset.Name)),
            "Atmosphere tiles do not follow grouped alphabetical order.");
        Require(headings[0].Bottom <= picker.Controls.OfType<Button>().First().Top &&
            headings[1].Top > picker.Controls.OfType<Button>().Last(button => AppearancePresets.Themes.First(preset => preset.Name == PresetName(button)).Theme == AppTheme.Dark).Bottom,
            "Atmosphere group headings overlap or appear between the wrong tile groups.");
        var navigation = (NavigationSidebar)studio.Controls.Find("CustomisationSections", true).Single();
        var starting = navigation.IndicatorBounds;
        var changing = studio.ShowSectionAsync(1); await Task.Delay(140);
        if(UiMotion.Enabled) Require(navigation.IndicatorBounds.X > starting.X && navigation.IndicatorBounds.X < navigation.Controls[1].Right,$"Customisation selection did not slide toward its next tab. Before {starting}, after {navigation.IndicatorBounds}, target {navigation.Controls[1].Bounds}, visible {navigation.Visible}.");
        await changing; await studio.ShowSectionAsync(0);
        var sidebar=(NavigationSidebar)window.Controls.Find("Sidebar",true).Single();
        var customisationButton = sidebar.Controls.OfType<Button>().Single(button => button.Text == "Customisation");
        if(UiMotion.Enabled)Require(sidebar.IsDestination(customisationButton),"The Customisation page is not selected in the main sidebar.");
        for (var index = 0; index < 4; index++)
        {
            await studio.ShowSectionAsync(index); Require(studio.SelectedSection == index, "Studio section did not change.");
            if (index == 0)
            {
                Require(picker.Parent!.Parent!.Height < picker.Height + 180 * picker.DeviceDpi / 96, "Preset section retains an empty row after responsive measurement.");
            }
            using var image = new System.Drawing.Bitmap(window.Width, window.Height); window.DrawToBitmap(image, new System.Drawing.Rectangle(System.Drawing.Point.Empty, image.Size)); image.Save(Path.Combine(evidence, "section-" + index + ".png"));
        }
        await studio.ShowSectionAsync(2);
        var diagram = (HomeLayoutDiagram)studio.Controls.Find("HomeLayoutDiagram", true).Single();
        Require(diagram.Height >= 300, "Home diagram was collapsed by layout.");
        var boxes = (Dictionary<HomeWidget, System.Drawing.RectangleF>)typeof(HomeLayoutDiagram).GetField("_drawn", flags)!.GetValue(diagram)!;
        var source = boxes[HomeWidget.System]; var target = boxes[HomeWidget.Clips];
        System.Drawing.Point Centre(System.Drawing.RectangleF box) => new((int)(box.X + box.Width / 2), (int)(box.Y + box.Height / 2));
        var from = Centre(source); var to = Centre(target);
        typeof(HomeLayoutDiagram).GetMethod("OnMouseDown", flags)!.Invoke(diagram, [new MouseEventArgs(MouseButtons.Left, 1, from.X, from.Y, 0)]);
        typeof(HomeLayoutDiagram).GetMethod("OnMouseMove", flags)!.Invoke(diagram, [new MouseEventArgs(MouseButtons.Left, 0, to.X, to.Y, 0)]);
        typeof(HomeLayoutDiagram).GetMethod("OnMouseUp", flags)!.Invoke(diagram, [new MouseEventArgs(MouseButtons.Left, 1, to.X, to.Y, 0)]);
        Require(context.Appearance.Home[0].Widget == HomeWidget.System, "Diagram drag did not update actual preferences.");
        context.SetAppearance(new() { IndicatorX = .15, IndicatorY = .9, IndicatorRotation = 90, SaveSoundCue = SaveCue.Pop }); await studio.ShowSectionAsync(1);
        studio.Controls.Find("RecenterIndicator", true).OfType<Button>().Single().PerformClick();
        Require(context.Appearance.IndicatorX == .5 && context.Appearance.IndicatorY == 0 && context.Appearance.IndicatorRotation == 90 && context.Appearance.SaveSoundCue == SaveCue.Pop,
            "Recenter did not return to top centre or changed unrelated appearance settings.");
        context.SetAppearance(new());
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidDataException(message); }
}
