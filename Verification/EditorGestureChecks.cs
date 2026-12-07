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

    internal static async Task RunAsync(RecorderWindow window, string evidence)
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

        await Open(EditorTool.Trim); Require(!preview.CropMode, "The crop frame stayed with another tool."); Save("trim");
        var strip = Layer().Strip(64); steps = Steps(); var middle = strip.Top + strip.Height / 2;
        await Gesture("trim start", new(strip.Left - 10, middle), new(strip.Left - 10 + strip.Width * .25, middle), picture: "trim-drag");
        Require(Math.Abs(edits.Trim.Start - duration * .25) < duration * .01, $"Trim start is {edits.Trim.Start:0.00}."); OneStep(steps, "Trim");
        await Gesture("trim end", new(strip.Right + 10, middle), new(strip.Right + 10 - strip.Width * .2, middle)); Require(Math.Abs(edits.Trim.End - duration * .8) < duration * .01, $"Trim end is {edits.Trim.End:0.00}.");
        var length = edits.Trim.End - edits.Trim.Start; await Gesture("trim window", new(strip.Left + strip.Width * .5, strip.Top + 2), new(strip.Left + strip.Width * .4, strip.Top + 2));
        Require(Math.Abs(edits.Trim.End - edits.Trim.Start - length) < .01, "Sliding the kept part changed its length.");
        Undo(); Undo(); Undo(); await Task.Delay(400); Require(edits.Trim.Start == 0 && Math.Abs(edits.Trim.End - duration) < .01, "Undo did not restore the full length."); Pass("Trim: both ends and the kept part");

        preview.Seek(TimeSpan.FromSeconds(duration * .3)); await Open(EditorTool.Zoom); Save("zoom");
        steps = Steps(); var picture = Layer().Picture; WpfPoint InPicture(double x, double y) => new(picture.X + picture.Width * x, picture.Y + picture.Height * y);
        await Gesture("zoom lens", InPicture(.5, .5), InPicture(.7, .35), picture: "zoom-drag"); Require(edits.Zoom.Exists && Math.Abs(edits.Zoom.X - .7) < .03 && Math.Abs(edits.Zoom.Y - .35) < .03, $"The lens landed at {edits.Zoom}."); OneStep(steps, "Zoom");
        var radius = Math.Clamp(picture.Height * .17, 60, 160) + 9.5; var centre = InPicture(edits.Zoom.X, edits.Zoom.Y); var amount = edits.Zoom.Amount;
        await Gesture("zoom rim", ZoomLensTool.OnRim(centre, radius, -60), ZoomLensTool.OnRim(centre, radius, 10)); Require(edits.Zoom.Amount > amount + .4, $"Turning the rim changed {amount} to {edits.Zoom.Amount}.");
        Require(Layer().Picture == picture, "The picture zoomed under the open lens."); Save("zoom-turned");
        preview.Play(); await Task.Delay(700); Save("zoom-playing"); preview.Pause(); Undo(); Undo(); await Task.Delay(300); Require(!edits.Zoom.Exists, "Undo kept the zoom."); Pass("Zoom: the lens moves, its rim turns, the picture stays still");

        await Open(EditorTool.Speed); Save("speed-empty"); strip = Layer().Strip(132); steps = Steps();
        await Gesture("speed new", new(strip.Left + strip.Width * .3, strip.Top + 60), new(strip.Left + strip.Width * .55, strip.Top + 60)); Require(edits.Speeds.Count == 1 && edits.Speeds[0].Rate == .5, "Dragging did not add a slow part."); OneStep(steps, "Speed");
        var block = new WpfPoint(strip.Left + strip.Width * .42, strip.Bottom - 20);
        await Gesture("speed rate", block, new(block.X, block.Y - strip.Height * .55), picture: "speed-drag"); Require(edits.Speeds[0].Rate == 2, $"Pulling the block up gave {edits.Speeds[0].Rate}.");
        await Gesture("speed slide", block, new(block.X + strip.Width * .2, block.Y)); Require(Math.Abs(edits.Speeds[0].Start - duration * .5) < duration * .01, $"The block slid to {edits.Speeds[0].Start:0.00}."); Save("speed");
        Undo(); Undo(); Undo(); await Task.Delay(200); Require(edits.Speeds.Count == 0, "Undo kept the speed change."); Pass("Speed: add, pull to a rate, slide");

        await Open(EditorTool.Filters); Save("filters-empty"); Call(editor, "ChooseFilter", VideoFilter.Mono, true); await Task.Delay(500); Save("filters");
        Require(edits.FilterAtPlayhead == "Mono" && preview.FilterWipe > .4, $"The comparison is at {preview.FilterWipe:0.00} for {edits.FilterAtPlayhead}.");
        steps = Steps(); await Gesture("filter wipe", InPicture(.5, .5), InPicture(.2, .5), picture: "filters-drag"); Require(Math.Abs(preview.FilterWipe - .2) < .03, $"The comparison stopped at {preview.FilterWipe:0.00}."); Require(Steps() == steps, "Comparing made an edit.");
        await Open(EditorTool.Highlights); Require(preview.FilterWipe == 0, "Leaving Filters kept part of the picture unfiltered."); Undo(); Pass("Filters: the comparison follows the hand and never edits");

        strip = Layer().Strip(54); middle = strip.Top + 27; var before = edits.Markers.Count; Save("highlights-empty");
        await Gesture("pin add", new(strip.Left + strip.Width * .4, middle), new(strip.Left + strip.Width * .4, middle)); Require(edits.Markers.Count == before + 1, "Clicking did not add a pin.");
        await Gesture("pin move", new(strip.Left + strip.Width * .4, strip.Top - 18), new(strip.Left + strip.Width * .6, strip.Top - 18), picture: "highlights-drag"); Require(edits.Markers.Any(marker => Math.Abs(marker.Seconds - duration * .6) < duration * .01), "The pin did not move."); Save("highlights");
        await Gesture("pin remove", new(strip.Left + strip.Width * .6, strip.Top - 18), new(strip.Left + strip.Width * .6, strip.Top - 130), picture: "highlights-remove"); Require(edits.Markers.Count == before, "Pulling the pin away did not remove it."); Pass("Highlights: add, move, pull off");

        await Open(EditorTool.Audio); Save("audio"); var tracks = edits.Tracks; Require(tracks.Count >= 2, "No separate tracks to place."); var orbit = Layer().Get<AudioOrbitTool>();
        WpfPoint Bubble(int index) => (WpfPoint)Call(orbit, "PlaceOf", edits.Tracks[index], index, tracks.Count, AudioOrbitTool.Closeness(edits.Tracks[index].Gain))!;
        steps = Steps(); var you = orbit.Centre; var at = Bubble(tracks.Count - 1);
        await Gesture("audio closer", at, you + (at - you) * .6, picture: "audio-drag"); Require(edits.Tracks[^1].Gain > 1.3, $"Closer gave {edits.Tracks[^1].Gain:0.00}."); OneStep(steps, "Audio");
        at = Bubble(tracks.Count - 1); await Gesture("audio away", at, you + (at - you) * 6); Require(edits.Tracks[^1].Gain == 0, $"Furthest away is {edits.Tracks[^1].Gain:0.00}, not silent."); Save("audio-muted");
        Undo(); Undo(); await Task.Delay(400); Require(Math.Abs(edits.Tracks[^1].Gain - tracks[^1].Gain) < .011, "Undo did not restore the level."); Pass("Audio: closer is louder, the far ring is silent");

        await Open(EditorTool.Sounds); Save("sounds-empty"); strip = Layer().Strip(54); middle = strip.Top + 27; var library = Field<ListBox>(editor, "_soundLibrary");
        for (var wait = 0; wait < 40 && library.Items.Count == 0; wait++) await Task.Delay(50);
        Call(editor, "PlaceSound", library.Items[0], duration * .3); await Task.Delay(300); steps = Steps(); var grab = new WpfPoint(strip.Left + strip.Width * .3 + 8, middle);
        await Gesture("sound move", grab, new(grab.X + strip.Width * .3, middle), picture: "sounds-drag"); Require(Math.Abs(edits.Sounds[0].Start - duration * .6) < duration * .01, $"The sound moved to {edits.Sounds[0].Start:0.00}."); OneStep(steps, "Sounds"); Save("sounds");
        await Gesture("sound remove", new(strip.Left + strip.Width * .6 + 8, middle), new(strip.Left + strip.Width * .6 + 8, middle - 120), flick: true); Require(edits.Sounds.Count == 0, "Flicking the sound away did not remove it.");
        Undo(); Require(edits.Sounds.Count == 1, "Undo did not bring the sound back."); Undo(); Undo(); await Task.Delay(200); Pass("Sound effects: slide, flick off, undo");

        // Carry a pad with real mouse messages: a drop, a throw, the timeline's own track, and a drop on nothing.
        PreviewEditor.SilentSoundTest = true; var pad = Field<SoundPadGrid>(editor, "_soundPads").Pads.First(); strip = Layer().Strip(54);
        void Mouse(string handler, Point screen) => Call(pad, handler, new MouseEventArgs(MouseButtons.Left, 1, pad.PointToClient(screen).X, pad.PointToClient(screen).Y, 0));
        Point Screen2(WpfPoint at) { var point = Layer().PointToScreen(at); return new((int)point.X, (int)point.Y); }
        async Task Carry(Point to, int moves, int pause, string? picture = null)
        {
            var from = pad.PointToScreen(new Point(pad.Width / 2, pad.Height / 2)); Mouse("OnMouseDown", from);
            for (var i = 1; i <= moves; i++) { Mouse("OnMouseMove", new(from.X + (to.X - from.X) * i / moves, from.Y + (to.Y - from.Y) * i / moves)); await Task.Delay(pause); }
            if (picture is not null) { await Task.Delay(120); Save(picture); } Mouse("OnMouseUp", to); await Task.Delay(500);
        }
        steps = Steps(); await Carry(Screen2(new(strip.Left + strip.Width * .5, strip.Top - 160)), 24, 8, "sounds-carry");
        Require(edits.Sounds.Count == 1 && Math.Abs(edits.Sounds[0].Start - duration * .5) < duration * .01, $"The carried sound landed at {edits.Sounds.FirstOrDefault()?.Start}."); OneStep(steps, "Carrying a sound"); Undo();
        var edge = Screen2(new(0, strip.Top - 100)); await Carry(new(edge.X - 12, edge.Y), 6, 6); Require(edits.Sounds.Count == 1, "A throw towards the video did not land."); Undo();
        await Carry(pad.PointToScreen(new Point(pad.Width / 2, pad.Height + 150)), 20, 12); Require(edits.Sounds.Count == 0, "A sound dropped on the pane was added."); Pass("Sound pads: carry, throw, and drop on nothing");

        preview.Seek(TimeSpan.FromSeconds(1));
        editor.GetType().GetField("_captionCues", Flags)!.SetValue(editor, new[] { new CaptionCue(0, duration, "Player 1", "That was the last one, push now") });
        editor.GetType().GetField("_syncingCaptions", Flags)!.SetValue(editor, true); Field<CheckBox>(editor, "_captionsOn").Checked = true; editor.GetType().GetField("_syncingCaptions", Flags)!.SetValue(editor, false);
        Call(editor, "UpdateCaptionPreview"); Call(editor, "FlushHistory"); await Open(EditorTool.Captions); Save("captions");
        var box = preview.CaptionArea; Require(!box.IsEmpty && box.Bottom <= Layer().Picture.Bottom + 1, "The caption is not inside the picture."); steps = Steps(); grab = new(box.X + box.Width / 2, box.Y + box.Height / 2);
        await Gesture("caption", grab, new(grab.X, grab.Y - preview.CaptionTravel * .5), picture: "captions-drag"); Require(edits.CaptionPlace == .5, $"The caption did not rest in the middle: {edits.CaptionPlace:0.000}."); OneStep(steps, "Captions");
        box = preview.CaptionArea; grab = new(box.X + box.Width / 2, box.Y + box.Height / 2); await Gesture("caption flick", grab, new(grab.X, grab.Y - preview.CaptionTravel * .3), flick: true); Require(edits.CaptionPlace < .2, $"A flick only reached {edits.CaptionPlace:0.00}."); Save("captions-top");
        Undo(); Undo(); await Task.Delay(500); Require(edits.CaptionPlace == 1 && preview.CaptionPlace > .99, "Undo did not return the caption."); Pass("Captions: drag, rest, flick, undo");

        await Open(EditorTool.Export); Require(Layer().Active is null, "Compress left a tool on the video."); Save("export");
        await Open(EditorTool.Trim); window.ToggleInspector(); await window.InspectorMotion; await Task.Delay(400); Require(Layer().Active is null, "A closed pane left its tool on the video."); Save("closed");
        Pass("the video is clear with Compress or a closed pane");
        // Every tool at the sizes people use, then on the other side. No control may leave its column.
        window.ToggleInspector(); await window.InspectorMotion;
        var sizes = new[] { new Size(1920, 1032), new Size(1366, 720), window.MinimumSize }; var problems = new List<string>();
        for (var i = 0; i <= sizes.Length; i++)
        {
            if (i == sizes.Length) { window.Size = sizes[0]; await Task.Delay(300); Field<RoundedButton>(editor, "_moveTools").PerformClick(); await Task.Delay(1200); } else { window.Size = sizes[i]; await Task.Delay(500); }
            var label = i == sizes.Length ? "right" : $"{window.Width}x{window.Height}";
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
