using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Tray;

internal static class HomeCustomisationChecks
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);
    private static void Check(bool value, string message) { if (!value) throw new InvalidDataException(message); }
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    internal static void Core()
    {
        var original = new AppearancePreferences();
        for (var preset = 1; preset <= 3; preset++)
        {
            var legacy = AppearancePresets.Layout(original, preset);
            var before = HomeLayoutPlan.Build(legacy.Home, 1360, 900, 296, 1, 1360);
            var after = HomeLayoutPlan.Screen(legacy.Home, 1360, 900, 296, 1, 1360, legacy.HomeScreen);
            Check(before.Height == after.Height && before.Cards.OrderBy(item => item.Key).SequenceEqual(after.Cards.OrderBy(item => item.Key)), "Existing Home preset changed before opting into interactive editing.");
        }
        var session = new HomeLayoutSession(original);
        session.Update(original with { HomeScreen = new() { ReplayAtBottom = true, WidgetsOnLeft = true } });
        var themed = AppearancePresets.Themes.Last().Apply(original);
        Check(session.Merge(themed).Accent == themed.Accent && !session.Merge(themed).HomeScreen.WidgetsOnLeft && !session.Merge(themed).HomeScreen.ReplayAtBottom, "Done lost a concurrent theme change.");
        Check(!session.Merge(themed, true).HomeScreen.ReplayAtBottom && session.Merge(themed, true).Accent == themed.Accent, "Cancel changed the theme or kept the draft.");
        session.MoveWidget(HomeWidget.Specs, HomeWidget.System, false);
        Check(session.Draft.Home.Where(item => HomeWidgetRegistry.IsWidget(item.Widget)).First().Widget == HomeWidget.Specs, "Widget reorder failed.");
        Check((original with { HomeScreen = new() { Version = 99, ReplayAtBottom = true } }).Validate().HomeScreen == new HomeScreenLayout(), "Future layout did not fall back safely.");
        Check((original with { HomeScreen = null! }).Validate().HomeScreen == new HomeScreenLayout(), "Null layout broke startup.");
        Check((original with { Home = original.Home.Where(item => item.Widget != HomeWidget.Clips).ToArray() }).Validate().Home.Any(item => item.Widget == HomeWidget.Clips), "Missing section data did not recover.");
        var broken = original with { Home = original.Home.Select(item => item with { Size = (HomeWidgetSize)99 }).ToArray() };
        Check(broken.Validate().Home.All(item => item.Size == HomeWidgetSize.Standard), "Invalid sizes did not fall back.");
        var directory = Path.Combine(Path.GetTempPath(), "BreadClip-home-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            session.Draft.Save(directory);
            var loaded = AppearancePreferences.Load(directory, new JsonLog(TextWriter.Null));
            Check(loaded.Home.SequenceEqual(session.Draft.Home) && loaded.HomeScreen == session.Draft.HomeScreen.Validated(), "Layout did not survive restart.");
            Check(HomeWidgetRegistry.Defaults(loaded).Home.SequenceEqual(original.Home), "Reset lost the default order.");
        }
        finally { Directory.Delete(directory, true); }
        var layouts = 0;
        foreach (var order in new[] { new[] { HomeWidget.System, HomeWidget.Audio, HomeWidget.Specs }, new[] { HomeWidget.System, HomeWidget.Specs, HomeWidget.Audio }, new[] { HomeWidget.Audio, HomeWidget.System, HomeWidget.Specs }, new[] { HomeWidget.Audio, HomeWidget.Specs, HomeWidget.System }, new[] { HomeWidget.Specs, HomeWidget.System, HomeWidget.Audio }, new[] { HomeWidget.Specs, HomeWidget.Audio, HomeWidget.System } })
        for (var enabled = 0; enabled < 8; enabled++)
        for (var variants = 0; variants < 27; variants++)
        foreach (var width in new[] { 600, 760, 820, 980, 1060, 1360, 1920, 2560, 3840 })
        foreach (var scale in new[] { 1f, 1.25f, 1.5f })
        {
            var values = variants;
            var widgets = order.Select((id, index) => { var size = (HomeWidgetSize)(values % 3); values /= 3; return new WidgetLayout(id, (enabled & (1 << index)) != 0, Size: size); }).ToArray();
            var home = new[] { new WidgetLayout(HomeWidget.Clips), new WidgetLayout(HomeWidget.Latest, false) }.Concat(widgets).ToArray();
            var plan = HomeLayoutPlan.Screen(home, width, 700, (int)(296 * scale), scale, width, new() { Interactive = true });
            var boxes = plan.Cards.Values.ToArray();
            Check(boxes.All(box => box.Width > 0 && box.Height > 0 && box.Left >= 0 && box.Right <= width), "Invalid responsive layout bounds.");
            for (var i = 0; i < boxes.Length; i++) for (var j = i + 1; j < boxes.Length; j++) Check(!boxes[i].IntersectsWith(boxes[j]), "Responsive widget overlap.");
            Check(home.SequenceEqual(new[] { new WidgetLayout(HomeWidget.Clips), new WidgetLayout(HomeWidget.Latest, false) }.Concat(widgets)), "Responsive fallback mutated the saved preference.");
            layouts++;
        }
        Console.WriteLine($"PASS {layouts} geometry combinations, registry, reorder, migration, atomic persistence and draft rollback");
    }
    internal static async Task RunAsync(TrayApplicationContext context, RecorderWindow window, string evidence)
    {
        Core();
        var editor = window.Controls.Find("HomeScreenEditor", true).OfType<HomeScreenEditor>().Single();
        var dashboard = window.Controls.Find("Dashboard", true).OfType<DashboardView>().Single();
        var button = window.Controls.Find("ArrangeHomeLayout", true).OfType<Button>().Single();
        var column = (DashboardWidgetColumn)dashboard.HomeWidgets;
        var replay = window.Controls.Find("CaptureToolbar", true).Single();
        window.ClientSize = new(1500, 1080);
        await Task.Delay(220);
        Check(window.Controls.Find("SwapHomePanels", true).Length == 0 && dashboard.HomeWidgets.Left > dashboard.HomeClips.Left, "Home must keep widgets on the right.");
        Check(replay.PointToScreen(Point.Empty).Y < dashboard.PointToScreen(Point.Empty).Y, "Replay moved away from the top.");
        button.PerformClick();
        for (var i = 0; i < 40 && !editor.Editing; i++) await Task.Delay(50);
        Check(editor.Editing, "Edit widgets button did not enter editing mode.");
        var plus = editor.Controls.Find("HomeAddwidgets", true).OfType<Button>().Single();
        var removeSystem = editor.Controls.Find("HideHomeSystem", true).OfType<Button>().Single();
        Check(plus.Width == button.Width && plus.Height == button.Height && removeSystem.Size == new Size(24, 24),
            "The icon button minimum size overrides its layout.");
        var removeButtons = new[] { HomeWidget.System, HomeWidget.Audio, HomeWidget.Specs }
            .Select(id => editor.Controls.Find("HideHome" + id, true).OfType<Button>().Single()).ToArray();
        for (var frame = 0; frame < 8; frame++)
        {
            using var proof = UiTransition.Snapshot(window) ?? throw new InvalidOperationException("Edit entry capture failed.");
            foreach (var remove in removeButtons.Where(control => control.Visible))
            {
                var bounds = window.RectangleToClient(remove.RectangleToScreen(remove.ClientRectangle));
                for (var y = bounds.Top; y < bounds.Bottom; y++)
                for (var x = bounds.Left; x < bounds.Right; x++)
                {
                    if (x >= bounds.Left + 5 && x < bounds.Right - 5 && y >= bounds.Top + 5 && y < bounds.Bottom - 5) continue;
                    Check(proof.Image.GetPixel(x, y).ToArgb() == WindowTheme.Background.ToArgb(),
                        $"Remove icon border painted on edit entry frame {frame}: {remove.Name} at {x},{y}.");
                }
            }
            if (frame is 0 or 7) proof.Image.Save(Path.Combine(evidence, $"edit-entry-{frame}.png"));
            await Task.Delay(16);
        }
        Console.WriteLine("PASS remove icon edges match the page across eight edit entry captures.");
        var previousCursor = Cursor.Position;
        try
        {
            Cursor.Position = replay.PointToScreen(new Point(replay.Width / 2, replay.Height / 2));
            var click = Message.Create(replay.Handle, 0x201, IntPtr.Zero, IntPtr.Zero);
            Check(!((IMessageFilter)editor).PreFilterMessage(ref click) && !editor.Editing,
                "Clicking outside the widget dock must end editing and pass the click through.");
        }
        finally { Cursor.Position = previousCursor; }
        if (UiMotion.Enabled)
            Check(editor.Visible && editor.Animating, "Widget edit icons disappeared before their exit animation.");
        await Settle(editor);
        Check(!editor.Visible, "Widget editor stayed visible after its exit animation.");
        Console.WriteLine("PASS outside click ends widget editing.");
        button.PerformClick();
        Check(editor.Editing, "Edit widgets could not reopen after an outside click.");
        var system = dashboard.HomeWidgetControl(HomeWidget.System);
        var audio = dashboard.HomeWidgetControl(HomeWidget.Audio);
        var original = Order();
        var start = At(system, .5);
        var until = Math.Min(audio.Height - 12, editor.PointToClient(column.PointToScreen(new Point(0, column.Height - 35))).Y - At(audio, 0).Y);
        var target = new Point(At(audio, 0).X, At(audio, 0).Y + until);
        Check(until > audio.Height / 2 + 8, $"Fixture cannot see the middle of Audio. {until}/{audio.Height}");
        await Task.Delay(110); Save("01-wiggle");
        await Task.Delay(145); Save("02-wiggle");
        var hit = WindowFromPoint(editor.PointToScreen(start));
        Check(hit == editor.Handle || !window.Bounds.Contains(editor.PointToScreen(start)), "Widget body does not hit the edit surface.");
        Mouse(0x201, start); Mouse(0x200, start + new Size(0, 12));
        Check(editor.Capture, "Widget body did not capture the pointer.");
        await Task.Delay(130); Save("03-pickup");
        Mouse(0x200, target);
        Check(Order()[0] == HomeWidget.Audio, "Audio did not move ahead of System before release.");
        await Task.Delay(95); Save("04-peer-moving");
        await Task.Delay(190); Save("05-peer-in-slot");
        Mouse(0x202, target, 0);
        await Task.Delay(105); Save("06-settling");
        await Settle(editor); Save("07-settled");
        column.ScrollTo(0);
        var reversed = At(audio, .5);
        var back = At(system, .67);
        Mouse(0x201, reversed); Mouse(0x200, back);
        Check(Order().SequenceEqual(original), $"Reverse drag did not cross back. Capture {editor.Capture}, scroll {column.ScrollOffset}, start {reversed}, destination {back}, order {string.Join(",", Order())}.");
        Mouse(0x202, Point.Empty, 0);
        await Settle(editor);
        Check(Order()[0] == HomeWidget.Audio, "Invalid drop did not restore the previous order.");
        Mouse(0x201, At(audio, .5)); Mouse(0x200, At(system, .67)); editor.Capture = false;
        await Settle(editor);
        Check(Order()[0] == HomeWidget.Audio, "Lost capture did not restore the previous order.");
        if (column.MaximumScrollOffset > 0)
        {
            column.ScrollTo(0);
            var offset = column.ScrollOffset;
            Mouse(0x201, At(audio, .5));
            Mouse(0x200, editor.PointToClient(column.PointToScreen(new Point(column.ContentWidth / 2, column.Height - 3))));
            await Task.Delay(330);
            Check(column.ScrollOffset > offset, "Holding at the dock edge did not scroll.");
            Mouse(0x202, Point.Empty, 0);
            await Settle(editor);
        }
        Check(editor.HandleKey(Keys.Escape) && !editor.Editing && Order().SequenceEqual(original), "Escape did not restore the saved order.");
        column.ScrollTo(0);
        Check(WindowFromPoint(editor.PointToScreen(At(system, .5))) != editor.Handle, "The edit surface still intercepts live widgets.");
        button.PerformClick();
        for (var i = 0; i < 40 && !editor.Editing; i++) await Task.Delay(50);
        Mouse(0x201, At(system, .5)); Mouse(0x200, At(audio, .64)); Mouse(0x202, At(audio, .64), 0);
        await Settle(editor);
        plus.PerformClick();
        await Settle(editor);
        editor.Controls.Find("HomeDone", true).OfType<Button>().Single().PerformClick();
        var saved = AppearancePreferences.Load(context.AppDirectory, new JsonLog(TextWriter.Null));
        Check(!editor.Editing && saved.Home.Where(item => HomeWidgetRegistry.IsWidget(item.Widget)).First().Widget == HomeWidget.Audio, "Done did not persist the reordered widgets.");
        var slider = audio.Controls.Find("QuickMicrophoneVolume", true).OfType<TrackBar>().Single();
        context.SetAppearance(AppearancePresets.Themes.Single(theme => theme.Name == "Daylight").Apply(saved));
        foreach (var maximized in new[] { false, true })
        {
            window.WindowState = maximized ? FormWindowState.Maximized : FormWindowState.Normal;
            if (!maximized) window.ClientSize = new(1060, 770);
            if (maximized) window.Controls.Find("ToggleSidebar", true).OfType<Button>().Single().PerformClick();
            await Task.Delay(650);
            column.ScrollTo(0);
            button.PerformClick();
            for (var i = 0; i < 40 && !editor.Editing; i++) await Task.Delay(50);
            var point = At(slider, .5);
            Check(WindowFromPoint(editor.PointToScreen(point)) == editor.Handle, "A widget child can receive pointer input during editing.");
            var gain = slider.Value;
            Mouse(0x201, point); Mouse(0x200, point + new Size(0, 14)); Mouse(0x202, point, 0);
            await Settle(editor);
            Check(slider.Value == gain, "Dragging a widget changed mic gain.");
            Save(maximized ? "09-light-maximized" : "08-light-compact");
            editor.Finish(true);
            Check(WindowFromPoint(editor.PointToScreen(point)) != editor.Handle && slider.Enabled, "Mic slider is still intercepted after editing.");
        }
        context.SetAppearance(saved);
        await Task.Delay(500);
        button.PerformClick();
        for (var i = 0; i < 40 && !editor.Editing; i++) await Task.Delay(50);
        column.ScrollTo(0);
        var topCard = dashboard.HomeWidgetControl(Order()[0]);
        var startAcross = At(topCard, .45);
        var acrossClips = startAcross - new Size(200, 0);
        Mouse(0x201, startAcross); Mouse(0x200, acrossClips);
        var desktopTarget = editor.PointToScreen(acrossClips);
        SetCursorPos(desktopTarget.X, desktopTarget.Y);
        var floating = window.OwnedForms.Single(form => form.GetType().Name == "DragPreview");
        Check(floating.Bounds.Contains(editor.PointToScreen(acrossClips)) && floating.Size == topCard.Size,
            "The lifted widget is clipped at the dock edge.");
        await Task.Delay(125);
        Check(floating.Bounds.Contains(desktopTarget), "The floating widget moved away from the Saved clips area.");
        using (var desktop = new Bitmap(window.Width, window.Height))
        {
            using var graphics = Graphics.FromImage(desktop);
            graphics.CopyFromScreen(window.Location, Point.Empty, desktop.Size);
            desktop.Save(Path.Combine(evidence, "10-drag-over-saved-clips.png"));
            var pixels = (TransitionSurface)floating.GetType().GetField("_pixels", Private)!.GetValue(floating)!;
            var origin = floating.Location - (Size)window.Location;
            var samples = 0;
            for (var y = 25; y < pixels.Height - 15; y += 23)
            for (var x = 40; x < pixels.Width - 25; x += 37)
                if (desktop.GetPixel(origin.X + x, origin.Y + y).ToArgb() == pixels.Image.GetPixel(x, y).ToArgb()) samples++;
            Check(samples > 12, "The floating preview exists but its pixels are not visible on the desktop.");
        }
        Mouse(0x202, acrossClips, 0); await Settle(editor);
        column.ScrollTo(0);
        var specs = dashboard.HomeWidgetControl(HomeWidget.Specs);
        var columnBottom = editor.PointToClient(column.PointToScreen(new Point(0, column.Height))).Y;
        var specsTop = At(specs, 0);
        if (specsTop.Y > columnBottom - 85)
            column.ScrollTo(specsTop.Y - columnBottom + 85);
        specsTop = At(specs, 0);
        var showing = columnBottom - specsTop.Y;
        Check(showing > 20 && showing < specs.Height - 20, "The fixture did not expose a partly clipped Specs card.");
        var clippedGrab = specsTop + new Size(0, 16);
        var liftedTarget = clippedGrab - new Size(250, 260);
        Mouse(0x201, clippedGrab); Mouse(0x200, liftedTarget);
        floating = window.OwnedForms.Single(form => form.GetType().Name == "DragPreview");
        var liftedPixels = (TransitionSurface)floating.GetType().GetField("_pixels", Private)!.GetValue(floating)!;
        var lowerColors = new HashSet<int>();
        for (var y = showing + 2; y < liftedPixels.Height - 4; y += 3)
        for (var x = 8; x < liftedPixels.Width - 8; x += 5)
            lowerColors.Add(liftedPixels.Image.GetPixel(x, y).ToArgb());
        Check(lowerColors.Count > 12, "The floating Specs snapshot was blank below the previous clip boundary.");
        Mouse(0x202, liftedTarget, 0); await Settle(editor);
        var hiddenId = Order()[0];
        column.ScrollTo(0);
        var hide = editor.Controls.Find("HideHome" + hiddenId, true).OfType<Button>().Single();
        Check(hide.Visible && hide.Enabled, $"Hide button for {hiddenId} is not available. Bounds {hide.Bounds}, scroll {column.ScrollOffset}, editor {editor.Editing}.");
        hide.PerformClick();
        await Settle(editor);
        Check(!dashboard.HomeWidgetControl(hiddenId).Visible && Order()[0] != hiddenId, "Hide did not remove the widget.");
        editor.Controls.Find("HomeAddwidgets", true).OfType<Button>().Single().PerformClick();
        await Settle(editor);
        var tiles = new[] { "System", "Audio", "Specs" }.Select(id => editor.Controls.Find("AddHome" + id, true).Single()).ToArray();
        Check(tiles.All(tile => tile.Visible && tile.Top == tiles[0].Top)
            && tiles[0].Right < tiles[1].Left && tiles[1].Right < tiles[2].Left, "Picker tiles are not in one ordered row.");
        Check(editor.Controls.Find("HomeMovewidget", true).Length == 0, "Move widget is still present.");
        Check(plus.RectangleToScreen(plus.ClientRectangle).Top == button.RectangleToScreen(button.ClientRectangle).Top,
            "The edit and add icons are not vertically aligned.");
        Save("11-add-widgets-menu");
        editor.Controls.Find("AddHome" + hiddenId, true).OfType<Button>().Single().PerformClick();
        await Settle(editor);
        Check(dashboard.HomeWidgetControl(hiddenId).Visible && Order()[^1] == hiddenId, "Add did not restore the widget at the bottom.");
        editor.Finish(false);
        await PickerMotionMatrixAsync(context, window, editor, evidence);
        Console.WriteLine($"PASS widget body pickup, animated peer preview, both drag directions, invalid drop, capture loss, edge scroll, Escape and Done. Runtime DPI {window.DeviceDpi}.");

        Point At(Control control, double fraction) => editor.PointToClient(control.PointToScreen(new Point(control.Width / 2, (int)(control.Height * fraction))));
        HomeWidget[] Order() => editor.Draft.Home.Where(item => item.Visible && HomeWidgetRegistry.IsWidget(item.Widget)).Select(item => item.Widget).ToArray();
        void Mouse(uint msg, Point p, int state = 1) => SendMessage(editor.Handle, msg, state, (p.X & 0xffff) | (p.Y << 16));
        void Save(string name)
        {
            using var image = UiTransition.Snapshot(window, includeWindowFrame: true);
            image?.Image.Save(Path.Combine(evidence, name + ".png"));
        }
    }
    private static async Task PickerMotionMatrixAsync(TrayApplicationContext context, RecorderWindow window, HomeScreenEditor editor, string evidence)
    {
        var originalAppearance = context.Appearance;
        var originalSize = window.ClientSize;
        var originalBounds = window.Bounds;
        var originalWindowState = window.WindowState;
        var sizes = new[] { new Size(1920, 1080), new Size(2560, 1440), new Size(1360, 900) };
        var progressField = typeof(HomeScreenEditor).GetField("_pickerProgress", Private)!;
        var boundsField = typeof(HomeScreenEditor).GetField("_pickerBounds", Private)!;
        var fullBoundsField = typeof(HomeScreenEditor).GetField("_pickerFullBounds", Private)!;
        var openField = typeof(HomeScreenEditor).GetField("_pickerOpen", Private)!;
        var snapshotField = typeof(HomeScreenEditor).GetField("_pickerSnapshotActive", Private)!;
        var motionProof = new List<string> { "theme,requestedWidth,requestedHeight,actualWidth,actualHeight,windowState,direction,frame,progress,left,top,clipWidth,clipHeight,snapshot" };
        var verified = 0;
        try
        {
            foreach (var theme in AppearancePresets.Themes)
            {
                context.SetAppearance(theme.Apply(originalAppearance));
                editor.Begin();
                foreach (var size in sizes)
                {
                    window.WindowState = FormWindowState.Normal;
                    window.ClientSize = size;
                    await Task.Delay(120);
                    Check(window.WindowState == FormWindowState.Normal && window.ClientSize == size,
                        $"Viewport setup failed: requested {size.Width}x{size.Height}, got {window.ClientSize.Width}x{window.ClientSize.Height} ({window.WindowState}).");
                    var plus = editor.Controls.Find("HomeAddwidgets", true).OfType<Button>().Single();
                    var capture = (theme.Name is "Blurple" or "Toaster") && size.Width == 1920;
                    if (capture)
                    {
                        using var baseline = TransitionSurface.CaptureVisible(editor);
                        baseline?.Image.Save(Path.Combine(evidence, $"picker-{theme.Name}-{size.Width}-closed-baseline.png"));
                    }
                    plus.PerformClick();
                    var opening = await SampleAsync("open", theme.Name, size, capture);
                    Check((bool)openField.GetValue(editor)!, $"Picker did not open for {theme.Name} at {size.Width}x{size.Height}.");
                    Check(plus.Parent is not null && editor.Controls.Find("AddHomeSystem", true).OfType<Button>().Single().Visible,
                        $"Picker controls did not return after opening for {theme.Name} at {size.Width}x{size.Height}.");
                    var full = (Rectangle)fullBoundsField.GetValue(editor)!;
                    Check(full.Left >= 0 && full.Top >= 0 && full.Right <= editor.Width && full.Bottom <= editor.Height,
                        $"Picker left its parent at {theme.Name} {size.Width}x{size.Height}: {full}.");
                    if (UiMotion.Enabled)
                    {
                        Check(opening.Count >= 6, $"Opening yielded too few distinct frames at {theme.Name} {size.Width}x{size.Height}: {opening.Count}.");
                        Check(opening.Any(frame => frame.Bounds.Width < full.Width && frame.Bounds.Height < full.Height),
                            $"Picker did not grow on both axes at {theme.Name} {size.Width}x{size.Height}.");
                        Check(opening.All(frame => frame.Snapshot), $"Content snapshot ended before the opening transition completed at {theme.Name} {size.Width}x{size.Height}.");
                        for (var i = 1; i < opening.Count; i++)
                            Check(opening[i].Bounds.Right == full.Right && opening[i].Bounds.Top == full.Top
                                && opening[i].Bounds.Width >= opening[i - 1].Bounds.Width
                                && opening[i].Bounds.Height >= opening[i - 1].Bounds.Height,
                                $"Opening geometry jumped or reversed at {theme.Name} {size.Width}x{size.Height}.");
                    }
                    await Settle(editor);
                    Check(!(bool)snapshotField.GetValue(editor)!, "Opened picker kept its visual snapshot instead of restoring live controls.");

                    plus.PerformClick();
                    var closing = await SampleAsync("close", theme.Name, size, capture);
                    if (UiMotion.Enabled)
                    {
                        Check(closing.Count >= 5, $"Closing yielded too few distinct frames at {theme.Name} {size.Width}x{size.Height}: {closing.Count}.");
                        Check(closing.All(frame => frame.Snapshot), $"Content snapshot ended before the closing transition completed at {theme.Name} {size.Width}x{size.Height}.");
                        for (var i = 1; i < closing.Count; i++)
                            Check(closing[i].Bounds.Width <= closing[i - 1].Bounds.Width
                                && closing[i].Bounds.Height <= closing[i - 1].Bounds.Height,
                                $"Closing geometry jumped or reversed at {theme.Name} {size.Width}x{size.Height}.");
                    }
                    await Settle(editor);
                    Check(!(bool)openField.GetValue(editor)!, "Picker remained open after its close transition.");
                    verified++;

                    if (theme.Name == "Blurple" && size.Width == 1920 && UiMotion.Enabled)
                    {
                        plus.PerformClick(); await Task.Delay(72); plus.PerformClick(); await Task.Delay(72);
                        var reversedFrom = (double)progressField.GetValue(editor)!;
                        plus.PerformClick();
                        var reversed = await SampleAsync("reverse-open", theme.Name, size, false);
                        Check(reversedFrom > 0 && reversed.Count >= 5 && reversed.All(frame => frame.Progress >= reversedFrom),
                            "Rapid picker reversal did not continue from its current visible progress.");
                        await Settle(editor);
                        Check((bool)openField.GetValue(editor)!, "Rapid picker reversal did not finish in the reopened state.");
                        plus.PerformClick(); await Settle(editor);
                    }
                }
                editor.Finish(true);
            }
        }
        finally
        {
            if (editor.Editing) editor.Finish(true);
            context.SetAppearance(originalAppearance);
            window.WindowState = FormWindowState.Normal;
            window.Bounds = originalBounds;
            window.ClientSize = originalSize;
            window.WindowState = originalWindowState;
            File.WriteAllLines(Path.Combine(evidence, "picker-motion-samples.csv"), motionProof);
        }
        Console.WriteLine($"PASS Add Widgets motion at {verified} theme/viewport combinations; sampled 2D growth, content fade, live-control handoff and reverse close.");

        async Task<List<(double Progress, Rectangle Bounds, bool Snapshot)>> SampleAsync(string direction, string theme, Size size, bool capture)
        {
            var samples = new List<(double Progress, Rectangle Bounds, bool Snapshot)>();
            var saved = new HashSet<int>();
            var timeout = Stopwatch.StartNew();
            while (editor.Animating && timeout.ElapsedMilliseconds < 1500)
            {
                var progress = (double)progressField.GetValue(editor)!;
                var bounds = (Rectangle)boundsField.GetValue(editor)!;
                var snapshot = (bool)snapshotField.GetValue(editor)!;
                if (samples.Count == 0 || Math.Abs(samples[^1].Progress - progress) >= .01)
                {
                    samples.Add((progress, bounds, snapshot));
                    var actual = window.ClientSize;
                    motionProof.Add($"{theme},{size.Width},{size.Height},{actual.Width},{actual.Height},{window.WindowState},{direction},{samples.Count},{progress:F4},{bounds.Left},{bounds.Top},{bounds.Width},{bounds.Height},{snapshot}");
                    var step = (int)Math.Floor(progress * 4);
                    if (capture && step is >= 1 and <= 3 && saved.Add(step))
                    {
                        using var image = TransitionSurface.CaptureVisible(editor);
                        image?.Image.Save(Path.Combine(evidence, $"picker-{theme}-{size.Width}-{direction}-{step}.png"));
                    }
                }
                await Task.Delay(8);
            }
            Check(!editor.Animating || timeout.ElapsedMilliseconds < 1500, $"Picker animation stalled at {theme} {size.Width}x{size.Height}.");
            return samples;
        }
    }
    internal static async Task RecordingAsync(TrayApplicationContext context, RecorderWindow window, string evidence)
    {
        var editor = window.Controls.Find("HomeScreenEditor", true).OfType<HomeScreenEditor>().Single();
        var ready = (TaskCompletionSource)typeof(TrayApplicationContext).GetField("_startupReady", Private)!.GetValue(context)!;
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(20));
        Check(await context.SetRecordingAsync(true), "Isolated recording could not start.");
        var original = context.ActiveDisplay;
        editor.Begin();
        for (var i = 0; i < 12; i++)
        {
            editor.Change(editor.Draft.Move(i % 2 == 0 ? HomeWidget.Audio : HomeWidget.System, i % 2 == 0 ? HomeWidget.System : HomeWidget.Audio));
            await Task.Delay(320); Check(context.IsRecording && context.ActiveDisplay == original, "Layout restarted or stopped capture.");
        }
        var save = context.SaveAsync(3);
        editor.Change(editor.Draft.Move(HomeWidget.Specs, HomeWidget.System));
        var saved = await save.WaitAsync(TimeSpan.FromSeconds(30)); Check(saved is not null, "Clip saving failed while editing.");
        editor.Finish(true); Check(context.IsRecording, "Cancel stopped recording.");
        await context.SetRecordingAsync(false);
        Mp4Inspector.Inspect(saved!.Path, expectAudio: false, maximumFrameRate: 30);
        File.WriteAllText(Path.Combine(evidence,"active-edit-recording.txt"), "PASS capture remained active during 12 live section rearrangements and concurrent save; output fully decoded: " + saved.Path);
        Console.WriteLine("PASS active recording and concurrent replay save during Home customisation; output decoded");
    }
    private static async Task Settle(HomeScreenEditor editor)
    {
        var timeout = Stopwatch.StartNew();
        while (editor.Animating && timeout.ElapsedMilliseconds < 3000) await Task.Delay(15);
        Check(!editor.Animating, "Home motion did not settle.");
    }
    private static double Percentile(List<double> values, double percentile) => values.Count == 0 ? 0 : values.Order().ElementAt(Math.Min(values.Count-1,(int)Math.Ceiling(values.Count*percentile)-1));
    internal static Task RestartAsync(string directory)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Exception? failure = null;
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles();
                var saved = AppearancePreferences.Load(directory, new JsonLog(TextWriter.Null));
                using var context = new TrayApplicationContext(Path.GetFullPath(directory), enableEdgeTab:false, startRecording:false);
                context.ShowWindow(); var window = Application.OpenForms.OfType<RecorderWindow>().Single();
                window.BeginInvoke(async () =>
                {
                    try
                    {
                        await Task.Delay(500);
                        var dashboard = window.Controls.Find("Dashboard",true).OfType<DashboardView>().Single();
                        var replay = window.Controls.Find("CaptureToolbar",true).Single().Parent!;
                        var replayTop = replay.PointToScreen(Point.Empty).Y; var homeTop = dashboard.PointToScreen(Point.Empty).Y;
                        Check(saved.HomeScreen.ReplayAtBottom ? replayTop > homeTop : replayTop < homeTop, "Restart did not restore replay position.");
                        Check(saved.HomeScreen.WidgetsOnLeft ? dashboard.HomeWidgets.Left < dashboard.HomeClips.Left : dashboard.HomeWidgets.Left > dashboard.HomeClips.Left, "Restart did not restore widget side.");
                        using var picture = UiTransition.Snapshot(window,includeWindowFrame:true); picture?.Image.Save(Path.Combine(directory,"restart-restored.png"));
                        Console.WriteLine("PASS fresh-process restart restored the saved Home layout");
                    }
                    catch(Exception error) { failure = error; }
                    finally { await context.ExitAsync(); }
                });
                Application.Run(context);
            }
            catch(Exception error) { failure = error; }
            finally { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
            if (failure is null) done.TrySetResult(); else done.TrySetException(failure);
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return done.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
}
