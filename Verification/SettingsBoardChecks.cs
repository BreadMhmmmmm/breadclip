using System.Reflection;
using InstantReplay.Poc.Encoding;
using InstantReplay.Tray;

// Settings on one page: nothing lost or cut off at any width, and capture changes
// stay pending until they are applied or discarded. Never toggles Windows startup.
internal static class SettingsBoardChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly string[] Names =
    [
        "SelectRecordingScreens", "FrameRates", "GamingModeChoices", "GamingExclusions", "SaveGamingExclusions", "MicrophoneEnabled", "SeparateAudioSteps",
        "ClipsFolderPath", "ChangeClipsFolder", "OpenClipsFolder", "ChangeSaveShortcut", "ChangeMarkerShortcut", "MarkHighlight", "StartWithWindows", "RecordOnLaunch",
        "CheckForUpdates", "ViewReleaseHistory", "UpdateChannelSelector", "AutomaticUpdates", "AutoDownloadUpdates", "PauseUpdatesInGame"
    ];
    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }
    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(child => All(child).Prepend(child));

    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        T Field<T>(string name) => (T)typeof(RecorderWindow).GetField(name, Flags)!.GetValue(window)!;
        var context = Field<TrayApplicationContext>("_context"); var motion = window.Controls.OfType<UiTransition>().Single();
        Field<Button>("_settingsNav").PerformClick(); await motion.Completion; await Task.Delay(150);
        var page = window.Controls.Find("SettingsPage", true).Single(); var view = Field<PreferenceViewport>("_settingsView");
        var board = (SettingsBoard)page.Controls.Find("SettingsBoard", true).Single(); var bar = Field<GlassPanel>("_settingsApplyBar");
        void Save(string name) { using var image = new Bitmap(window.Width, window.Height); window.DrawToBitmap(image, new(Point.Empty, window.Size)); image.Save(Path.Combine(evidence, name + ".png")); }
        var passed = new List<string>(); void Pass(string text) { passed.Add("PASS " + text); Console.WriteLine(passed[^1]); }

        foreach (var name in Names) Require(page.Controls.Find(name, true) is [{ Visible: true }], name + " is missing, hidden or duplicated.");
        foreach (var field in new[] { "_display", "_rescan", "_quality", "_gameVolume", "_micVolume", "_discordVolume" }) Require(Field<Control>(field).Visible && All(page).Contains(Field<Control>(field)), field + " is missing.");
        Pass("every setting is on the page once");

        // A page that keeps repainting itself costs a CPU core while nothing moves.
        window.MinimumSize = Size.Empty; window.FormBorderStyle = FormBorderStyle.None; window.SetBounds(0, 0, 2560, 1392); await Task.Delay(1500);
        foreach (var theme in new[] { AppTheme.Dark, AppTheme.Light, context.Appearance.Theme })
        {
            context.SetAppearance(context.Appearance with { Theme = theme }); await Task.Delay(700);
            // Count paints, not messages: a composited page repaints without posting any.
            var paints = 0; void Painted(object? sender, PaintEventArgs e) => paints++;
            board.Paint += Painted; board.Invalidate(true); await Task.Delay(1000); board.Paint -= Painted;
            // The composed window, so controls that answer WM_PAINT themselves are seen as drawn.
            using (var shown = new Bitmap(window.Width, window.Height))
            {
                using (var g = Graphics.FromImage(shown)) { var dc = g.GetHdc(); try { Require(PrintWindow(window.Handle, dc, 2), "The window could not be captured."); } finally { g.ReleaseHdc(dc); } }
                shown.Save(Path.Combine(evidence, $"shown-{theme}.png"));
            }
            Console.WriteLine($"paints in one idle second, {theme}: {paints}");
            Require(paints is > 0 and < 6, $"Settings painted {paints} times in an idle second in {theme}.");
        }
        window.FormBorderStyle = FormBorderStyle.Sizable; Pass("the page goes idle");

        var seen = new HashSet<int>();
        foreach (var size in new[] { new Size(2560, 1392), new Size(1920, 1032), new Size(1366, 720), new Size(960, 1032), new Size(700, 900) })
        {
            window.MinimumSize = Size.Empty; window.Size = size; await Task.Delay(350); seen.Add(board.Columns);
            Require((GetWindowLong(view.Handle, -16) & 0x100000) == 0, $"Settings scrolls sideways at {size}.");
            foreach (var row in All(board).OfType<SettingRow>())
            {
                Require(row.Right <= row.Parent!.ClientSize.Width && row.Parent.RectangleToClient(row.RectangleToScreen(row.ClientRectangle)).Bottom <= row.Parent.ClientSize.Height + 1, $"'{row.Text}' is cut off at {size}: {row.Bounds} in {row.Parent.ClientSize}.");
                foreach (var control in All(row).Where(control => control.Visible && control.Width > 0 && control.Parent is not UpDownBase))
                {
                    var bounds = row.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
                    Require(bounds.Left >= -1 && bounds.Right <= row.Width + 1 && bounds.Bottom <= row.Height + 1, $"{control.GetType().Name} '{control.Name}{control.Text}' leaves '{row.Text}' at {size}: {bounds} in {row.Size}.");
                }
            }
            var cards = board.Controls.OfType<FormSection>().ToArray();
            Require(cards.Length == 7 && !cards.Any(a => cards.Any(b => a != b && a.Bounds.IntersectsWith(b.Bounds))), $"Cards overlap at {size}.");
            Save($"settings-{size.Width}x{size.Height}");
            view.AutoScrollPosition = new(0, 9999); await Task.Delay(60); if (view.VerticalScroll.Visible) Save($"settings-{size.Width}x{size.Height}-end"); view.AutoScrollPosition = Point.Empty;
        }
        Require(seen.SetEquals([1, 2, 3]), "Column counts seen: " + string.Join(",", seen));
        window.Size = new(1920, 1032); await Task.Delay(350); Pass("one, two and three columns without cropping or overlap");

        var quality = Field<ComboBox>("_quality"); var fps = Field<ComboBox>("_fps"); var volume = Field<NumericUpDown>("_micVolume"); var microphone = Field<CheckBox>("_microphone");
        var discard = Field<RoundedButton>("_discard"); var note = Field<GlassLabel>("_settingsApplyNote");
        Require(!bar.Visible, "Apply shows before anything changed.");
        async Task Change(string what, Action change, bool history)
        {
            change(); await Task.Delay(60); Require(bar.Visible && Field<Button>("_apply").Visible, what + " did not offer Apply.");
            Require(note.Text.Contains("replay history") == history, what + " gave the wrong warning: " + note.Text);
            if (history && what == "Quality") Save("settings-pending");
            discard.PerformClick(); await Task.Delay(60); Require(!bar.Visible, what + " was not discarded.");
        }
        Require(quality.Items.Count > 1 && fps.Items.Count > 1, "This display offers nothing to change.");
        var firstQuality = quality.SelectedItem; var firstFps = fps.SelectedItem;
        await Change("Quality", () => quality.SelectedIndex = quality.SelectedIndex == 0 ? 1 : 0, history: true);
        await Change("Frame rate", () => ((Control)page.Controls.Find("FrameRates", true).Single()).Controls.OfType<RoundedButton>().First(button => !button.Emphasized).PerformClick(), history: true);
        await Change("Microphone", () => microphone.Checked = !microphone.Checked, history: true);
        await Change("Level", () => volume.Value = 150, history: false);
        Require(Equals(quality.SelectedItem, firstQuality) && Equals(fps.SelectedItem, firstFps) && volume.Value == 100 && !context.IsRecording, "Discard left a change behind.");
        volume.Value = 150; volume.Value = 100; await Task.Delay(40); Require(!bar.Visible, "Undoing a change by hand still asks to apply it.");
        volume.Value = 150; Field<Button>("_apply").PerformClick(); for (var i = 0; i < 60 && bar.Visible; i++) await Task.Delay(50);
        Require(!bar.Visible && Math.Abs(context.AudioMix.Microphone - 1.5) < .001, "Apply did not save the level."); Pass("capture and level changes wait for Apply, and Discard restores them");

        var launch = All(board).OfType<SettingRow>().Single(item => item.Input?.Name == "RecordOnLaunch"); var record = (CheckBox)launch.Input!; var before = record.Checked;
        typeof(Control).GetMethod("OnClick", Flags)!.Invoke(launch, [EventArgs.Empty]); Require(record.Checked != before && context.RecordOnLaunch == record.Checked, "Pressing a toggle's text did nothing."); record.Checked = before;
        var modes = page.Controls.Find("GamingModeChoices", true).Single().Controls.OfType<RoundedButton>().ToArray();
        modes[0].PerformClick(); await Task.Delay(40); Require(context.Creator.GamingMode == GamingModePreference.Off && modes[0].Emphasized, "Gaming Mode was not saved."); modes[1].PerformClick();
        page.Controls.Find("GamingExclusions", true).Single().Text = "one.exe, two.exe, ONE.exe"; ((Button)page.Controls.Find("SaveGamingExclusions", true).Single()).PerformClick();
        Require(context.Creator.GamingExclusions is ["one.exe", "two.exe"], "Excluded games were not saved.");
        var steps = (Button)page.Controls.Find("SeparateAudioSteps", true).Single(); var height = board.Height; var sonar = (SettingRow)steps.Parent!; var closed = sonar.Height;
        steps.PerformClick(); await Task.Delay(80); Require(sonar.Height > closed + 30, "The Sonar steps did not open."); Save("settings-steps"); steps.PerformClick(); await Task.Delay(80); Require(sonar.Height == closed && board.Height == height, "The Sonar steps did not close.");
        Pass("toggles, Gaming Mode, excluded games and Sonar steps");

        foreach (var theme in new[] { AppTheme.Light, context.Appearance.Theme }) { context.SetAppearance(context.Appearance with { Theme = theme }); await Task.Delay(400); if (theme == AppTheme.Light) Save("settings-light"); }
        File.WriteAllLines(Path.Combine(evidence, "settings-board.txt"), passed);
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetWindowLong(nint window, int index);
}
