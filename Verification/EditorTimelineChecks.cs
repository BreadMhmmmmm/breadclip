using System.Reflection;
using System.Security.Cryptography;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Tray;

internal static class EditorTimelineChecks
{
    private static readonly BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static T Field<T>(object owner,string name)=>(T)owner.GetType().GetField(name,Flags)!.GetValue(owner)!;
    private static void Require(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    private static void Send(Control target,string method,params object[] args)=>typeof(Control).GetMethod(method,Flags)!.Invoke(target,args);
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        var clip=window.Gallery.Clips.First(c=>c.Name=="source.mp4");var hash=SHA256.HashData(File.ReadAllBytes(clip.Path));window.OpenClip(clip);var opening=window.PreviewLoad;
        var wait=System.Diagnostics.Stopwatch.StartNew();while(!window.EditorVisible&&wait.ElapsedMilliseconds<5000)await Task.Delay(10);
        window.PerformLayout();var editor=window.Editor;var actions=editor.Controls.Find("EditorActions",true).Single();actions.PerformLayout();
        Require(actions.Width>=200&&actions.Height>=40&&All(actions).OfType<Button>().Where(b=>b.Text is "Save video copy" or "Export audio").All(b=>b.Visible&&b.Width>40&&b.Height>20),"First-open export actions are not visible and laid out");
        await opening.WaitAsync(TimeSpan.FromSeconds(30));
        Require(window.Preview.Duration>TimeSpan.Zero,"First-open loading did not produce a playable preview");
        var share=All(window).OfType<Button>().Single(b=>b.Text=="Compress Clip");
        Require(share.Visible&&share.Parent?.Name=="EditorShareAction","Share clip is not available in Editing tools");
        Require(share.Height>=44&&share.Width>=editor.Width-40&&share.RectangleToScreen(share.ClientRectangle).Top>editor.Controls.Find("ResetAllEdits",true).OfType<Button>().Single().PointToScreen(Point.Empty).Y,"Primary Share action is too small or separated from the editor tools");
        Require(!editor.HasChanges,"Default enabled tracks created edits");
        foreach(var name in new[]{"ShowZoomTracks","ShowSpeedTracks","ShowFiltersTracks","ShowAudioTracks"})
        {var tag=window.Controls.Find(name,true).OfType<RoundedButton>().Single();Require(tag.Emphasized==(name=="ShowAudioTracks"),"Unexpected default track visibility");if(!tag.Emphasized)tag.PerformClick();}
        await editor.ShowSectionAsync(1);var timeline=editor.Timeline;
        int X(double seconds)=>(int)Math.Round((float)typeof(WaveformTimeline).GetMethod("X",Flags)!.Invoke(timeline,[seconds])!);
        void Mouse(string action,int x,int y)=>Send(timeline,action,new MouseEventArgs(MouseButtons.Left,1,x,y,0));
        int Y(int lane)=>(int)typeof(WaveformTimeline).GetMethod("LaneTop",Flags)!.Invoke(timeline,[lane])!+21;
        void Drag(double start,double end,int y){Mouse("OnMouseDown",X(start),y);Mouse("OnMouseMove",X(end),y);Mouse("OnMouseUp",X(end),y);}
        Console.WriteLine($"Timeline size={timeline.Size} duration={timeline.Duration} shown={Field<bool>(timeline,"_showZoom")} preview={window.Preview.LoadedPath}");
        using(var before=new Bitmap(window.Width,window.Height)){window.DrawToBitmap(before,new(Point.Empty,before.Size));before.Save(Path.Combine(evidence,"before-drag.png"));}
        Drag(.5,1.5,Y(1));Console.WriteLine($"Zoom count={editor.CurrentEdit.ZoomRanges?.Count}, status={Field<Label>(editor,"_status").Text}, motion={Field<int>(timeline,"_motionDrag")}");Require(editor.CurrentEdit.ZoomRanges?.Count==1,"Empty zoom-lane drag did not create a range");
        var history=Field<int>(editor,"_historyAt");Drag(1,2,Y(1));
        Require(Math.Abs(editor.CurrentEdit.ZoomRanges![0].Start-1.5)<.04&&Field<int>(editor,"_historyAt")==history+1,"Zoom drag did not move range as one undo step");
        editor.Controls.Find("UndoEdit",true).OfType<Button>().Single().PerformClick();Require(Math.Abs(editor.CurrentEdit.ZoomRanges![0].Start-.5)<.04,"Undo failed to restore zoom range");editor.Controls.Find("RedoEdit",true).OfType<Button>().Single().PerformClick();
        Drag(2.5,3,Y(1));Require(Math.Abs(editor.CurrentEdit.ZoomRanges![0].End-3)<.04,"Zoom edge did not resize");
        var original=editor.CurrentEdit.ZoomRanges[0];Mouse("OnMouseDown",X(2),Y(1));Mouse("OnMouseMove",X(2.7),Y(1));timeline.Capture=false;Require(editor.CurrentEdit.ZoomRanges[0]==original,"Capture loss committed zoom drag");
        Field<TrackBar>(editor,"_motionZoom").Value=200;Require(editor.CurrentEdit.ZoomRanges[0].Zoom==2,"Amount slider ignored selected zoom");
        var preview=window.Preview;preview.Seek(TimeSpan.FromSeconds(2));await Task.Delay(100);
        editor.OpenTool("Zoom");Require(preview.PickFocus,"Selecting a zoom did not enable direct focus picking");
        var layers=Field<System.Windows.Controls.Grid>(preview,"_videoLayers");var cropBefore=preview.Crop;
        Require(!preview.PickFocusAt(new(-1,-1))&&preview.PickFocus,"Focus accepted a point outside video");
        Require(preview.PickFocusAt(new(layers.ActualWidth*.65,layers.ActualHeight*.5))&&preview.Crop==cropBefore&&editor.CurrentEdit.ZoomRanges[0].X>.5,"Video focus pick did not update the selected zoom independently of crop");
        Drag(.5,1.5,Y(2));Drag(1.5,2,Y(2));Require(editor.CurrentEdit.Speeds?.Count==1&&Math.Abs(editor.CurrentEdit.Speeds[0].End-2)<.04,"Speed create/resize failed");
        Drag(1.2,1.8,Y(2));Require(editor.CurrentEdit.Speeds![0].Start>.9,"Speed body did not move");
        Drag(3,3.6,Y(2));Drag(editor.CurrentEdit.Speeds[0].End,3.8,Y(2));Require(editor.CurrentEdit.Speeds[0].End<=editor.CurrentEdit.Speeds[1].Start,"Speed resize overlaps adjacent range");
        Drag(.5,1.5,Y(3));Require(editor.CurrentEdit.Filters?.Count==1,"Filter range not created");
        await Task.Delay(400);editor.OpenTool("Filters");editor.Controls.Find("FilterLook",true).OfType<ComboBox>().Single().SelectedItem=VideoFilter.Noir;Field<TrackBar>(editor,"_filterStrength").Value=100;
        Require(editor.CurrentEdit.Filters![0].Filter==VideoFilter.Noir&&editor.CurrentEdit.Filters[0].Strength==1,$"Filter swatch/strength did not update selected range: {editor.CurrentEdit.Filters[0]}, visible={editor.Controls.Find("FilterNoir",true).Single().Visible}, section={editor.SelectedSection}");
        Drag(1,2,Y(3));Require(editor.CurrentEdit.Filters[0].Start>1.4,"Filter range did not move");
        preview.Seek(TimeSpan.FromSeconds(2));Require(Field<System.Windows.Controls.MediaElement>(preview,"_media").Effect is VideoColourEffect,"Preview ignored active filter");
        preview.Seek(TimeSpan.Zero);Require(Field<System.Windows.Controls.MediaElement>(preview,"_media").Effect is null,"Preview filter leaked outside its range");
        var swatch=new System.Windows.Controls.Border{Width=32,Height=32,Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(200,80,40))};
        var shader=new VideoColourEffect();shader.Set(FilterColour.For(VideoFilter.Mono,1));swatch.Effect=shader;
        swatch.Measure(new(32,32));swatch.Arrange(new(0,0,32,32));swatch.UpdateLayout();
        var rendered=new System.Windows.Media.Imaging.RenderTargetBitmap(32,32,96,96,System.Windows.Media.PixelFormats.Pbgra32);rendered.Render(swatch);var pixel=new byte[4];rendered.CopyPixels(new System.Windows.Int32Rect(16,16,1,1),pixel,4,0);
        Require(Math.Abs(pixel[0]-pixel[2])<3&&Math.Abs(pixel[1]-pixel[2])<3&&pixel[2]>30,"Preview shader did not render a monochrome pixel");
        var expectedChildren=5+(timeline.TrackCount>1?timeline.TrackCount:0);
        timeline.Focus();Send(timeline,"OnKeyDown",new KeyEventArgs(Keys.Up));Require(timeline.AccessibilityObject.GetChildCount()==expectedChildren&&timeline.AccessibilityObject.GetChild(0)?.DefaultAction=="Select effect","Ranges or audio disclosure are not accessible");
        timeline.AccessibilityObject.GetChild(0)!.DoDefaultAction();var focusX=editor.CurrentEdit.ZoomRanges![0].X;
        Send(timeline,"OnKeyDown",new KeyEventArgs(Keys.Control|Keys.Right));Require(editor.CurrentEdit.ZoomRanges[0].X>focusX,"Keyboard focus adjustment failed");
        Send(timeline,"OnKeyDown",new KeyEventArgs(Keys.Escape));Require(!preview.PickFocus,"Deselecting zoom left focus picking active");
        var groups=Field<Dictionary<string,EditorToolGroup>>(editor,"_toolGroups");
        Require(groups["Trim"]==groups["Crop"]&&groups["Crop"]==groups["Magnify"],"Framing aliases do not share one tool group");
        foreach(var title in new[]{"Zoom","Slow motion & speed","Filters","Trim"})
        {
            editor.OpenTool(title);
            Require(groups[title].Expanded&&groups[title].Parent!.Controls.OfType<EditorToolGroup>().Count(g=>g.Expanded)==1,"Opening a tool did not close its siblings");
        }
        var edits=editor.CurrentEdit;var height=timeline.ContentHeight;
        Require(Field<bool>(timeline,"_audioExpanded"),"Multiple audio sources should start expanded");
        timeline.AccessibilityObject.GetChild(4)!.DoDefaultAction();
        Require(timeline.ContentHeight==height-(timeline.TrackCount-1)*62,"Audio collapse did not hide individual sources");
        timeline.Controls.Find("TimelineAudioGroup",true).OfType<Button>().Single().PerformClick();
        var stream=timeline.TrackGains.Keys.First();var level=timeline.TrackGains[stream];
        timeline.ToggleTrackMute(stream);Require(timeline.TrackGains[stream]==0,"Collapsed source mute failed");
        timeline.ToggleTrackMute(stream);Require(timeline.TrackGains[stream]==level,"Collapsed source unmute lost its level");
        foreach(var name in new[]{"ShowZoomTracks","ShowSpeedTracks","ShowFiltersTracks","ShowAudioTracks"})All(window).OfType<Button>().Single(b=>b.Name==name).PerformClick();
        Require(timeline.AccessibilityObject.GetChildCount()==0&&editor.CurrentEdit.ZoomRanges!.SequenceEqual(edits.ZoomRanges!)&&editor.CurrentEdit.Speeds!.SequenceEqual(edits.Speeds!)&&editor.CurrentEdit.Filters!.SequenceEqual(edits.Filters!),"Hiding timeline groups removed edits");
        foreach(var name in new[]{"ShowZoomTracks","ShowSpeedTracks","ShowFiltersTracks","ShowAudioTracks"})All(window).OfType<Button>().Single(b=>b.Name==name).PerformClick();
        Require(timeline.ContentHeight==height&&timeline.AccessibilityObject.GetChildCount()==expectedChildren,"Restoring groups lost ranges or compact audio state");
        for(var sizeIndex=0;sizeIndex<2;sizeIndex++)
        {
            window.ClientSize=sizeIndex==0?new(1060,760):new(1560,950);await Task.Delay(120);
            for(var section=0;section<4;section++)
            {
                await editor.ShowSectionAsync(section);if(section==1){editor.OpenTool("Filters");Require(All(editor).OfType<FilterPresetButton>().Select(t=>t.Left).Distinct().Count()==3,"Filter presets did not keep a responsive three-column grid");}await Task.Delay(100);
                foreach(var card in All(editor).OfType<EditorToolGroup>())if(card.Visible)
                {var bounds=editor.RectangleToClient(card.RectangleToScreen(card.ClientRectangle));Require(bounds.Left>=0&&bounds.Right<=editor.ClientSize.Width,$"Tool card overflows: {card.Title}");}
                Require(All(editor).OfType<Label>().Where(l=>l.Visible&&!l.AutoSize&&!string.IsNullOrEmpty(l.Text)).All(l=>l.Width>0&&l.Height>=l.Font.Height),"Field label collapsed");
                Require(share.Visible&&FitsParents(share,share.Parent!)&&All(actions).OfType<Button>().Where(b=>b.Text is "Save video copy" or "Export audio").All(b=>(section!=0||b.Visible&&FitsParents(b,actions))),"Sticky export actions clipped after tab/resize");
                File.WriteAllLines(Path.Combine(evidence,$"actions-{window.ClientSize.Width}-{section}.txt"),All(actions).Select(c=>$"{c.GetType().Name} {c.Text}: {c.Bounds} parent {c.Parent?.GetType().Name} {c.Parent?.ClientSize} visible={c.Visible}"));
                using(var screen=new Bitmap(window.Width,window.Height)){using(var graphics=Graphics.FromImage(screen))graphics.CopyFromScreen(window.Location,Point.Empty,screen.Size);screen.Save(Path.Combine(evidence,$"display-{window.ClientSize.Width}-{section}.png"));}
                using var image=new Bitmap(window.Width,window.Height);window.DrawToBitmap(image,new(Point.Empty,image.Size));image.Save(Path.Combine(evidence,$"focus-{window.ClientSize.Width}-{section}.png"));
            }
        }
        await editor.ShowSectionAsync(0);var expected=editor.CurrentEdit.OutputSeconds;await editor.SaveAsync().WaitAsync(TimeSpan.FromSeconds(60));
        Require(editor.LastExportPath is{} output&&Math.Abs(HighlightReel.Duration(output).TotalSeconds-expected)<.1,"Export ignored effect/speed ranges");Require(SHA256.HashData(File.ReadAllBytes(clip.Path)).SequenceEqual(hash),"Source changed");
        var metadataOnly=Path.Combine(Path.GetDirectoryName(clip.Path)!,"audio-defaults.mp4");File.Copy(clip.Path,metadataOnly);(InstantReplay.Poc.Audio.ClipAudioLayout.Read(metadataOnly)! with{MasterGain=.4}).Append(metadataOnly);
        window.Preview.Release();await window.Preview.OpenAsync(metadataOnly,false);await window.Preview.ConfigureAudioAsync(CancellationToken.None);editor.AudioReady();
        Require(Field<ClipWaveforms?>(editor,"_waveforms") is null&&!editor.HasChanges&&All(editor).OfType<Button>().Single(b=>b.Text=="Export audio").Enabled,"Early metadata/audio readiness failed");
        await editor.SaveAsync();Require(Math.Abs(InstantReplay.Poc.Audio.ClipAudioLayout.Read(editor.LastExportPath!)!.MasterGain-.4)<.001,"Early export lost source gain");
        Console.WriteLine("PASS single-open tools, collapsed audio/mute, non-destructive visibility, pinned Share, default tracks, zoom/speed/filter create/move/resize, one-gesture undo, cancel/accessibility, responsive tools/sticky export, playable timed effects, early audio readiness and original preservation");
    }
    private static bool FitsParents(Control child,Control stop)
    {var bounds=child.RectangleToScreen(child.ClientRectangle);for(var parent=child.Parent;parent is not null;parent=parent.Parent){if(!parent.RectangleToScreen(parent.ClientRectangle).Contains(bounds))return false;if(parent==stop)break;}return true;}
    private static IEnumerable<Control> All(Control parent)=>parent.Controls.Cast<Control>().SelectMany(c=>new[]{c}.Concat(All(c)));
}
