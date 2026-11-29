using System.Reflection;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;
using InstantReplay.Tray;

internal static class CreatorEditorChecks
{
    private static void Require(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    private static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    private static T Field<T>(object o, string name) => (T)o.GetType().GetField(name, Flags)!.GetValue(o)!;
    private static void Call(object o, string name, params object[] args) => o.GetType().GetMethod(name, Flags)!.Invoke(o, args);
    private static void Save(RecorderWindow window, string file) { using var image = new Bitmap(window.Width, window.Height); window.DrawToBitmap(image, new(Point.Empty, image.Size)); image.Save(file); }
    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        var context = Field<TrayApplicationContext>(window, "_context");
        context.SetCreatorSettings(new(Presets: [new("Voice preset", Crop: new(.1,.1,.9,.9), Master: .8, Sources: new() { ["Microphone"] = .4 }, Processing: new(true, .2, true))], Active: "Voice preset"));
        var source = window.Gallery.Clips.First(c => c.Name == "source.mp4");
        new ClipNotes("Test game", [new(1.25)]).Write(source.Path);
        window.OpenClip(source); await window.PreviewLoad.WaitAsync(TimeSpan.FromSeconds(30));
        var editor = window.Editor; var preview = window.Preview;
        Require(preview.LoadedPath == source.Path && preview.Duration > TimeSpan.Zero, "First-open layout cancelled clip loading");
        Require(editor.SelectedSection == 0, "Editor did not default to Export");
        var undo = editor.Controls.Find("UndoEdit", true).OfType<Button>().Single(); var redo = editor.Controls.Find("RedoEdit", true).OfType<Button>().Single();
        Require(!undo.Enabled && !redo.Enabled, "Waveform loading created undo edits");
        var start = Field<NumericUpDown>(editor, "_start"); var end = Field<NumericUpDown>(editor, "_end");
        start.Value = .2m; end.Value = 3.2m; preview.SetMagnification(2); Call(editor,"FlushHistory");
        Require(undo.Enabled, $"Trim/framing did not enter history: at={Field<int>(editor, "_historyAt")}, sync={Field<bool>(editor, "_syncing")}, ready={Field<bool>(editor, "_historyReady")}, path={preview.LoadedPath}, values={start.Value}/{end.Value}, duration={preview.Duration}"); undo.PerformClick();
        Require(start.Value == 0 && preview.Crop == new VideoCrop(), "Undo did not restore trim/framing"); redo.PerformClick(); Require(start.Value == .2m && preview.Magnification == 2, "Redo lost trim/framing");
        await editor.ShowSectionAsync(1); editor.OpenTool("Zoom");
        preview.Pause(); preview.Seek(TimeSpan.FromSeconds(1)); await Task.Delay(100);
        Field<TrackBar>(editor,"_motionZoom").Value=200;
        Call(editor,"ChangeTimelineEffect",1,-1,new TimelineEffect(1,2,"200%"));
        Require(editor.CurrentEdit.ZoomRanges?.Count==1,"Zoom range was not added");undo.PerformClick();Require(editor.CurrentEdit.ZoomRanges?.Count==0,"Undo did not remove zoom range");redo.PerformClick();
        var videoSection=(ScrollableControl)editor.Controls.Find("EditorSection1",true).Single();
        Button add;
        editor.OpenTool("Slow motion & speed"); Field<NumericUpDown>(editor,"_speedIn").Value = 1; Field<NumericUpDown>(editor,"_speedOut").Value = 2;
        add = editor.Controls.Find("AddSpeedSection", true).OfType<Button>().Single(); videoSection.ScrollControlIntoView(add); add.PerformClick(); Call(editor,"FlushHistory");
        Require(editor.CurrentEdit.Speeds?.Count == 1 && Math.Abs(editor.CurrentEdit.OutputSeconds - 4) < .001, "Speed section ignored selected trim");
        preview.Seek(TimeSpan.FromSeconds(1.5)); Require(Field<System.Windows.Controls.MediaElement>(preview,"_media").SpeedRatio == .5, "Preview ignored slow-motion section");
        await Task.Delay(100); preview.Play();
        var warmup = System.Diagnostics.Stopwatch.StartNew();
        while (preview.Position.TotalSeconds < 1.55 && preview.IsPlaying && warmup.Elapsed.TotalSeconds < 3) await Task.Delay(30);
        Require(preview.Position.TotalSeconds >= 1.55 && preview.Position.TotalSeconds < 2, $"Preview did not start in its slow section: {preview.Position}");
        var begin = preview.Position.TotalSeconds; var clock = System.Diagnostics.Stopwatch.StartNew();
        await Task.Delay(350); var elapsed = clock.Elapsed.TotalSeconds; var advance = preview.Position.TotalSeconds - begin;
        Require(preview.IsPlaying && advance > 0 && Math.Abs(editor.CurrentEdit.OutputAt(preview.Position.TotalSeconds) - editor.CurrentEdit.OutputAt(begin) - elapsed) < .15, $"Slow-motion preview clock is wrong: playing={preview.IsPlaying}, begin={begin}, position={preview.Position.TotalSeconds}, wall={elapsed}"); preview.Pause();
        editor.OpenTool("Highlights"); var markers = Field<ListBox>(editor,"_markerList"); Require(markers.Items.Count == 1, "Saved marker missing from editor"); markers.SelectedIndex = 0;
        Field<NumericUpDown>(editor,"_markerBefore").Value = .5m; Field<NumericUpDown>(editor,"_markerAfter").Value = .5m;
        var trim = editor.Controls.Find("TrimAroundMarker", true).OfType<Button>().Single(); videoSection.ScrollControlIntoView(trim); trim.PerformClick();
        Require(start.Value == .75m && end.Value == 1.75m, "Trim-around-highlight picked wrong range");
        Call(editor,"FlushHistory"); undo.PerformClick(); Require(start.Value == .2m && end.Value == 3.2m, "Undo lost marker trim range");
        await editor.ShowSectionAsync(2); editor.OpenTool("Voice & mix protection"); Field<CheckBox>(editor,"_duckAudio").Checked = true; Field<CheckBox>(editor,"_limitAudio").Checked = true;
        var stream = editor.Timeline.TrackGains.Keys.First(); editor.Timeline.SetTrackGain(stream, .37); Call(editor,"FlushHistory");
        Require(editor.CurrentEdit.Processing == new AudioProcessing(true,.3,true), "Audio effects not connected");
        undo.PerformClick(); Require(editor.CurrentEdit.Processing == new AudioProcessing() && editor.Timeline.TrackGains[stream] != .37, "Undo missed effects/source gain"); redo.PerformClick();
        await editor.ShowSectionAsync(0); editor.OpenTool("Sharing presets"); Call(editor,"RefreshSharingPresets");
        var presets = Field<ComboBox>(editor,"_sharingPreset"); presets.SelectedItem = context.Creator.ActivePreset;
        editor.Controls.Find("ApplySharingPreset",true).OfType<Button>().Single().PerformClick(); Call(editor,"FlushHistory");
        var mic = ClipAudioLayout.Read(source.Path)!.Tracks.Single(t => t.Name == "Microphone");
        Require(editor.CurrentEdit.Crop == new VideoCrop(.1,.1,.9,.9) && Math.Abs(editor.Timeline.TrackGains[mic.Stream]-.4)<.001 && editor.CurrentEdit.Speeds?.Count == 1, "Preset lost named audio mapping or overwrote clip timing");
        undo.PerformClick(); Require(preview.Crop != new VideoCrop(.1,.1,.9,.9), "Preset was not undoable"); redo.PerformClick();
        foreach (var size in new[] { new Size(1060,760), new Size(1560,950) })
        {
            window.ClientSize = size; await Task.Delay(100);
            for (var section = 0; section < 4; section++)
            {
                await editor.ShowSectionAsync(section); await Task.Delay(50);
                var viewport = editor.Controls.Find("EditorSection" + section,true).Single();
                foreach (var control in Descendants(viewport).Where(c => c.Visible && c is NumericUpDown or ComboBox or ListBox))
                {
                    var bounds = control.RectangleToScreen(control.ClientRectangle); var pane = editor.RectangleToScreen(editor.ClientRectangle);
                    Require(bounds.Right <= pane.Right + 1 && bounds.Left >= pane.Left, $"Editor tool overflows horizontally: {control.Name}/{control.AccessibleName} {bounds} vs {pane}");
                }
                Save(window, Path.Combine(evidence,$"creator-{size.Width}-{section}.png"));
            }
        }
        await editor.ShowSectionAsync(0); await editor.SaveAsync().WaitAsync(TimeSpan.FromSeconds(45));
        Require(editor.LastExportPath is { } path && File.Exists(path) && ClipNotes.Read(path).Game == "Test game", "Editor export lost video or game notes");
        var duration = HighlightReel.Duration(editor.LastExportPath!); Require(Math.Abs(duration.TotalSeconds - editor.CurrentEdit.OutputSeconds)<.1,"Native edit export timing mismatch");
        preview.Release(); await preview.OpenAsync(source.Path,false); Require(!undo.Enabled && editor.CurrentEdit.ZoomRanges?.Count == 0, "Opening a clip inherited history/timing edits");
        var portrait = window.Gallery.Clips.First(c => c.Name == "portrait-silent.mp4");
        using (var reel = new HighlightReelDialog(context, [source, portrait]))
        using (var timer = new System.Windows.Forms.Timer { Interval = 80 })
        {
            Exception? failure = null; var started = false; var timeout = System.Diagnostics.Stopwatch.StartNew();
            timer.Tick += async (_, _) =>
            {
                try
                {
                    if (timeout.Elapsed.TotalSeconds > 40) throw new TimeoutException("Reel UI did not finish");
                    var list = Field<ListBox>(reel,"_parts");
                    if (!started && list.Items.Count == 2)
                    {
                        foreach (var control in Descendants(reel).Where(c => c.Visible && c is Button or ListBox or NumericUpDown))
                        {
                            var bounds = reel.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
                            Require(bounds.Left >= 0 && bounds.Right <= reel.ClientSize.Width && bounds.Bottom <= reel.ClientSize.Height, $"Reel control is clipped: {control.Text} {bounds}");
                        }
                        started = true; list.SelectedIndex = 1;
                        Descendants(reel).OfType<Button>().Single(b => b.Text == "Move up").PerformClick();
                        Require(list.Items[0].ToString()!.Contains("portrait"), "Reel ordering did not move clip");
                        Field<NumericUpDown>(reel,"_start").Value = .25m; Field<NumericUpDown>(reel,"_end").Value = 1.25m;
                        Descendants(reel).OfType<Button>().Single(b => b.Text == "Set range").PerformClick();
                        Field<Button>(reel,"_create").PerformClick();
                    }
                    if (reel.ResultPath is { } path && Field<Button>(reel,"_close").Text == "Done")
                    {
                        timer.Stop();
                        Require(Math.Abs(HighlightReel.Duration(path).TotalSeconds - 5)<.1, "Reel UI lost its part order or range");
                        Require(ClipNotes.Read(path).Game == "Highlight reel" && Math.Abs(ClipNotes.Read(path).Markers!.Single().Seconds - 2.25)<.001, "Reel lost game tag or remapped marker");
                        using var image = new Bitmap(reel.Width,reel.Height); reel.DrawToBitmap(image,new(Point.Empty,image.Size)); image.Save(Path.Combine(evidence,"reel-dialog.png"));
                        Field<Button>(reel,"_close").PerformClick();
                    }
                }
                catch (Exception error) { failure = error; timer.Stop(); await reel.CancelAndWaitAsync(); }
            };
            timer.Start(); reel.ShowDialog(window); if (failure is not null) throw failure;
            Require(reel.ResultPath is not null, "Reel dialog closed without export");
        }
        await window.RefreshClipsAsync();
        var filter = window.Controls.Find("GameFilter",true).OfType<ComboBox>().Single();
        filter.SelectedItem = filter.Items.Cast<object>().Single(item => item.ToString() == "Test game");
        Require(window.Gallery.Clips.Count > 0 && window.Gallery.Clips.All(c => c.Game == "Test game"), "Game filter returned wrong clips");
        filter.SelectedIndex = 0;
        Console.WriteLine("PASS reel dialog order/range/export, game tags, marker mapping and library filtering");
        Console.WriteLine("PASS native undo/redo, trim/framing, keyframes, slow-motion playback, marker trim, audio effects/source levels, portable sharing presets, four-tab compact/wide bounds and export notes/timing");
    }
    private static IEnumerable<Control> Descendants(Control parent) => parent.Controls.Cast<Control>().SelectMany(c => new[] {c}.Concat(Descendants(c)));
}
