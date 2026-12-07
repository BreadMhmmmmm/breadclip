using System.Reflection;
using InstantReplay.Tray;

// The editing pane's tool rail: every control stays reachable, one tool shows at
// a time, and opening, closing, docking and rapid switching leave it consistent.
internal static class EditorRailChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }
    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(child => All(child).Prepend(child));
    private static T Field<T>(PreviewEditor editor, string name) => (T)typeof(PreviewEditor).GetField(name, Flags)!.GetValue(editor)!;

    // Control name (or private field) and the one tool that must show it.
    private static readonly (EditorTool Tool, string[] Fields)[] Owners =
    [
        (EditorTool.Crop, ["_cropOnVideo", "_fitVideo", "_cropAspect", "_drawCrop", "_magnify", "_zoomAmount", "_zoomPercent", "_centerX", "_centerY"]),
        (EditorTool.Zoom, ["_zoomAction", "_motionZoom"]),
        (EditorTool.Speed, ["_speedAction", "_speedChoices"]),
        (EditorTool.Filters, ["_styleGrid", "_filterStrength", "_filterRange"]),
        (EditorTool.Text, ["_textLookBar", "_addText"]),
        (EditorTool.Blur, ["_blurLookBar", "_addBlur"]),
        (EditorTool.Highlights, ["_markerBefore", "_markerAfter"]),
        (EditorTool.Audio, ["_masterVolume", "_clipVolume", "_trackTools", "_duckAudio", "_duckLevel", "_limitAudio", "_voice"]),
        (EditorTool.Sounds, ["_soundPads"]),
        (EditorTool.Captions, ["_captionsOn", "_speakerLabels", "_captionTranscript", "_captionReview", "_captionRegenerate"]),
        (EditorTool.Export, ["_shareOutput", "_videoDetails"])
    ];

    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        window.OpenClip(window.Gallery.Clips.First()); await window.PreviewLoad;
        var transition = window.Controls.OfType<UiTransition>().Single(); await transition.Completion;
        for (var wait = 0; wait < 100 && Field<object?>(window.Editor, "_waveforms") is null; wait++) await Task.Delay(50);
        var editor = window.Editor; var rail = editor.Rail; window.Preview.Pause();
        var passed = new List<string>();
        void Pass(string text) { passed.Add("PASS " + text); Console.WriteLine(passed[^1]); }
        EditorRailButton Tool(EditorTool tool) => rail.Buttons.Single(button => button.Tool == tool);
        void Save(string name)
        {
            using var image = new Bitmap(window.Width, window.Height); window.DrawToBitmap(image, new(Point.Empty, window.Size));
            image.Save(Path.Combine(evidence, name + ".png"));
        }
        async Task OpenAsync(EditorTool tool)
        {
            if (!window.InspectorExpanded || editor.SelectedTool != tool) Tool(tool).PerformClick();
            await Task.Yield(); await transition.Completion; await window.InspectorMotion; await editor.SectionTransition; await Task.Delay(60);
        }
        async Task ExpandAllAsync()
        {
            foreach (var group in All(editor).OfType<EditorToolGroup>().Where(group => group.Visible && !group.Bare).ToArray()) group.SetExpanded(true, animate: false);
            await Task.Delay(40);
        }

        // Frames from the middle of each pane motion, for visual review.
        var captured = new Dictionary<string, int>(); var motionLabel = "";
        void Frame(object? sender, EventArgs e)
        {
            if (motionLabel.Length == 0 || !transition.Animating) return;
            var count = captured[motionLabel] = captured.GetValueOrDefault(motionLabel) + 1;
            if (count is not (2 or 6 or 12) || transition.CaptureFrame() is not { } image) return;
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
            using var file = File.Create(Path.Combine(evidence, $"motion-{motionLabel}-{count:00}.png")); encoder.Save(file);
        }
        await OpenAsync(EditorTool.Crop);
        transition.FramePresented += Frame;
        var workspace = All(window).OfType<TimelineWorkspace>().Single(); var host = editor.Parent!;
        var widths = new HashSet<int>(); void Moved(object? sender, EventArgs e) { if (motionLabel.Length > 0 && workspace.PaneMoving && workspace.Stage is { Up: true } stage && widths.Add((int)stage.Shown)) captured[motionLabel] = captured.GetValueOrDefault(motionLabel) + 1; }
        System.Windows.Media.CompositionTarget.Rendering += Moved;
        async Task MotionAsync(string label, Action start) { widths.Clear(); motionLabel = label; start(); await Task.Delay(60); await transition.Completion; await window.InspectorMotion; motionLabel = ""; await Task.Delay(120); }
        try
        {
            foreach (var side in new[] { "left", "right" })
            {
                await MotionAsync(side + "-close", window.ToggleInspector); await MotionAsync(side + "-open", window.ToggleInspector);
                await MotionAsync(side + "-move", ((Button)editor.Controls.Find("MoveEditorTools", true).Single()).PerformClick);
            }
        }
        finally { transition.FramePresented -= Frame; System.Windows.Media.CompositionTarget.Rendering -= Moved; }
        Console.WriteLine("Motion frames: " + string.Join(", ", captured.Select(entry => entry.Key + "=" + entry.Value)));
        Require(!UiMotion.Enabled || captured.Count == 6 && captured.Values.All(count => count > 2), "A pane motion did not play.");

        Require(rail.Buttons.Count == 12 && rail.Buttons.All(button => button.Visible && button.AccessibleName!.Length > 0), "The rail lost a tool.");
        foreach (var entry in EditorToolRail.Tools)
        {
            await OpenAsync(entry.Tool);
            Require(editor.SelectedTool == entry.Tool && Tool(entry.Tool).Selected && rail.Buttons.Count(button => button.Selected) == 1, entry.Title + " did not open alone.");
            Require(editor.Controls.Find("EditorToolTitle", true).Single().Text == entry.Title, entry.Title + " has the wrong heading.");
            Save("tool-" + entry.Tool);
            await ExpandAllAsync(); Save("tool-" + entry.Tool + "-all");
            foreach (var (tool, fields) in Owners)
                foreach (var name in fields)
                {
                    var control = Field<Control>(editor, name);
                    Require(control.Visible == (tool == entry.Tool), $"{name} is {(control.Visible ? "shown" : "missing")} in {entry.Title}.");
                }
            var viewport = editor.Controls.Find("EditorSection" + editor.SelectedSection, true).Single();
            foreach (var group in All(viewport).OfType<EditorToolGroup>().Where(group => group.Visible && group.Parent is FlowLayoutPanel))
                Require(group.Width >= viewport.Width - SystemInformation.VerticalScrollBarWidth - 24, $"{group.Name}{group.Text} is {group.Width} wide in a {viewport.Width} pane in {entry.Title}.");
            foreach (var control in All(viewport).Where(control => control.Visible && control.Width > 0 && control.Parent is not UpDownBase))
            {
                var bounds = viewport.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
                Require(bounds.Right <= viewport.ClientSize.Width + 1, $"{control.GetType().Name} '{control.Name}{control.Text}' is cut off in {entry.Title}: {bounds}.");
            }
        }
        var times = All(editor).OfType<ClipTimeInput>().Count(); Require(times == 11, $"Trim, Zoom, Speed, Text, Blur and Sound effects should have 2, 2, 2, 2, 2 and 1 time fields; {times} exist.");
        Pass("nine tools and Export; every editing control appears in exactly one tool, uncropped");

        foreach (var right in new[] { false, true })
        {
            if (right) { ((Button)editor.Controls.Find("MoveEditorTools", true).Single()).PerformClick(); await Task.Delay(40); await transition.Completion; await Task.Delay(80); Save("docked-right"); }
            await OpenAsync(EditorTool.Zoom);
            var place = Tool(EditorTool.Zoom).PointToScreen(Point.Empty);
            Tool(EditorTool.Zoom).PerformClick(); await Task.Yield();
            await window.InspectorMotion; await Task.Delay(80);
            Require(!window.InspectorExpanded && editor.Width == workspace.ClosedPaneWidth, $"Pressing the open tool left a {editor.Width} px pane.");
            Require(Tool(EditorTool.Zoom).PointToScreen(Point.Empty) == place, "The rail moved when the pane closed.");
            Require(rail.Buttons.All(button => !button.Selected), "A hidden pane still shows an open tool.");
            Save(right ? "collapsed-right" : "collapsed-left");
            Tool(EditorTool.Captions).PerformClick(); await Task.Yield(); await window.InspectorMotion; await Task.Delay(80);
            Require(window.InspectorExpanded && editor.SelectedTool == EditorTool.Captions, "A rail tool did not reopen the pane.");
        }
        ((Button)editor.Controls.Find("MoveEditorTools", true).Single()).PerformClick(); await Task.Delay(40); await transition.Completion; await Task.Delay(80);
        Pass("open tool closes the pane, any tool reopens it, and the rail stays put on both sides");

        Tool(EditorTool.Crop).Focus();
        var key = typeof(Control).GetMethod("OnKeyDown", Flags)!;
        void Press(Keys keys) => key.Invoke(rail.Buttons.Single(button => button.Focused), [new KeyEventArgs(keys)]);
        Press(Keys.Up); Require(Tool(EditorTool.Export).Focused, "Up did not wrap to the last tool.");
        Press(Keys.Home); Press(Keys.Down); Require(Tool(EditorTool.Trim).Focused && rail.Buttons.Count(button => button.TabStop) == 1, "Arrow keys or the single tab stop failed.");
        Press(Keys.End); Require(Tool(EditorTool.Export).Focused, "End did not reach the last tool.");
        editor.Timeline.Focus(); await OpenAsync(EditorTool.Crop); editor.Timeline.Focus();
        for (var step = 1; step <= 12; step++)
        {
            Require(window.TryEditorShortcut(Keys.Control | Keys.Tab), "Ctrl+Tab was not handled."); await editor.SectionTransition;
            Require(editor.SelectedTool == EditorToolRail.Tools[(Array.FindIndex(EditorToolRail.Tools.ToArray(), entry => entry.Tool == EditorTool.Crop) + step) % 12].Tool, $"Ctrl+Tab step {step} opened {editor.SelectedTool}.");
        }
        Require(window.TryEditorShortcut(Keys.Control | Keys.Shift | Keys.Tab), "Ctrl+Shift+Tab was not handled."); await editor.SectionTransition;
        Require(editor.SelectedTool == EditorTool.Export, "Ctrl+Shift+Tab did not go back."); Save("export-options");
        var qualities = Enumerable.Range(0, 5).Select(i => (RoundedButton)editor.Controls.Find("ShareQuality" + i, true).Single()).ToArray();
        Require(qualities.Select(button => button.Enabled).SequenceEqual([true, true, true, false, false]) && qualities[4].AccessibleDescription!.StartsWith("Unavailable"), "A 1080p clip offers a larger export size.");
        Pass("arrow, Home, End, Ctrl+Tab and Ctrl+Shift+Tab");

        foreach (var delay in new[] { 0, 15, 45, 120 })
        {
            foreach (var button in rail.Buttons.Concat(rail.Buttons.Reverse().Skip(1))) { if (button.Tool != editor.SelectedTool || delay > 0 && !button.Selected) { if (!button.Selected) button.PerformClick(); } await Task.Delay(delay); }
            await editor.SectionTransition; await Task.Delay(260);
            Require(window.InspectorExpanded && editor.SelectedTool == EditorTool.Crop && Tool(EditorTool.Crop).Selected, $"Rapid switching at {delay} ms ended on {editor.SelectedTool}.");
            Require(Field<Control>(editor, "_cropOnVideo").Visible && !Field<Control>(editor, "_speedChoices").Visible, "Rapid switching mixed two tools.");
        }
        for (var i = 0; i < 6; i++) { window.ToggleInspector(); await Task.Delay(50); }
        await Task.Delay(900); await transition.Completion;
        Require(editor.Width == (window.InspectorExpanded ? workspace.OpenPaneWidth : workspace.ClosedPaneWidth), "Rapid pane toggling left the wrong width.");
        if (!window.InspectorExpanded) await OpenAsync(EditorTool.Crop);
        Pass("rapid tool switching and pane toggling settle on the last request");

        await OpenAsync(EditorTool.Crop); Field<Button>(editor, "_cropOnVideo").PerformClick();
        Require(window.Preview.CropMode, "Draw crop did not start."); await OpenAsync(EditorTool.Trim);
        Require(!window.Preview.CropMode, "Leaving Crop kept an unfinished crop.");
        Require(rail.Buttons.All(button => !button.Edited), "An untouched clip is marked as edited: " + string.Join(",", rail.Buttons.Where(button => button.Edited).Select(button => button.Tool)));
        var trim = Field<NumericUpDown>(editor, "_start"); trim.Value = 2; await Task.Delay(260);
        Require(Tool(EditorTool.Trim).Edited && editor.HasChanges, "A trimmed clip has no Trim marker.");
        await OpenAsync(EditorTool.Zoom); Field<Control>(editor, "_zoomAction").GetType().GetMethod("PerformClick", Type.EmptyTypes)!.Invoke(Field<Control>(editor, "_zoomAction"), null);
        await Task.Delay(500); Require(Tool(EditorTool.Zoom).Edited && Field<Control>(editor, "_removeZoom").Visible, "An added zoom has no marker or no way to remove it."); Require(Field<Control>(editor, "_smoothIn").Visible && Field<Control>(editor, "_smoothOut").Visible, "A selected zoom does not offer its glides."); Save("zoom-edited");
        await OpenAsync(EditorTool.Captions); editor.Timeline.ClearMotionSelection(); editor.Timeline.SelectMotion(1, 0); await Task.Delay(40); await editor.SectionTransition; await Task.Delay(80);
        Require(editor.SelectedTool == EditorTool.Zoom, "Selecting a zoom on the timeline opened " + editor.SelectedTool + ".");
        Tool(EditorTool.Zoom).PerformClick(); await Task.Yield(); await window.InspectorMotion; await Task.Delay(80);
        editor.Timeline.ClearMotionSelection(); editor.Timeline.SelectMotion(1, 0); await Task.Delay(100); await window.InspectorMotion; await Task.Delay(80);
        Require(window.InspectorExpanded && editor.SelectedTool == EditorTool.Zoom, "Selecting a range did not reopen the hidden pane.");
        editor.Timeline.Focus(); window.TryEditorShortcut(Keys.Control | Keys.Z); window.TryEditorShortcut(Keys.Control | Keys.Z);
        Require(!Tool(EditorTool.Zoom).Edited && !Tool(EditorTool.Trim).Edited && !editor.HasChanges, "Undo left an edited marker.");
        window.TryEditorShortcut(Keys.Control | Keys.Y); Require(Tool(EditorTool.Trim).Edited, "Redo did not restore the marker.");
        window.TryEditorShortcut(Keys.Control | Keys.Z);
        Pass("edited markers follow edits, undo and redo; a timeline range opens its tool; leaving Crop cancels drawing");

        var requested = 0; var compress = typeof(PreviewEditor).GetField("CompressRequested", Flags)!;
        var original = compress.GetValue(editor); compress.SetValue(editor, (Action)(() => requested++));
        try { Require(window.TryEditorShortcut(Keys.Control | Keys.Shift | Keys.S) && requested == 1, "Ctrl+Shift+S did not ask to compress."); }
        finally { compress.SetValue(editor, original); }
        Require(original is not null, "Nothing handles the compress shortcut.");
        Pass("Ctrl+Shift+S reaches compression");

        foreach (var size in new[] { new Size(1920, 1032), new Size(1366, 720), window.MinimumSize })
        {
            window.Size = size; await Task.Delay(250);
            foreach (var tool in new[] { EditorTool.Crop, EditorTool.Audio }) { await OpenAsync(tool); Save($"size-{size.Width}x{size.Height}-{tool}"); }
            Require(rail.Buttons.All(button => button.Bottom <= rail.Height && button.Height >= 24), $"The rail does not fit at {size}.");
        }
        Pass("rail fits at 1920x1032, 1366x720 and the minimum window");
        File.WriteAllLines(Path.Combine(evidence, "editor-rail.txt"), passed);
    }
}
