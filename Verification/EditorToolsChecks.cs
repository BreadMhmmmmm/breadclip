using System.Security.Cryptography;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Tray;

internal static class EditorToolsChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidDataException(message); }
    private static Rectangle ScreenBounds(Control control) => control.RectangleToScreen(control.ClientRectangle);
    private static void Save(Form window, string path)
    { using var image = new Bitmap(window.Width, window.Height); window.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); image.Save(path); }
    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        var dashboard = window.Controls.Find("Dashboard", true).OfType<DashboardView>().Single();
        var toolbar = (RecordingToolbar)window.Controls.Find("CaptureToolbar", true).Single();
        var save = toolbar.Controls.Cast<Control>().SelectMany(group => group.Controls.OfType<Button>()).Single(button => button.Text == "Save Clip");
        var recent = window.Controls.Find("DashboardPerformance", true).Single();
        foreach (var size in new[] { new Size(1560, 950), new Size(1060, 760) })
        {
            window.ClientSize = size; await Task.Delay(160);
            var action = ScreenBounds(save); var card = ScreenBounds(recent);
            Require(Math.Abs(action.Right - card.Right) <= 1, $"Save Clip right edge misses Home card at {size}: {action} vs {card}.");
            if (dashboard.ClientSize.Width>=760) Require(Math.Abs(action.Left - card.Left) <= 1, "Wide Save Clip does not share the right-hand card column.");
            Require(save.Height == RecordingToolbar.DeckHeight && toolbar.Controls.OfType<RecordingField>().All(field => field.Top < RecordingToolbar.DeckHeight), "Toolbar wrapped or Save Clip lost its height.");
            Save(window, Path.Combine(evidence, $"home-{size.Width}.png"));
        }
        window.ClientSize = new Size(1360, 920); await Task.Delay(100);
        var source = window.Gallery.Clips.First(clip => clip.Name == "separate-sources.mp4");
        var hash = SHA256.HashData(File.ReadAllBytes(source.Path));
        window.OpenClip(source); await window.PreviewLoad.WaitAsync(TimeSpan.FromSeconds(20));
        var editor = window.Editor; var preview = window.Preview;
        Require(editor.SelectedSection == (int)ClipToolSection.Export, "New editor does not open Export tools.");
        Require(editor.Controls.Find("EditorToolTabs", true).Single().Controls.Cast<Control>().Select(c => c.Text).SequenceEqual(new[] { "Export", "Video", "Audio", "Captions" }), "Editor tabs have the wrong order.");
        Require(window.Controls.Find("VideoPlayPause", true).OfType<RoundedButton>().Single().Borderless &&
            window.Controls.Find("VideoFullscreen", true).OfType<RoundedButton>().Single().Borderless, "Playback/fullscreen retain button boxes.");
        var back = window.Controls.Find("BackToLibrary", true).OfType<Button>().Single();
        Require(back.Text == "Clips" && window.Controls.Find("PreviousClip", true).OfType<Button>().Single().Text == "Previous" &&
            window.Controls.Find("NextClip", true).OfType<Button>().Single().Text == "Next", "Clip navigation is still indistinguishable from Back.");
        Require(window.Controls.Find("PreviousClip", true).Single().Visible && window.Controls.Find("NextClip", true).Single().Visible, "Clip browsing buttons are hidden.");
        var start = window.Controls.Find("Trim start in seconds", true).OfType<NumericUpDown>().Single();
        var end = window.Controls.Find("Trim end in seconds", true).OfType<NumericUpDown>().Single();
        start.Value = .2m; end.Value = Math.Min(2.8m, end.Maximum - .1m);
        preview.SetMagnification(Math.Min(2, preview.MaximumMagnification)); var crop = preview.Crop;
        await editor.ShowSectionAsync((int)ClipToolSection.Audio); editor.OpenTool("Source levels");
        var faders = Find(editor).OfType<TrackBar>().Where(control => control.Name.StartsWith("AudioTrackGain-")).ToArray();
        Require(faders.Length >= 2 && faders.Length == editor.Timeline.TrackCount, "Audio tab omitted source tracks.");
        var fader = faders[0]; var stream = int.Parse(fader.Name["AudioTrackGain-".Length..]);
        var otherGains = editor.Timeline.TrackGains.Where(pair => pair.Key != stream).ToArray();
        fader.Value = 37;
        Require(Math.Abs(editor.Timeline.TrackGains[stream] - .37) < .0001 && otherGains.All(pair => editor.Timeline.TrackGains[pair.Key] == pair.Value), "Audio tab altered the wrong track.");
        editor.Timeline.SetTrackGain(stream, .81); Require(fader.Value == 81, "Timeline level did not update the Audio tab.");
        var mute = editor.Controls.Find("AudioTrackMute-" + stream, true).OfType<Button>().Single();
        mute.PerformClick(); Require(editor.Timeline.TrackGains[stream] == 0, "Audio-tab mute failed.");
        mute.PerformClick(); Require(fader.Value == 81, "Audio-tab unmute did not restore the last timeline level.");
        foreach (var size in new[] { new Size(1060, 760), new Size(1560, 950) })
        {
            window.ClientSize = size; await Task.Delay(120);
            for (var section = 0; section < 4; section++)
            {
                await editor.ShowSectionAsync(section); await Task.Delay(60);
                Require(editor.SelectedSection == section && editor.Controls.Find("EditorSection" + section, true).Single().Visible, "Tab did not reveal its content.");
                Require(start.Value == .2m && end.Value == Math.Min(2.8m, end.Maximum - .1m) && preview.Crop == crop && editor.Timeline.TrackGains[stream] == fader.Value / 100.0,
                    "Switching editor tabs reset trim, framing or source gains.");
                Save(window, Path.Combine(evidence, $"editor-{size.Width}-{section}.png"));
            }
            await UiPolishChecks.CheckEditorButtonsAsync(window);
        }
        var rapid = editor.ShowSectionAsync((int)ClipToolSection.Video); await Task.Delay(25); var audio = editor.ShowSectionAsync((int)ClipToolSection.Audio); await Task.WhenAll(rapid, audio);
        Require(editor.SelectedSection == (int)ClipToolSection.Audio, "Rapid tab changes finished on an old section.");
        window.ToggleInspector(); await window.Controls.OfType<UiTransition>().Single().Completion; window.ToggleInspector(); await window.Controls.OfType<UiTransition>().Single().Completion;
        Require(editor.SelectedSection == (int)ClipToolSection.Audio && editor.Controls.Find("EditorSection2", true).Single().Visible, "Collapsing the inspector lost its selected section.");
        var interrupted = editor.ShowSectionAsync((int)ClipToolSection.Video); await Task.Delay(25); window.ToggleInspector();
        await window.Controls.OfType<UiTransition>().Single().Completion; await interrupted;
        Require(Find(editor).OfType<Button>().Single(b=>b.Text=="Compress Clip").Visible,"Collapsed editing tools lost the Share shortcut");
        Require(!editor.Controls.OfType<UiTransition>().Single().CoversNativeVideo, "Inspector collapse retained a child transition cover.");
        window.ToggleInspector(); await window.Controls.OfType<UiTransition>().Single().Completion;
        Require(editor.SelectedSection == (int)ClipToolSection.Video, "Interrupted tab transition lost its requested section.");
        var share=Find(editor).OfType<RoundedButton>().Single(b=>b.Text=="Compress Clip");
        var homeSave=Find(window).OfType<RoundedButton>().Single(b=>b.Text=="Save Clip");
        Require(share.HoverShimmer&&homeSave.Glyph==share.Glyph,"Share shimmer or matching Home action icon is missing");
        Require(Find(editor).OfType<RoundedButton>().Single(b=>b.Name=="UndoEdit").Glyph!=Find(editor).OfType<RoundedButton>().Single(b=>b.Name=="ResetAllEdits").Glyph,"Reset and Undo still share a symbol");
        var tabs=new[]{"Export","Video","Audio","Captions"};
        for(var section=0;section<tabs.Length;section++)
        {
            window.ToggleInspector();await window.Controls.OfType<UiTransition>().Single().Completion;
            var tab=window.Controls.Find("EditorTab"+tabs[section],true).OfType<RoundedButton>().Single();
            Require(tab.Visible&&tab.CompactNavigation&&tab.Width>=32,"Collapsed section icon is missing or not clickable");
            if(section==0){using var capture=new Bitmap(window.Width,window.Height);using(var g=Graphics.FromImage(capture))g.CopyFromScreen(window.Location,Point.Empty,capture.Size);capture.Save(Path.Combine(evidence,"collapsed-sections.png"));}
            tab.PerformClick();var until=DateTime.UtcNow.AddSeconds(4);
            while((!window.InspectorExpanded||window.Controls.OfType<UiTransition>().Single().CoversNativeVideo)&&DateTime.UtcNow<until)await Task.Delay(20);
            Require(window.InspectorExpanded&&editor.SelectedSection==section,"Collapsed section did not expand its requested pane");
        }
        await editor.ShowSectionAsync((int)ClipToolSection.Video);await Task.Delay(200);
        var surface=window.Controls.Find("VideoSurface",true).Single();
        using(var corners=new Bitmap(surface.Width,surface.Height))
        {using(var g=Graphics.FromImage(corners))g.CopyFromScreen(surface.PointToScreen(Point.Empty),Point.Empty,corners.Size);
         var colour=corners.GetPixel(2,2);Require(Math.Abs(colour.R-WindowTheme.Background.R)+Math.Abs(colour.G-WindowTheme.Background.G)+Math.Abs(colour.B-WindowTheme.Background.B)<12,"A rectangular video host is visible outside the rounded viewport");corners.Save(Path.Combine(evidence,"video-corners.png"));}

        await editor.ShowSectionAsync((int)ClipToolSection.Export); await editor.SaveAsync().WaitAsync(TimeSpan.FromSeconds(35));
        Require(editor.LastExportPath is { } output && File.Exists(output) && new FileInfo(output).Length > 0, "Tabbed editor export failed.");
        var metadata = await Task.Run(() => ClipMediaAnalysis.Thumbnail(editor.LastExportPath!, CancellationToken.None).Metadata);
        Require(Math.Abs(metadata.Duration.TotalSeconds - (double)(end.Value - start.Value)) < .15, "Export lost the selected trim.");
        Require(SHA256.HashData(File.ReadAllBytes(source.Path)).SequenceEqual(hash), "Editing changed the source clip.");
        await EditorRecoveryChecks.RunAsync(window, source, evidence);
        Console.WriteLine("PASS aligned Home actions; Video/Audio/Export tabs at compact/wide sizes; retained edits; bidirectional source gains/mute; rapid tab/collapse cleanup; clear navigation; unboxed playback; playable trimmed export; source hash unchanged.");
    }
    private static IEnumerable<Control> Find(Control parent) => parent.Controls.Cast<Control>().SelectMany(control => new[] { control }.Concat(Find(control)));
}
