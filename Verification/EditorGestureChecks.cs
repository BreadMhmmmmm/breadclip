using System.Diagnostics;
using System.Reflection;
using InstantReplay.Poc.Encoding;
using InstantReplay.Tray;
using WpfPoint = System.Windows.Point;

// Every on-video tool: press, drag and release on the real editor, with one undo
// step for each gesture and the frame times while the hand is moving.
internal static class EditorGestureChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }
    private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Flags)!.GetValue(owner)!;
    private static object? Call(object owner, string name, params object?[] values) => owner.GetType().GetMethod(name, Flags)!.Invoke(owner, values);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint state);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern void mouse_event(uint flags, int x, int y, uint data, nuint extra);

    // A sleeping screen draws no video, and a real cursor over the video ends a simulated drag.
    internal static Task RunAsync(RecorderWindow window, string evidence) => AwakeAsync(window, () => RunToolsAsync(window, evidence));
    internal static async Task AwakeAsync(RecorderWindow window, Func<Task> run)
    {
        var cursor = Cursor.Position; SetThreadExecutionState(0x80000003); mouse_event(1, 1, 0, 0, 0); mouse_event(1, -1, 0, 0, 0); await Task.Delay(4000);
        var screen = Screen.FromControl(window).Bounds; Cursor.Position = new(screen.Left + 1, screen.Bottom - 2);
        try { await run(); }
        finally { Cursor.Position = cursor; SetThreadExecutionState(0x80000000); }
    }
    private static async Task RunToolsAsync(RecorderWindow window, string evidence)
    {
        var area = Screen.FromControl(window).WorkingArea; window.WindowState = FormWindowState.Normal; window.Location = area.Location; window.Size = area.Size;
        window.OpenClip(window.Gallery.Clips.First()); await window.PreviewLoad;
        await window.Controls.OfType<UiTransition>().Single().Completion;
        var editor = window.Editor; var preview = window.Preview; var edits = (IOnVideoEdits)editor;
        for (var wait = 0; wait < 100 && (Field<object?>(editor, "_waveforms") is null || Field<Array>(editor, "_film").Length == 0); wait++) await Task.Delay(50);
        preview.Pause(); if (!window.InspectorExpanded) window.ToggleInspector(); await window.InspectorMotion; await Task.Delay(200);
        var passed = new List<string>();
        void Pass(string text) { passed.Add("PASS " + text); Console.WriteLine(passed[^1]); }
        void Save(string name)
        {
            window.Refresh();
            using var image = new Bitmap(window.Width, window.Height);
            using (var graphics = Graphics.FromImage(image)) graphics.CopyFromScreen(window.Location, Point.Empty, window.Size);
            image.Save(Path.Combine(evidence, name + ".png"));
        }
        int Steps() => Field<int>(editor, "_historyAt");
        async Task Open(EditorTool tool) { await editor.ShowToolAsync(tool); await Task.Delay(650); }
        // Drag like a hand: many small moves at the display's pace, with the gaps between drawn frames.
        async Task Gesture(string name, WpfPoint from, WpfPoint to, bool flick = false, string? picture = null)
        {
            var layer = editor.OnVideo!; var gaps = new List<double>(); long last = 0; var frame = TimeSpan.Zero;
            // WPF can raise this more than once for one frame, so count each frame time once.
            void Drawn(object? sender, EventArgs args) { var time = ((System.Windows.Media.RenderingEventArgs)args).RenderingTime; if (time == frame) return; frame = time; var now = Stopwatch.GetTimestamp(); if (last != 0) gaps.Add(Stopwatch.GetElapsedTime(last, now).TotalMilliseconds); last = now; }
            Require(layer.Press(from), $"{name}: nothing to hold at {from.X:0},{from.Y:0}.");
            System.Windows.Media.CompositionTarget.Rendering += Drawn;
            try
            {
                var moves = flick ? 8 : 40;
                for (var i = 1; i <= moves; i++) { var t = i / (double)moves; if (!flick) t = t * t * (3 - 2 * t); layer.Drag(from + (to - from) * t); await Task.Delay(flick ? 6 : 8); }
                if (picture is not null) { var kept = gaps.Count; Save(picture); while (gaps.Count > kept) gaps.RemoveAt(gaps.Count - 1); last = 0; if (!flick) await Task.Delay(90); }
                layer.Release(); last = 0; await Task.Delay(700);
            }
            finally { System.Windows.Media.CompositionTarget.Rendering -= Drawn; }
            gaps.Sort(); if (gaps.Count > 4) Console.WriteLine($"{name}: {gaps.Count} frames, median {gaps[gaps.Count / 2]:0.0} ms, 95% {gaps[(int)(gaps.Count * .95)]:0.0} ms, worst {gaps[^1]:0.0} ms");
        }
        void OneStep(int before, string name) => Require(Steps() == before + 1, $"{name} made {Steps() - before} undo steps instead of one.");
        void Undo() => Call(editor, "NavigateHistory", -1);
        var duration = edits.Duration; OnVideoLayer Layer() => editor.OnVideo!;

        // Crop: the frame is ready as soon as the tool opens.
        await Open(EditorTool.Crop); Require(preview.CropMode, "The crop frame did not appear with its tool."); Save("crop-ready");
        var crop = Field<CropOverlay>(preview, "_crop"); var whole = VideoFraming.Fit(crop.ActualWidth, crop.ActualHeight, crop.VideoWidth, crop.VideoHeight);
        WpfPoint InVideo(double x, double y) => new(whole.X + whole.Width * x, whole.Y + whole.Height * y);
        var steps = Steps(); Require(crop.BeginSelection(InVideo(.002, .002)), "The crop corner could not be held.");
        for (var i = 1; i <= 20; i++) { crop.MoveSelection(InVideo(.002 + i * .01, .002 + i * .01)); await Task.Delay(8); }
        Save("crop-drag"); crop.CompleteSelection(); await Task.Delay(260);
        Require(Math.Abs(preview.Crop.Left - .2) < .004 && Math.Abs(preview.Crop.Top - .2) < .004, $"The corner did not follow the hand: {preview.Crop}."); OneStep(steps, "Crop");
        Field<ComboBox>(editor, "_cropAspect").SelectedIndex = 3; await Task.Delay(600); Save("crop-portrait"); Require(preview.CropMode, "Choosing a shape closed the frame.");
        preview.Play(); await Task.Delay(400); Require(!preview.CropMode, "Playing kept the frame over the result."); Save("crop-playing");
        preview.Pause(); await Task.Delay(400); Require(preview.CropMode, "Pausing did not bring the frame back.");
        Undo(); Undo(); await Task.Delay(400); Require(preview.Crop == new VideoCrop(), "Undo did not restore the whole picture.");
        Pass("Crop: frame appears, follows the hand, glides to a shape, hides while playing, one undo step");
        // Every shape card, pressed again and again in mixed orders, always gives the same frame.
        var cards = editor.Controls.Find("CropAspectChoices", true).Single().Controls.OfType<RoundedButton>().ToArray(); Require(cards.Length == 4, "The crop cards were not found.");
        var video = preview.SourceSize; var expected = new Dictionary<int, VideoCrop>();
        foreach (var press in new[] { 0, 1, 2, 3, 0, 2, 2, 3, 1, 3, 2, 0, 1, 2, 3, 3, 2, 1, 0, 2, 0, 3, 0, 1, 0 })
        {
            cards[press].PerformClick(); await Task.Delay(30); var now = preview.Crop; double w = (now.Right - now.Left) * video.Width, h = (now.Bottom - now.Top) * video.Height;
            if (press == 0) Require(now == new VideoCrop(), $"Original gave {now}.");
            else { var ratio = new[] { 0, 16 / 9d, 9 / 16d, 1 }[press]; Require(Math.Abs(w / h - ratio) < .02 && (w > video.Width - 3 || h > video.Height - 3), $"Shape {press} gave {w:0} by {h:0}."); }
            if (expected.TryGetValue(press, out var first)) Require(Math.Abs(first.Left - now.Left) < .002 && Math.Abs(first.Right - now.Right) < .002 && Math.Abs(first.Top - now.Top) < .002 && Math.Abs(first.Bottom - now.Bottom) < .002, $"Shape {press} changed from {first} to {now}."); else expected[press] = now;
        }
        cards[2].PerformClick(); Call(editor, "FlushHistory"); var portrait = preview.Crop; cards[3].PerformClick(); Call(editor, "FlushHistory"); Undo(); await Task.Delay(80); Require(preview.Crop == portrait, "Undo did not return to the last shape."); Call(editor, "NavigateHistory", 1); await Task.Delay(80);
        Call(editor, "Reset"); await Task.Delay(200); if (preview.Crop != new VideoCrop()) cards[0].PerformClick(); Call(editor, "FlushHistory"); Require(preview.Crop == new VideoCrop(), "The crop could not be cleared.");
        Pass("Crop: 25 shape presses in mixed orders never shrink the frame; undo returns the last shape");
        await Open(EditorTool.Trim); Require(!preview.CropMode, "The crop frame stayed with another tool."); Save("trim");
        var strip = Layer().Strip(64); steps = Steps(); var middle = strip.Top + strip.Height / 2;
        await Gesture("trim start", new(strip.Left - 10, middle), new(strip.Left - 10 + strip.Width * .25, middle), picture: "trim-drag");
        Require(Math.Abs(edits.Trim.Start - duration * .25) < duration * .01, $"Trim start is {edits.Trim.Start:0.00}."); OneStep(steps, "Trim");
        await Gesture("trim end", new(strip.Right + 10, middle), new(strip.Right + 10 - strip.Width * .2, middle)); Require(Math.Abs(edits.Trim.End - duration * .8) < duration * .01, $"Trim end is {edits.Trim.End:0.00}.");
        var length = edits.Trim.End - edits.Trim.Start; await Gesture("trim window", new(strip.Left + strip.Width * .5, strip.Top + 2), new(strip.Left + strip.Width * .4, strip.Top + 2));
        Require(Math.Abs(edits.Trim.End - edits.Trim.Start - length) < .01, "Sliding the kept part changed its length.");
        Undo(); Undo(); Undo(); await Task.Delay(400); Require(edits.Trim.Start == 0 && Math.Abs(edits.Trim.End - duration) < .01, "Undo did not restore the full length."); Pass("Trim: both ends and the kept part");

        // Real mouse messages on the timeline, at the same pixels a hand would use.
        var timeline = editor.Timeline; var chips = Field<RoundedButton[]>(editor, "_trackChips");
        int Tx(double seconds) => (int)Math.Round((float)Call(timeline, "X", seconds)!); int Ty(int lane) => (int)Call(timeline, "LaneTop", lane)! + (int)timeline.GetType().GetProperty("MotionHeight", Flags)!.GetValue(timeline)! / 2;
        void Tm(string handler, int x, int lane, MouseButtons button = MouseButtons.Left, int clicks = 1) => Call(timeline, handler, new MouseEventArgs(button, clicks, x, Ty(lane), 0));
        async Task Pull(int lane, int from, int to, string? shot = null)
        { Tm("OnMouseMove", from, lane, MouseButtons.None, 0); Tm("OnMouseDown", from, lane); for (var i = 1; i <= 12; i++) { Tm("OnMouseMove", from + (to - from) * i / 12, lane); await Task.Delay(4); } if (shot is not null) Save(shot); Tm("OnMouseUp", to, lane); await Task.Delay(60); }
        async Task Tap(int x, int lane) { Tm("OnMouseMove", x, lane, MouseButtons.None, 0); Tm("OnMouseDown", x, lane); Tm("OnMouseUp", x, lane); await Task.Delay(60); }
        VideoEdit Edit() => editor.CurrentEdit;
        async Task Settled() { await editor.SectionTransition; await Field<TimelineWorkspace>(window, "_editorWorkspace").TrackTransition; await Task.Delay(350); }

        preview.Seek(TimeSpan.FromSeconds(duration * .3)); await Open(EditorTool.Zoom); await Settled(); Require(timeline.Shown(1), "Opening Zoom did not show its track."); Save("zoom");
        steps = Steps(); var picture = Layer().Picture; WpfPoint InPicture(double x, double y) => new(picture.X + picture.Width * x, picture.Y + picture.Height * y); var lens = Layer().Get<ZoomFrameTool>();
        await Gesture("zoom frame", InPicture(.5, .5), InPicture(.65, .4), picture: "zoom-drag"); Require(edits.Zoom.Exists && Math.Abs(edits.Zoom.X - .65) < .01 && Math.Abs(edits.Zoom.Y - .4) < .01, $"The frame landed at {edits.Zoom}."); OneStep(steps, "Zoom");
        Require(timeline.SelectedMotion == (1, 0), "The new zoom is not chosen on the timeline."); var amount = edits.Zoom.Amount; var frame = lens.FrameNow;
        await Gesture("zoom corner", new(frame.Right, frame.Bottom), new(frame.Right - frame.Width * .3, frame.Bottom - frame.Height * .3)); Require(edits.Zoom.Amount > amount * 1.35, $"Pulling the corner in changed {amount:0.00} to {edits.Zoom.Amount:0.00}.");
        var tight = lens.FrameNow; Require(Math.Abs(tight.Left - frame.Left) < 3 && Math.Abs(tight.Top - frame.Top) < 3, "The opposite corner moved."); Require(Layer().Picture == picture, "The picture zoomed under the frame."); Save("zoom-tight");
        await Gesture("zoom edge", new(tight.X + tight.Width / 2, tight.Y + tight.Height / 2), new(picture.Right + 300, picture.Bottom + 200)); var edgeFrame = lens.FrameNow; Require(edgeFrame.Right <= picture.Right + 1 && edgeFrame.Bottom <= picture.Bottom + 1, "The frame left the picture.");
        var view = Edit().CropAt((Edit().ZoomRanges![0].Start + Edit().ZoomRanges![0].End) / 2); Require(Math.Abs(view.Left - (edgeFrame.Left - picture.Left) / picture.Width) < .01, $"The exported zoom starts at {view.Left:0.000}, not where the frame is.");
        preview.Play(); await Task.Delay(700); Save("zoom-playing"); preview.Pause(); Undo(); Undo(); Undo(); await Task.Delay(300); Require(!edits.Zoom.Exists, "Undo kept the zoom."); Pass("Zoom: move the frame, pull a corner, stay inside the picture, match the export");

        await Open(EditorTool.Speed); await Settled(); Require(timeline.Shown(2) && Layer().Active is null, "Speed must use the timeline, not the video."); Save("speed-empty");
        var choices = editor.Controls.Find("SpeedRateChoices", true).Single().Controls.OfType<RoundedButton>().ToArray(); preview.Seek(TimeSpan.FromSeconds(duration * .5)); await Task.Delay(120); steps = Steps();
        choices[0].PerformClick(); await Task.Delay(200); Require(Edit().Speeds!.Count == 1 && Edit().Speeds![0].Rate == .25 && Math.Abs(Edit().Speeds![0].Start - duration * .5) < .05, "Choosing a speed did not slow the moment at the playhead."); OneStep(steps, "Choosing a speed"); Save("speed");
        foreach (var pick in new[] { 5, 1, 4, 2, 3, 0, 1 }) { choices[pick].PerformClick(); await Task.Delay(20); Require(Edit().Speeds!.Count == 1 && Edit().Speeds![0].Rate == new[] { .25, .5, .75, 1, 1.5, 2 }[pick], $"Speed choice {pick} gave {Edit().Speeds![0]}."); }
        Call(editor, "FlushHistory");
        // Shrink it to one frame, then use it with the whole clip in view.
        timeline.ShowWholeClip(); await Task.Delay(400); var rateFrame = 1 / timeline.FrameRate; Call(editor, "PlaceEdge", 2, true, Edit().Speeds![0].Start + rateFrame, false); await Task.Delay(80); var tiny = Edit().Speeds![0];
        Require(Math.Abs(tiny.End - tiny.Start - rateFrame) < .0015, $"The shortest block is {(tiny.End - tiny.Start) * 1000:0.0} ms."); Save("speed-tiny");
        var x0 = Tx((tiny.Start + tiny.End) / 2); Console.WriteLine($"one frame is {(float)Call(timeline, "X", tiny.End)! - (float)Call(timeline, "X", tiny.Start)!:0.0} px wide with the whole clip in view");
        foreach (var offset in new[] { 0, -8, 8, 3, -3 })
        {
            var was = Edit().Speeds![0]; var at0 = Tx((was.Start + was.End) / 2) + offset; await Pull(2, at0, at0 + (offset >= 0 ? -60 : 60)); var moved = Edit().Speeds![0];
            Require(Math.Abs(moved.End - moved.Start - (was.End - was.Start)) < 1e-6 && Math.Abs(moved.Start - was.Start) > .05, $"Dragging a tiny block {offset} px from its middle gave {moved.Start:0.000} to {moved.End:0.000}.");
        }
        var held = Edit().Speeds![0]; x0 = Tx((held.Start + held.End) / 2); await Tap(x0, 2); Require(Edit().Speeds![0] == held, "A click changed the block."); Save("speed-tiny-chosen");
        await Pull(2, x0 + 20, x0 + 90, "speed-tiny-resize"); Require(Edit().Speeds![0].Start == held.Start && Edit().Speeds![0].End > held.End + .05, "The outside handle did not lengthen the tiny block."); Undo(); await Task.Delay(60); Require(Edit().Speeds![0] == held, "Undo did not restore the tiny block.");
        Tm("OnMouseDoubleClick", x0, 2, clicks: 2); await Task.Delay(500); var wide = (float)Call(timeline, "X", held.End)! - (float)Call(timeline, "X", held.Start)!; Console.WriteLine($"close up, one frame is {wide:0} px wide at {timeline.Zoom}x"); Save("speed-close-up"); Require(timeline.Zoom > 1, "Double-click did not enlarge the block.");
        timeline.ShowWholeClip(); await Task.Delay(400); Require(timeline.WholeClipShown, "The whole clip did not return.");
        // Duplicate, delete in every way, and undo each one.
        await Tap(Tx((held.Start + held.End) / 2), 2); foreach (var copy in new[] { 2, 3, 4 }) { Require(editor.HandleEditorShortcut(Keys.Control | Keys.D), "Ctrl+D was ignored."); Require(Edit().Speeds!.Count == copy, $"Duplicating gave {Edit().Speeds!.Count}."); }
        Require(editor.HandleEditorShortcut(Keys.Delete) && Edit().Speeds!.Count == 3, "Delete did not work away from the timeline."); Undo(); Require(Edit().Speeds!.Count == 4, "Undo did not bring the block back."); Undo(); Undo(); Undo(); Require(Edit().Speeds!.Count == 1, "Undo left a copy.");
        await Tap(Tx((Edit().Speeds![0].Start + Edit().Speeds![0].End) / 2), 2); Field<RoundedButton>(editor, "_removeSpeed").PerformClick(); await Task.Delay(60); Require(Edit().Speeds!.Count == 0, "The Delete button did nothing."); Undo(); await Task.Delay(60);
        x0 = Tx((Edit().Speeds![0].Start + Edit().Speeds![0].End) / 2); Tm("OnMouseMove", x0, 2, MouseButtons.None, 0); await Task.Delay(40); Save("speed-hover"); var shape = Call(timeline, "Shape", 2, Field<TimelineEffect[][]>(timeline, "_effects")[1][0], false)!; var cross = (RectangleF)shape.GetType().GetProperty("Delete")!.GetValue(shape)!;
        Tm("OnMouseMove", (int)(cross.X + cross.Width / 2), 2, MouseButtons.None, 0); await Tap((int)(cross.X + cross.Width / 2), 2); Require(Edit().Speeds!.Count == 0, "The cross beside a tiny block did not delete it."); Require(!editor.HandleEditorShortcut(Keys.Delete), "Delete acted with nothing chosen.");
        while (Edit().Speeds!.Count > 0 || Steps() > steps) Undo(); await Task.Delay(100); Pass("Speed: choose, one-frame blocks move and resize apart, close up, duplicate, three ways to delete, undo");
        await Open(EditorTool.Filters); Save("filters-empty"); Call(editor, "ChooseFilter", VideoFilter.Mono, true); await Task.Delay(500); Save("filters");
        Require(edits.FilterAtPlayhead == "Mono" && preview.FilterWipe > .4, $"The comparison is at {preview.FilterWipe:0.00} for {edits.FilterAtPlayhead}.");
        steps = Steps(); await Gesture("filter wipe", InPicture(.5, .5), InPicture(.2, .5), picture: "filters-drag"); Require(Math.Abs(preview.FilterWipe - .2) < .03, $"The comparison stopped at {preview.FilterWipe:0.00}."); Require(Steps() == steps, "Comparing made an edit.");
        await Open(EditorTool.Highlights); Require(preview.FilterWipe == 0, "Leaving Filters kept part of the picture unfiltered."); Undo(); Pass("Filters: the comparison follows the hand and never edits");

        strip = Layer().Strip(54); middle = strip.Top + 27; var before = edits.Markers.Count; Save("highlights-empty");
        await Gesture("pin add", new(strip.Left + strip.Width * .4, middle), new(strip.Left + strip.Width * .4, middle)); Require(edits.Markers.Count == before + 1, "Clicking did not add a pin.");
        await Gesture("pin move", new(strip.Left + strip.Width * .4, strip.Top - 18), new(strip.Left + strip.Width * .6, strip.Top - 18), picture: "highlights-drag"); Require(edits.Markers.Any(marker => Math.Abs(marker.Seconds - duration * .6) < duration * .01), "The pin did not move."); Save("highlights");
        await Gesture("pin remove", new(strip.Left + strip.Width * .6, strip.Top - 18), new(strip.Left + strip.Width * .6, strip.Top - 130), picture: "highlights-remove"); Require(edits.Markers.Count == before, "Pulling the pin away did not remove it."); Pass("Highlights: add, move, pull off");

        await Open(EditorTool.Audio); await Task.Delay(300); Require(Layer().Active is null, "Audio still draws on the video."); Save("audio"); Pass("Audio: the video stays clear");

        PreviewEditor.SilentSoundTest = true; await Open(EditorTool.Sounds); await Settled(); Require(timeline.Shown(4), "Opening Sound effects did not show its track."); Save("sounds-empty"); var library = Field<ListBox>(editor, "_soundLibrary");
        for (var wait = 0; wait < 40 && library.Items.Count < 3; wait++) await Task.Delay(50);
        foreach (InstantReplay.Poc.Audio.SoundEffectAsset sound in library.Items)
        {
            steps = Steps(); Call(editor, "PlaceSound", sound, duration * .3); await Task.Delay(80); OneStep(steps, "Adding a sound"); var block = Field<TimelineEffect[][]>(timeline, "_effects")[3].Single();
            Require(Math.Abs(block.End - block.Start - sound.Seconds) < .001, $"{sound.Name} lasts {sound.Seconds:0.00} s but its block shows {block.End - block.Start:0.00} s."); Save("sounds-" + sound.Name);
            var middle4 = Tx((block.Start + block.End) / 2); await Pull(4, middle4, middle4 + 150); var moved = Edit().SoundEffects![0]; Require(moved.Start > block.Start + .05 && Math.Abs(moved.Duration - sound.Seconds) < .001, $"Moving {sound.Name} gave {moved.Start:0.00} for {moved.Duration:0.00} s.");
            // A sound cannot be stretched past its own audio.
            block = Field<TimelineEffect[][]>(timeline, "_effects")[3].Single(); var s4 = Call(timeline, "Shape", 4, block, true)!; var right = (RectangleF)s4.GetType().GetProperty("Right")!.GetValue(s4)!; await Pull(4, (int)(right.X + right.Width / 2), (int)right.Right + 200); Require(Math.Abs(Edit().SoundEffects![0].Duration - sound.Seconds) < .001, $"{sound.Name} was stretched to {Edit().SoundEffects![0].Duration:0.00} s.");
            Require(editor.HandleEditorShortcut(Keys.Delete) && Edit().SoundEffects!.Count == 0, "Delete did not remove the sound."); Undo(); Require(Edit().SoundEffects!.Count == 1, "Undo did not bring the sound back."); while (Steps() > steps) Undo(); Require(Edit().SoundEffects!.Count == 0, "Undo kept a sound.");
        }
        Pass("Sound effects: every block shows the real length, moves, cannot stretch, deletes, undo");

        // Carry a pad with real mouse messages: onto the video, its own track, a throw, and nothing.
        var pad = Field<SoundPadGrid>(editor, "_soundPads").Pads.First();
        void Mouse(string handler, Point screen) => Call(pad, handler, new MouseEventArgs(MouseButtons.Left, 1, pad.PointToClient(screen).X, pad.PointToClient(screen).Y, 0));
        Point Screen2(WpfPoint at) { var point = Layer().PointToScreen(at); return new((int)point.X, (int)point.Y); }
        async Task Carry(Point to, int moves, int pause, string? picture = null)
        {
            var from = pad.PointToScreen(new Point(pad.Width / 2, pad.Height / 2)); Mouse("OnMouseDown", from);
            for (var i = 1; i <= moves; i++) { Mouse("OnMouseMove", new(from.X + (to.X - from.X) * i / moves, from.Y + (to.Y - from.Y) * i / moves)); await Task.Delay(pause); }
            if (picture is not null) { await Task.Delay(250); Save(picture); } Mouse("OnMouseUp", to); await Task.Delay(300);
        }
        picture = Layer().Picture; preview.Seek(TimeSpan.FromSeconds(duration * .4)); await Task.Delay(100); steps = Steps(); await Carry(Screen2(InPicture(.5, .5)), 24, 8, "sounds-carry-video");
        Require(Edit().SoundEffects!.Count == 1 && Math.Abs(Edit().SoundEffects![0].Start - duration * .4) < .05, "A sound dropped on the video did not land at the playhead."); OneStep(steps, "Carrying a sound"); Undo();
        await Carry(timeline.PointToScreen(new(Tx(duration * .6), Ty(4))), 24, 12, "sounds-carry-track"); Require(Edit().SoundEffects!.Count == 1 && Math.Abs(Edit().SoundEffects![0].Start - duration * .6) < duration * .02, "A sound dropped on its track landed elsewhere."); Undo();
        var edge = Screen2(new(0, Layer().ActualHeight / 2)); await Carry(new(edge.X - 12, edge.Y), 6, 6); Require(Edit().SoundEffects!.Count == 1, "A throw towards the video did not land."); Undo();
        await Carry(pad.PointToScreen(new Point(pad.Width / 2, pad.Height + 150)), 20, 12); Require(Edit().SoundEffects!.Count == 0, "A sound dropped on the pane was added."); Pass("Sound pads: the video, the track, a throw, and nothing");
        preview.Seek(TimeSpan.FromSeconds(1));
        editor.GetType().GetField("_captionCues", Flags)!.SetValue(editor, new[] { new CaptionCue(0, duration, "Player 1", "That was the last one, push now") });
        editor.GetType().GetField("_syncingCaptions", Flags)!.SetValue(editor, true); Field<CheckBox>(editor, "_captionsOn").Checked = true; editor.GetType().GetField("_syncingCaptions", Flags)!.SetValue(editor, false);
        Call(editor, "UpdateCaptionPreview"); Call(editor, "FlushHistory"); await Open(EditorTool.Captions); Save("captions");
        var box = preview.CaptionArea; Require(!box.IsEmpty && box.Bottom <= Layer().Picture.Bottom + 1, "The caption is not inside the picture."); steps = Steps(); var grab = new WpfPoint(box.X + box.Width / 2, box.Y + box.Height / 2);
        await Gesture("caption", grab, new(grab.X, grab.Y - preview.CaptionTravel * .5), picture: "captions-drag"); Require(edits.CaptionPlace == .5, $"The caption did not rest in the middle: {edits.CaptionPlace:0.000}."); OneStep(steps, "Captions");
        box = preview.CaptionArea; grab = new(box.X + box.Width / 2, box.Y + box.Height / 2); await Gesture("caption flick", grab, new(grab.X, grab.Y - preview.CaptionTravel * .3), flick: true); Require(edits.CaptionPlace < .2, $"A flick only reached {edits.CaptionPlace:0.00}."); Save("captions-top");
        Undo(); Undo(); await Task.Delay(500); Require(edits.CaptionPlace == 1 && preview.CaptionPlace > .99, "Undo did not return the caption."); Pass("Captions: drag, rest, flick, undo");

        await Open(EditorTool.Export); Require(Layer().Active is null, "Compress left a tool on the video."); Save("export");
        T Control<T>(string name) where T : Control => editor.Controls.Find(name, true).OfType<T>().Single();
        var modes = Control<NavigationSidebar>("SharePresetMode").Controls.OfType<RoundedButton>().ToArray(); var finish = editor.ShareAction; var keep = Control<RoundedButton>("ExportVideoCopy");
        foreach (var (mode, name) in new[] { (1, "original"), (2, "custom"), (0, "discord") })
        {
            modes[mode].PerformClick(); await Task.Delay(700); Save("export-" + name); var options = editor.ShareOptions;
            Require(options.Native == (mode == 1) && options.Discord == (mode == 0), $"{name} chose {options}."); Require(keep.Visible == (mode == 1) && finish.Visible == (mode != 1) && finish.Text == (mode == 0 ? "Share to Discord" : "Compress clip"), $"{name} ends in the wrong button.");
            var button = mode == 1 ? keep : finish; Require(editor.RectangleToScreen(editor.ClientRectangle).Contains(button.RectangleToScreen(button.ClientRectangle)), $"{name}: the last button is cut off.");
            Require(Control<NumericUpDown>("ShareCompressionLimit").Visible == (mode == 2), $"{name}: the size field is wrong.");
        }
        for (var i = 0; i < 30; i++) { modes[(i * 2 + i / 5) % 3].PerformClick(); if (i % 4 == 0) await Task.Delay(i * 9); }
        modes[0].PerformClick(); await Task.Delay(800); Require(editor.SharesToDiscord && finish.Visible && Control<RoundedButton>("ShareQuality2").Visible, "Quick changes left Export in the wrong state."); Save("export-after"); Pass("Export: three destinations, the matching last button always in view, 30 quick changes");
        await Open(EditorTool.Trim); window.ToggleInspector(); await window.InspectorMotion; await Task.Delay(400); Require(Layer().Active is null, "A closed pane left its tool on the video."); Save("closed");
        Pass("the video is clear with Compress or a closed pane");
        // Use every tool in turn, quickly and out of order, with a block on each track.
        window.ToggleInspector(); await window.InspectorMotion; var random = new Random(7); var order = Enum.GetValues<EditorTool>();
        Call(editor, "ResetCreatorTools"); Call(editor, "AddBlock", 1); Call(editor, "AddBlock", 2); Call(editor, "FlushHistory"); var kept = (Edit().ZoomRanges!.Count, Edit().Speeds!.Count, preview.Crop);
        for (var i = 0; i < 60; i++) { _ = editor.ShowToolAsync(order[random.Next(order.Length)]); if (i % 3 == 0) await Task.Delay(random.Next(5, 160)); if (i % 11 == 0) timeline.ZoomIn(); if (i % 13 == 0) timeline.SelectMotion(1 + i % 2, 0); }
        await Task.Delay(900); Require((Edit().ZoomRanges!.Count, Edit().Speeds!.Count, preview.Crop) == kept, "Switching tools changed the edit."); await Open(EditorTool.Trim); await Open(EditorTool.Speed); await Settled(); Save("after-switching"); timeline.ShowWholeClip();
        Require(editor.SelectedTool == EditorTool.Speed, "The last tool did not stay open."); Pass("60 quick tool changes keep the edit and end on the last tool"); window.ToggleInspector(); await window.InspectorMotion;
        // Every tool at the sizes people use, then on the other side. No control may leave its column.
        window.ToggleInspector(); await window.InspectorMotion;
        var sizes = new[] { new Size(1920, 1032), new Size(1366, 720), window.MinimumSize }; var problems = new List<string>();
        for (var i = 0; i <= sizes.Length; i++)
        {
            if (i == sizes.Length) { window.Size = sizes[0]; await Task.Delay(300); Field<RoundedButton>(editor, "_moveTools").PerformClick(); await Task.Delay(1200); } else { window.Size = sizes[i]; await Task.Delay(500); }
            var label = i == sizes.Length ? "right" : $"{window.Width}x{window.Height}";
            // The last buttons share the title's row, whole and clear of it, at any width.
            var title = Field<Control>(window, "_titleRow"); var nav = title.Controls.Cast<Control>().Where(c => c.Visible).Select(c => c.RectangleToScreen(c.ClientRectangle)).ToArray(); var finals = new[] { "_saveEditedHeader", "_compressHeader", "_quickShare" }.Select(n => Field<RoundedButton>(window, n)).Select(b => b.RectangleToScreen(b.ClientRectangle)).ToArray(); var inside = window.RectangleToScreen(window.ClientRectangle);
            if (finals.Select(f => f.Top).Distinct().Count() != 1 || finals[0].Left < nav.Max(n => n.Right) || finals[2].Right > inside.Right || finals[0].Top > nav.Max(n => n.Bottom) || finals[0].Bottom < nav.Min(n => n.Top)) problems.Add($"{label}: the header is not one clear row");
            foreach (var text in new[] { "2160p · 239.76 FPS · ≈ 12345.6 MB · a very long description of this video that cannot fit beside the buttons in any window at all, whatever its size may be, and then some more of it, and more", "1080p" })
            {
                var about = editor.CompactVideoDetails; var was = about.Text; about.Text = text; await Task.Delay(60); if (about.Visible != (text == "1080p")) problems.Add($"{label}: details of {text.Length} letters shown {about.Visible}"); if (Field<Control>(window, "_quickShare").PointToScreen(Point.Empty).Y != finals[2].Top) problems.Add($"{label}: long details moved the buttons"); about.Text = was; await Task.Delay(60);
            }
            foreach (var tool in Enum.GetValues<EditorTool>())
            {
                await Open(tool); Save($"size-{label}-{tool}");
                var content = Field<Control>(editor, "_sectionContent"); var area2 = content.RectangleToScreen(content.ClientRectangle);
                void Walk(Control parent) { foreach (Control child in parent.Controls) { if (!child.Visible || child.Width == 0 || child.Height == 0) continue; var at = child.RectangleToScreen(child.ClientRectangle); if (at.Left < area2.Left - 1 || at.Right > area2.Right + 1) problems.Add($"{label} {tool}: {child.GetType().Name} {child.Name} '{child.Text}' spans {at.Left - area2.Left}..{at.Right - area2.Left} of {area2.Width}"); else Walk(child); } }
                Walk(content);
            }
        }
        foreach (var problem in problems.Distinct().Take(20)) Console.WriteLine(problem); Require(problems.Count == 0, "Controls leave the pane."); Pass("every tool fits at four layouts");
        File.WriteAllLines(Path.Combine(evidence, "editor-gestures.txt"), passed);
    }
}
