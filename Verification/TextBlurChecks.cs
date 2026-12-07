using System.Diagnostics;
using System.Reflection;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Tray;
using WpfPoint = System.Windows.Point;

// Text and blur on the real editor: every gesture, the pane, the timeline, undo, and saved files from both encoders.
internal static class TextBlurChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }
    private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Flags)!.GetValue(owner)!;
    private static object? Call(object owner, string name, params object?[] values) => owner.GetType().GetMethod(name, Flags)!.Invoke(owner, values);

    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        var area = Screen.FromControl(window).WorkingArea; window.WindowState = FormWindowState.Normal; window.Location = area.Location; window.Size = area.Size; window.Activate();
        window.OpenClip(window.Gallery.Clips.First()); await window.PreviewLoad; await window.Controls.OfType<UiTransition>().Single().Completion;
        var editor = window.Editor; var preview = window.Preview; var edits = (IOnVideoEdits)editor; var timeline = editor.Timeline;
        for (var wait = 0; wait < 100 && (Field<object?>(editor, "_waveforms") is null || Field<Array>(editor, "_film").Length == 0); wait++) await Task.Delay(50);
        preview.Pause(); if (!window.InspectorExpanded) window.ToggleInspector(); await window.InspectorMotion; await Task.Delay(300);
        void Pass(string text) => Console.WriteLine("PASS " + text);
        void Save(string name)
        {
            window.Refresh(); using var image = new Bitmap(window.Width, window.Height);
            using (var graphics = Graphics.FromImage(image)) graphics.CopyFromScreen(window.Location, Point.Empty, window.Size);
            image.Save(Path.Combine(evidence, name + ".png"));
        }
        int Steps() => Field<int>(editor, "_historyAt"); void Flush() => Call(editor, "FlushHistory"); void Go(int by) => Call(editor, "NavigateHistory", by);
        void One(int before, string name) { Flush(); Require(Steps() == before + 1, $"{name} made {Steps() - before} undo steps instead of one."); }
        async Task Open(EditorTool tool) { await editor.ShowToolAsync(tool); await Task.Delay(800); }
        async Task Drag(WpfPoint from, WpfPoint to, string? shot = null)
        {
            var layer = editor.OnVideo!; Require(layer.Press(from), $"Nothing to hold at {from.X:0},{from.Y:0}.");
            for (var i = 1; i <= 24; i++) { layer.Drag(from + (to - from) * (i / 24d)); await Task.Delay(6); }
            if (shot is not null) { await Task.Delay(120); Save(shot); }
            layer.Release(); await Task.Delay(250);
        }
        async Task Seek(double at) { preview.Seek(TimeSpan.FromSeconds(at)); await Task.Delay(450); }
        Control Find(string name) => editor.Controls.Find(name, true).Single();
        WpfPoint In(double x, double y) { var p = preview.PictureArea; return new(p.X + p.Width * x, p.Y + p.Height * y); }
        var duration = edits.Duration; await Seek(1);

        // Blur
        await Open(EditorTool.Blur); Save("blur-empty"); var steps = Steps();
        await Drag(In(.2, .3), In(.45, .5), "blur-drawing"); One(steps, "Drawing a blur");
        var blur = edits.Blurs.Single(); Require(Math.Abs(blur.Area.Left - .2) < .004 && Math.Abs(blur.Area.Bottom - .5) < .004, $"The box is {blur.Area}."); Require(blur.Start == 0 && Math.Abs(blur.End - duration) < .001 && edits.SelectedBlur == 0, "A new blur does not hide the whole clip."); Save("blur-chosen");
        steps = Steps(); await Drag(In(.3, .4), In(.5, .6)); One(steps, "Moving a blur"); blur = edits.Blurs.Single(); Require(Math.Abs(blur.Area.Left - .4) < .004 && Math.Abs(blur.Area.Right - .65) < .004, $"The moved box is {blur.Area}.");
        await Drag(In(.65, .7), In(.75, .8)); blur = edits.Blurs.Single(); Require(Math.Abs(blur.Area.Right - .75) < .006 && Math.Abs(blur.Area.Left - .4) < .004, $"The pulled box is {blur.Area}.");
        await Drag(In(.5, .6), In(1.4, 1.4)); blur = edits.Blurs.Single(); Require(blur.Area.Right <= 1 && blur.Area.Bottom <= 1 && Math.Abs(blur.Area.Right - blur.Area.Left - .35) < .006, $"The box left the picture: {blur.Area}."); Go(-1);
        steps = Steps(); await Drag(In(.1, .1), In(.101, .101)); Require(edits.Blurs.Count == 1 && Steps() == steps, "A slip of the hand made a box."); Require(editor.OnVideo!.Press(In(.5, .6)), "The box could not be chosen."); editor.OnVideo!.Release(); await Task.Delay(300); Require(edits.SelectedBlur == 0, "A press did not choose the box.");
        foreach (var look in new[] { "Pixels", "Solid", "Blur" }) { Find("BlurLookChoices").Controls.OfType<RoundedButton>().Single(b => b.Text == look).PerformClick(); await Task.Delay(450); Require(edits.Blurs.Single().Look.ToString() == look, look + " was not used."); Save("blur-" + look.ToLowerInvariant()); }
        ((RoundedButton)Find("BlurDuplicate")).PerformClick(); await Task.Delay(200); Require(edits.Blurs.Count == 2 && edits.SelectedBlur >= 0, "Duplicate did not add a blur."); Save("blur-two");
        Field<NumericUpDown>(editor, "_blurOut").Value = 3; await Task.Delay(200); Field<NumericUpDown>(editor, "_blurIn").Value = 2; await Task.Delay(300); Require(edits.Blurs.Count(b => Math.Abs(b.Start - 2) < .02 && Math.Abs(b.End - 3) < .02) == 1, "From and To did not place the copy: " + string.Join(", ", edits.Blurs));
        await Seek(1); Require(edits.Blurs.Count(b => b.Covers(1)) == 1, "The shortened blur still covers."); await Seek(2.5); Save("blur-timed");
        var kept = edits.Blurs.ToArray(); Require(editor.DeleteSelection() && edits.Blurs.Count == 1, "Delete did not remove the copy."); Go(-1); Require(edits.Blurs.SequenceEqual(kept), "Undo did not bring the copy back.");
        Pass("Blur: draw, move, resize, stay inside, three looks, duplicate, times, delete and undo");

        // A crop must not move what is hidden.
        while (Steps() > 0) Go(-1); Require(edits.Blurs.Count == 0, "Undo to the start left a blur."); preview.SetCrop(new(.25, .25, .75, .75)); await Open(EditorTool.Blur); await Seek(1);
        await Drag(In(.2, .2), In(.6, .6), "blur-cropped"); blur = edits.Blurs.Single(); Require(Math.Abs(blur.Area.Left - .35) < .004 && Math.Abs(blur.Area.Right - .55) < .004, $"In a cropped picture the box is {blur.Area}.");
        while (Steps() > 0) Go(-1); preview.SetCrop(new()); Flush(); await Task.Delay(200); Pass("Blur: right place in a cropped picture");

        // Text
        await Open(EditorTool.Text); await Seek(1); Save("text-empty"); steps = Steps(); var looks = Find("TextLookChoices").Controls.OfType<RoundedButton>().ToArray();
        looks[0].PerformClick(); await Task.Delay(700); One(steps, "Adding text"); var words = Field<TextBox>(editor, "_textWords");
        Require(edits.Texts.Count == 1 && words.Focused && words.SelectedText == "Your text", $"New text is not ready to type over: {edits.Texts.Count}, focus {words.Focused}, \"{words.SelectedText}\"."); Save("text-new");
        words.SelectedText = "Clutch!"; await Task.Delay(250); Require(edits.Texts[0].Text == "Clutch!" && edits.TextCaret == 7, $"Typing gave \"{edits.Texts[0].Text}\", caret {edits.TextCaret}."); Save("text-typed");
        var text = edits.Texts[0]; Require(Math.Abs(text.Start - 1) < .05 && Math.Abs(text.End - text.Start - 3) < .001, $"Text runs from {text.Start} to {text.End}.");
        Flush(); steps = Steps(); await Drag(In(.5, .5), In(.3, .25), "text-drag"); One(steps, "Moving text"); text = edits.Texts[0]; Require(Math.Abs(text.X - .3) < .005 && Math.Abs(text.Y - .25) < .005, $"The text is at {text.X:0.000}, {text.Y:0.000}.");
        await Drag(In(.3, .25), In(.501, .7), "text-guide"); Require(edits.Texts[0].X == .5, "The text did not rest in the middle.");
        var box = TextPainter.Bounds(edits.Texts[0], preview.TextFrame); var size = edits.Texts[0].Size; var mid = new WpfPoint(box.X + box.Width / 2, box.Y + box.Height / 2);
        await Drag(box.BottomRight, mid + (box.BottomRight - mid) * 1.8); Require(Math.Abs(edits.Texts[0].Size / size - 1.8) < .04, $"The size changed {edits.Texts[0].Size / size:0.00} times."); Save("text-large");
        await Drag(In(.5, .7), In(3, 3)); box = TextPainter.Bounds(edits.Texts[0], preview.TextFrame); Require(preview.TextFrame.Contains(new System.Windows.Rect(box.X + 1, box.Y + 1, box.Width - 2, box.Height - 2)), "The text left the picture."); Go(-1);
        for (var i = 1; i < 4; i++) { looks[i].PerformClick(); await Task.Delay(450); Require((int)edits.Texts[0].Look == i && edits.Texts.Count == 1, "A style was not used."); Save("text-look-" + i); }
        var colours = Field<ColourChoices>(editor, "_textColour"); for (var i = 5; i >= 1; i--) { var p = colours.MiddleOf(i); Call(colours, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0)); await Task.Delay(60); } await Task.Delay(400); Require(edits.Texts[0].Colour == 0xFFD60A, "The colour was not used."); Save("text-colour");
        words.Text = "First line\r\nSecond line\r\n\r\nFourth"; await Task.Delay(250); Require(edits.Texts[0].Text == "First line\nSecond line\n\nFourth", "Lines were lost."); for (var i = 0; i <= words.TextLength; i++) { words.Select(i, 0); editor.OnVideo!.Refresh(); await Task.Delay(4); } Save("text-lines");
        words.Text = string.Concat(Enumerable.Repeat("A very long line that has to wrap. ", 6))[..200]; await Task.Delay(250); Save("text-long"); words.Text = ""; await Task.Delay(250); Require(edits.Texts.Count == 1, "Empty words removed the block."); Save("text-none"); words.Text = "Emoji 😀 fine"; await Task.Delay(250); Save("text-emoji");
        // Keys typed in the box stay in the box.
        words.Focus(); Require(!window.TryEditorShortcut(Keys.Delete) && !window.TryEditorShortcut(Keys.I) && !window.TryEditorShortcut(Keys.Control | Keys.Z), "Typing reached the editor's shortcuts."); Flush();
        ((EditorActionButton)Find("AddText")).PerformClick(); await Task.Delay(500); Require(edits.Texts.Count == 2 && Math.Abs(edits.Texts[0].Y - edits.Texts[1].Y) > .05, "A second text hides the first."); Save("text-two");
        steps = Steps(); ((RoundedButton)Find("RemoveText")).PerformClick(); await Task.Delay(150); One(steps, "Deleting text"); Require(edits.Texts.Count == 1, "The text was not deleted."); Pass("Text: add, type, move, guides, size, styles, colours, lines, long, empty, second, delete");

        // Timeline: a drag across the empty row makes one, and blocks can share a moment.
        while (Steps() > 0) Go(-1); await Task.Delay(200);
        int Tx(double seconds) => (int)Math.Round((float)Call(timeline, "X", seconds)!); int Ty(int lane) => (int)Call(timeline, "LaneTop", lane)! + (int)timeline.GetType().GetProperty("MotionHeight", Flags)!.GetValue(timeline)! / 2;
        async Task Pull(int lane, double from, double to, int y = 0)
        {
            void M(string handler, int x, MouseButtons button) => Call(timeline, handler, new MouseEventArgs(button, 1, x, Ty(lane) + y, 0)); int a = Tx(from), b = Tx(to);
            M("OnMouseMove", a, MouseButtons.None); M("OnMouseDown", a, MouseButtons.Left); for (var i = 1; i <= 12; i++) { M("OnMouseMove", a + (b - a) * i / 12, MouseButtons.Left); await Task.Delay(4); } M("OnMouseUp", b, MouseButtons.Left); await Task.Delay(500);
        }
        await Pull(5, duration * .2, duration * .4); Require(edits.Texts.Count == 1 && Math.Abs(edits.Texts[0].Start - duration * .2) < .06, "Dragging the text row did not add text."); Save("lane-text");
        steps = Steps(); await Pull(5, duration * .3, duration * .5); One(steps, "Moving the text block"); Require(Math.Abs(edits.Texts[0].Start - duration * .4) < .08, $"The block moved to {edits.Texts[0].Start:0.00}; cursor {Cursor.Position}.");
        for (var again = 0; again < 12; again++) { Go(-1); await Task.Delay(120); await Pull(5, duration * .3, duration * .5); Require(Math.Abs(edits.Texts[0].Start - duration * .4) < .08, $"Try {again}: the block moved to {edits.Texts[0].Start:0.00}; cursor {Cursor.Position}, view {timeline.ViewFraction}."); }
        await Pull(5, duration * .7, duration * .5); Require(edits.Texts.Count == 2 && edits.Texts[0].End > edits.Texts[1].Start, "Text blocks cannot share a moment."); Require(edits.SelectedText == 1, "The new block is not the chosen one."); Save("lane-stacked");
        await Open(EditorTool.Blur); Save("lanes-blur"); await Pull(6, duration * .1, duration * .3); Require(edits.Blurs.Count == 1, "Dragging the blur row did not add a blur."); Save("lanes-both"); while (Steps() > 0) Go(-1); Require(edits.Texts.Count + edits.Blurs.Count == 0, "Undo left something behind.");
        Pass("Timeline: draw, move, overlap, undo");

        // Saved files.
        await Seek(1); var source = preview.LoadedPath!; var fps = preview.PreviewFrameRate; Console.WriteLine($"source {preview.SourceSize} {fps:0.##} fps {duration:0.00} s");
        TextSection T(double a, double b, string t, TextLook l, uint c, double x, double y, double s, bool fade = true) => new(a, b, t, l, c, x, y, s, fade);
        var all = new[] { T(0, duration, "Clean words", TextLook.Clean, 0xFFFFFF, .25, .15, .08, false), T(0, duration, "OUTLINE", TextLook.Outline, 0xFFD60A, .75, .15, .1, false), T(0, duration, "Label\ntwo lines", TextLook.Label, 0xFFFFFF, .2, .85, .06, false), T(0, duration, "Highlight", TextLook.Highlight, 0xFF6FB5, .8, .85, .07, false), T(1, 2, "Timed", TextLook.Clean, 0x32D74B, .5, .5, .12) };
        var hide = new[] { new BlurSection(0, duration, new(.1, .35, .3, .6), BlurLook.Blur), new BlurSection(0, duration, new(.4, .25, .6, .42), BlurLook.Pixels), new BlurSection(1, 2, new(.7, .35, .9, .6), BlurLook.Solid) };
        var whole = new VideoEdit(TimeSpan.Zero, TimeSpan.FromSeconds(duration), new(), 1, new Dictionary<int, double>(), DrawText: TextPainter.Picture);
        var cases = new (string Name, VideoEdit Edit)[]
        {
            ("plain", whole with { Crop = new(0, 0, 1, .998) }), ("overlays", whole with { Texts = all, Blurs = hide }), ("trimmed", whole with { Start = TimeSpan.FromSeconds(.5), End = TimeSpan.FromSeconds(2.5), Texts = all, Blurs = hide }),
            ("cropped", whole with { Crop = new(.05, .2, .65, .8), Texts = all, Blurs = hide }), ("zoomed", whole with { ZoomRanges = [new(0, duration, 1.6, .3, .5, false, false)], Filters = [new(0, duration, VideoFilter.Mono, 1)], Texts = all, Blurs = hide }),
            ("slow", whole with { Speeds = [new(1, 2, .5)], Texts = all, Blurs = hide }),
        };
        var log = new JsonLog(TextWriter.Null);
        foreach (var direct in new[] { true, false })
        {
            Mp4Transcoder.AvoidDirectEncoder = !direct;
            foreach (var (name, edit) in cases)
            {
                var target = Path.Combine(evidence, $"{name}-{(direct ? "nvenc" : "mf")}.mp4"); var clock = Stopwatch.StartNew(); await Mp4Transcoder.EditAsync(source, target, edit, log, null, CancellationToken.None); Console.WriteLine($"{Path.GetFileName(target)}: {clock.Elapsed.TotalSeconds:0.00} s, {new FileInfo(target).Length / 1e6:0.0} MB");
            }
        }
        Mp4Transcoder.AvoidDirectEncoder = false; Pass("Exports written");
        // The same edits in the preview, to compare with the saved frames.
        await Open(EditorTool.Export); preview.SetOverlays(all, hide);
        async Task Picture(string name, double at)
        {
            await Seek(at); await Task.Delay(500); var p = preview.PictureArea; var layer = editor.OnVideo!; var corner = layer.PointToScreen(p.TopLeft); var far = layer.PointToScreen(p.BottomRight);
            using var image = new Bitmap((int)Math.Round(far.X - corner.X), (int)Math.Round(far.Y - corner.Y)); using (var g = Graphics.FromImage(image)) g.CopyFromScreen((int)Math.Round(corner.X), (int)Math.Round(corner.Y), 0, 0, image.Size); image.Save(Path.Combine(evidence, name + ".png"));
        }
        await Picture("preview-overlays", 1.5); await Picture("preview-overlays-late", 2.5); preview.SetCrop(new(.05, .2, .65, .8)); await Task.Delay(400); await Picture("preview-cropped", 1.5); preview.SetCrop(new()); preview.SetOverlays([], []); Save("done");
    }
}
