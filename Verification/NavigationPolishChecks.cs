using System.Reflection;
using InstantReplay.Tray;
using InstantReplay.Poc.Encoding;
internal static class NavigationPolishChecks
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static T Field<T>(object o,string n)=>(T)o.GetType().GetField(n,F)!.GetValue(o)!;
    static void Check(bool b,string reason){if(!b)throw new InvalidDataException(reason);}
    internal static async Task RunAsync(RecorderWindow w,string evidence)
    {
        w.ClientSize=new(1900,1120);w.Location=new(20,20);await Task.Delay(160);
        var home=w.Controls.Find("DashboardSavedClips",true).OfType<ClipGallery>().Single();
        Check(home.Clips.Count==9,"Home does not cap recent clips at nine.");
        var boxes=Enumerable.Range(0,home.Clips.Count).Select(i=>(Rectangle)typeof(ClipGallery).GetMethod("CardBounds",F)!.Invoke(home,[i])!).ToArray();
        Save("home-grid.png");File.WriteAllText(Path.Combine(evidence,"home-bounds.txt"),string.Join("\n",boxes));
        Check(boxes.Select(b=>b.X).Distinct().Count()==3&&boxes.Select(b=>b.Y).Distinct().Count()==3,"Full-size Home is not a 3 by 3 grid.");Save("home-grid.png");
        Check(RecordingQuality.Qhd.Label()=="High · 1440p"&&RecordingQuality.Uhd.Label()=="Max Quality · 4K","Quality labels differ.");
        var sidebar=w.Controls.Find("Sidebar",true).Single();var motion=Field<UiTransition>(w,"_transition");
        sidebar.Controls.OfType<Button>().Single(b=>b.Text=="Clips").PerformClick();await motion.Completion;
        var select=w.Controls.Find("SelectClips",true).OfType<Button>().Single();var inlineFrames=0;var otherFrames=0;
        void Frame(object? o,EventArgs e){if(motion.Kind==NavigationMotion.Inline)inlineFrames++;else otherFrames++;}
        motion.FramePresented+=Frame;select.PerformClick();await motion.Completion;motion.FramePresented-=Frame;
        Check(inlineFrames>5&&otherFrames==0,"Select did not use only inline disclosure motion.");
        foreach(var name in new[]{"SelectAllClips","SelectNonEditedClips","ClearClipSelection","CreateHighlightReel","DeleteSelectedClips"})Check(w.Controls.Find(name,true).OfType<RoundedButton>().Single().Glyph is not null,"Selection action lacks an icon.");Save("select.png");
        select.PerformClick();await motion.Completion;
        var intro=new List<double>();void FilmFrame(){if(Field<bool>(w.Editor.Timeline,"_filmPresented")&&Field<Bitmap[]>(w.Editor.Timeline,"_filmstrip").Length>0)intro.Add(Field<double>(w.Editor.Timeline,"_filmOpacity"));}
        UiFrameClock.Current.Subscribe(FilmFrame);
        w.OpenClip(w.Gallery.Clips.First());await w.PreviewLoad;w.Preview.Pause();
        for(var wait=0;wait<60&&(Field<Bitmap[]>(w.Editor.Timeline,"_filmstrip").Length==0||Field<double>(w.Editor.Timeline,"_filmOpacity")<.99);wait++)await Task.Delay(40);
        UiFrameClock.Current.Unsubscribe(FilmFrame);
        Check(!UiMotion.Enabled||intro.Select(a=>Math.Round(a,2)).Distinct().Count()>5,"Filmstrip skipped its visible loading transition.");
        File.WriteAllText(Path.Combine(evidence,"filmstrip-fade.txt"),string.Join("\n",intro));
        Check(Field<Bitmap[]>(w.Editor.Timeline,"_filmstrip").Length>0&&Field<double>(w.Editor.Timeline,"_filmOpacity")>.95,"Loaded filmstrip was cleared or remained hidden.");
        var workspace=Field<TimelineWorkspace>(w,"_editorWorkspace");var trackMotion=Field<UiTransition>(workspace,"_trackTransition");
        foreach(var name in new[]{"ShowZoomTracks","ShowSpeedTracks","ShowFiltersTracks"})
        {
            var splits=new List<double>();void Presented(object? o,EventArgs e){if(trackMotion.TimelineSplit is{} split)splits.Add(split);}
            var geometry=Field<System.Windows.Media.RectangleGeometry>(w.Preview,"_viewClip").Rect;
            var host=w.Controls.Find("VideoSurface",true).Single();
            var sample=workspace.PointToClient(host.PointToScreen(new((int)geometry.Left+5,(int)(geometry.Top+geometry.Height/2))));
            using var pixel=new Bitmap(1,1);using(var g=Graphics.FromImage(pixel))g.CopyFromScreen(workspace.PointToScreen(sample),Point.Empty,pixel.Size);var original=pixel.GetPixel(0,0);
            var first=true;var previewDifference=0;
            void PreviewFrame(object? o,EventArgs e){if(!first)return;first=false;var frame=trackMotion.CaptureFrame()!;var rgb=new byte[4];frame.CopyPixels(new System.Windows.Int32Rect(sample.X,sample.Y,1,1),rgb,4,0);previewDifference=Math.Abs(rgb[2]-original.R)+Math.Abs(rgb[1]-original.G)+Math.Abs(rgb[0]-original.B);}
            trackMotion.FramePresented+=PreviewFrame;
            trackMotion.FramePresented+=Presented;w.Controls.Find(name,true).OfType<Button>().Single().PerformClick();await trackMotion.Completion;trackMotion.FramePresented-=Presented;trackMotion.FramePresented-=PreviewFrame;
            Check(previewDifference<20,$"Preview snapped on first {name} frame: colour delta {previewDifference}.");
            Check(splits.Count>5&&splits.First()>=splits.Last(),"First-use track did not smoothly raise the timeline.");
            Check(splits.Zip(splits.Skip(1),(a,b)=>b-a).All(d=>d<=.1),"First-use track split reversed.");
        }
        var tabs=Field<NavigationSidebar>(w.Editor,"_sectionNavigation");Check(tabs.Controls.OfType<RoundedButton>().All(b=>b.Font.Bold),"Editor navigation hierarchy is missing.");Save("editor-tracks.png");
        Console.WriteLine($"PASS nine Home clips in three rows/columns, quality labels, {inlineFrames} inline selection frames with icons, and three first-use track split animations.");
        void Save(string n){w.Refresh();using var b=new Bitmap(w.Width,w.Height);using(var g=Graphics.FromImage(b))g.CopyFromScreen(w.Location,Point.Empty,b.Size);b.Save(Path.Combine(evidence,n));}
    }

}
