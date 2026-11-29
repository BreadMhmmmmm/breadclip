using System.Reflection;
using InstantReplay.Tray;
using InstantReplay.Poc.Audio;
using System.Windows.Forms.Integration;
internal static class EditorPolishChecks
{
    private const BindingFlags F=BindingFlags.NonPublic|BindingFlags.Instance;
    private static T Field<T>(object owner,string name)=>(T)owner.GetType().GetField(name,F)!.GetValue(owner)!;
    private static void Check(bool ok,string why){if(!ok)throw new InvalidDataException(why);}
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        window.ClientSize=new(1312,864);window.Location=new(40,40);window.Activate();await Task.Delay(150);
        var transition=Field<UiTransition>(window,"_transition");var sidebar=window.Controls.Find("Sidebar",true).Single();
        var toggle=window.Controls.Find("ToggleSidebar",true).OfType<Button>().Single();
        var status=window.Controls.Find("RecorderStatusBar",true).Single();var shell=Field<TableLayoutPanel>(window,"_shell");
        var statusFrames=0;var openFrames=0;string? failure=null;
        void Presented(object? o,EventArgs e)
        {
            if(transition.CaptureFrame() is not{} frame)return;
            if(transition.Kind==NavigationMotion.Sidebar)
            {
                var point=shell.PointToClient(status.PointToScreen(new(24,20)));var pixel=new byte[4];
                frame.CopyPixels(new System.Windows.Int32Rect(point.X,point.Y,1,1),pixel,4,0);
                if(pixel[0]+pixel[1]+pixel[2]<8)failure="Bottom status strip disappeared during sidebar motion.";
                statusFrames++;
            }
            if(transition.Kind==NavigationMotion.OpenClip)
            {
                if(transition.CoveredBounds.Left<sidebar.Right+window.PointToScreen(Point.Empty).X-2)failure="Clip expansion scaled the sidebar gradient.";
                openFrames++;
            }
        }
        transition.FramePresented+=Presented;
        for(var i=0;i<4;i++){toggle.PerformClick();await transition.Completion;}
        Check(statusFrames>12&&failure is null,failure??"No sidebar frames.");
        var clip=window.Gallery.Clips.First();window.OpenClip(clip);await window.PreviewLoad;window.Preview.Pause();
        Check(openFrames>5&&failure is null,failure??"No clip expansion frames.");
        Check(sidebar.Width==68,"Editor navigation did not collapse after opening.");
        var host=Field<ElementHost>(window.Preview,"_host");Check(host.Region is{} region&&!region.IsVisible(0,0),"Native video surface still has square corners.");
        var move=window.Controls.Find("MoveEditorTools",true).Single();var collapse=Field<RoundedButton>(window,"_inspectorToggle");
        Check(!collapse.Borderless&&collapse.RaisedSurface&&Math.Abs(collapse.Top+collapse.Height/2d-move.Top-move.Height/2d)<1,$"Collapse button is not centred/aligned with docking: collapse={collapse.Bounds}, move={move.Bounds}, borderless={collapse.Borderless}, raised={collapse.RaisedSurface}.");
        Check(!window.Controls.Find("FitTimeline",true).Any(),"Fit timeline is still displayed.");
        var play=Field<RoundedButton>(window.Preview,"_toggle");Check(play.Width<80,"Play is still a wide labelled button.");
        await window.Editor.ShowSectionAsync(1);window.Editor.OpenTool("Trim");await Task.Delay(100);
        var start=Field<NumericUpDown>(window.Editor,"_start");var end=Field<NumericUpDown>(window.Editor,"_end");
        end.Value=3;start.Value=1;
        Check(window.Preview.Position==TimeSpan.FromSeconds(1),"Trim did not seek to its new start.");
        window.Preview.Seek(TimeSpan.Zero);Check(window.Preview.Position==TimeSpan.FromSeconds(1),"Seek escaped before trim start.");
        window.Preview.Seek(TimeSpan.FromSeconds(20));Check(window.Preview.Position==TimeSpan.FromSeconds(3),"Seek escaped after trim end.");
        var timeline=window.Editor.Timeline;timeline.Position=TimeSpan.Zero;Check(timeline.Position==TimeSpan.FromSeconds(1),"Timeline escaped before trim start.");
        timeline.Position=TimeSpan.FromSeconds(20);Check(timeline.Position==TimeSpan.FromSeconds(3),"Timeline escaped after trim end.");
        typeof(WaveformTimeline).GetMethod("OnMouseWheel",F)!.Invoke(timeline,[new HandledMouseEventArgs(MouseButtons.None,0,timeline.Width-30,80,-12000)]);
        Check(timeline.Position<=TimeSpan.FromSeconds(3)&&window.Preview.Position<=TimeSpan.FromSeconds(3),"Wheel escaped after trim.");
        Save("video-tools.png");
        foreach(var box in window.Editor.Controls.OfType<Control>().SelectMany(Descend).OfType<ModernNumberBox>())
            if(box.Visible){Check(box.Region is{} outline&&!outline.IsVisible(0,0),$"Numeric input bounds/corners invalid: {box.Name}, {box.Bounds}.");}
        await window.Editor.ShowSectionAsync(2);await Task.Delay(100);
        var mic=window.Controls.Find("AudioTrackGain-"+window.Preview.AudioTracks.First(t=>t.Name.Contains("Microphone")).Stream,true).OfType<TrackBar>().Single();
        mic.Value=160;Check(window.Editor.Timeline.TrackGains.Any(g=>Math.Abs(g.Value-1.6)<.001),"Mic volume slider did not update the clip mix.");Save("audio-tools.png");
        await window.Editor.SaveAsync().WaitAsync(TimeSpan.FromSeconds(90));
        Check(window.Editor.LastExportPath is{} path&&ClipAudioLayout.Read(path)?.Tracks.Count==3,"Edited copy did not preserve its three audio sources.");
        transition.FramePresented-=Presented;
        File.WriteAllText(Path.Combine(evidence,"motion.txt"),$"{statusFrames} sidebar/status frames; {openFrames} clip-open frames; root-only expansion followed by navigation collapse; no sampled status blackout.");
        Console.WriteLine("PASS separate clip/sidebar motion, persistent bottom strip, rounded native video/input corners, aligned collapse button, trim-bounded seek/wheel, compact transport, live clip mic slider and exported three source tracks.");
        void Save(string name){window.Refresh();using var b=new Bitmap(window.Width,window.Height);using(var g=Graphics.FromImage(b))g.CopyFromScreen(window.Location,Point.Empty,b.Size);b.Save(Path.Combine(evidence,name));}
    }
    private static IEnumerable<Control> Descend(Control c){yield return c;foreach(Control child in c.Controls)foreach(var nested in Descend(child))yield return nested;}
}
