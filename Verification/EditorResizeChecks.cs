using System.Reflection;
using System.Runtime.InteropServices;
using InstantReplay.Tray;

internal static class EditorResizeChecks
{
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags,uint dx,uint dy,uint data,nuint extra);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    private static IEnumerable<Control> All(Control c)=>new[]{c}.Concat(c.Controls.Cast<Control>().SelectMany(All));
    private static void Require(bool condition,string message){if(!condition)throw new InvalidDataException(message);}
    private static T Property<T>(object value,string name)=>(T)value.GetType().GetProperty(name,BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(value)!;
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        window.OpenClip(window.Gallery.Clips.First(c=>c.Name=="source.mp4"));await window.PreviewLoad;
        window.Preview.Pause();window.ClientSize=new(1531,978);await Task.Delay(250);
        var workspace=All(window).OfType<TimelineWorkspace>().Single();var grip=window.Controls.Find("ResizeTimeline",true).Single();
        var savedPointer=Cursor.Position;var report=new List<string>();
        try
        {
            var start=workspace.TimelineHeight;
            await Drag(-120);var enlarged=workspace.TimelineHeight;
            Require(enlarged>=start+100,$"Drag up failed: {start}->{enlarged}");Save("enlarged.png");
            var timeline=window.Editor.Timeline;
            Require(timeline.TrackCount>1&&timeline.Controls.Find("TimelineAudioGroup",true).OfType<Button>().Single().Text.Contains(timeline.TrackCount.ToString()),"Multi-source fixture has not loaded");
            Require((bool)typeof(WaveformTimeline).GetField("_audioExpanded",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(timeline)!,"Audio sources did not open expanded by default");
            Require(Property<int>(timeline,"MotionHeight")>42&&Property<int>(timeline,"VideoHeight")>38,"Extra timeline space did not enlarge editable tracks");
            var used=Property<int>(timeline,"AudioTop")+Property<int>(timeline,"AudioRows")*Property<int>(timeline,"LaneHeight");
            Require(timeline.Height-used==8,$"Timeline leaves unused workspace: {timeline.Height-used} pixels");
            await Drag(120);var restored=workspace.TimelineHeight;
            Require(Math.Abs(restored-start)<=3,$"Drag down failed: {start}->{enlarged}->{restored}");Save("restored.png");
            workspace.ResizeTimeline(workspace.Height);await Task.Delay(80);
            var atLimit=workspace.TimelineHeight;
            var limitPoint=grip.PointToScreen(new(grip.Width/2,grip.Height/2));Cursor.Position=limitPoint;
            mouse_event(2,0,0,0,0);await Task.Delay(30);Cursor.Position=new(limitPoint.X,limitPoint.Y-60);await Task.Delay(40);
            Require(workspace.TimelineHeight==atLimit,"Timeline exceeded minimum video height");
            Cursor.Position=new(limitPoint.X,limitPoint.Y-40);await Task.Delay(50);mouse_event(4,0,0,0,0);await Task.Delay(50);
            Require(workspace.TimelineHeight<=atLimit-18,"Reversing at the size limit left a drag dead zone");
            report.Add($"Limit reversal: {atLimit}->{workspace.TimelineHeight}; source audio expanded and all tracks fill available height.");
            workspace.ResetSize();
            foreach(var section in new[]{0,1,2,3})
            {
                await window.Editor.ShowSectionAsync(section);await Task.Delay(100);window.Update();
                using var screenshot=new Bitmap(window.Width,window.Height);using(var g=Graphics.FromImage(screenshot))g.CopyFromScreen(window.Location,Point.Empty,screenshot.Size);
                foreach(var card in All(window.Editor).OfType<EditorToolGroup>().Where(c=>c.Visible))
                {
                    var at=window.PointToClient(card.PointToScreen(Point.Empty));
                    var viewport=All(window.Editor).OfType<SmoothPanel>().FirstOrDefault(c=>c.Visible&&c.Contains(card));
                    if(viewport is not null&&!viewport.RectangleToScreen(viewport.ClientRectangle).Contains(card.PointToScreen(new(1,1))))continue;
                    var actual=screenshot.GetPixel(at.X+1,at.Y+1);var adjacent=screenshot.GetPixel(at.X-2,at.Y+1);
                    Require(Difference(actual,adjacent)<=6,$"Dark card corner in {section}/{card.Title}: {actual} vs {adjacent}");
                }
                screenshot.Save(Path.Combine(evidence,$"section-{section}.png"));
            }
            var transition=window.Controls.OfType<UiTransition>().Single();
            foreach(var size in new[]{new Size(1060,760),new Size(1531,978)})
            {
                window.ClientSize=size;await Task.Delay(120);
                foreach(var direction in new[]{"close","open"})
                {
                    var widths=new List<double>();var gaps=new List<double>();long last=0;
                    using var presented=new ManualResetEventSlim();
                    var pane=window.Editor.RectangleToScreen(new(0,0,PreviewEditor.ExpandedWidth,110));
                    var captures=Task.Run(()=>{var images=new List<Bitmap>();if(!presented.Wait(TimeSpan.FromSeconds(4)))throw new InvalidDataException("No inspector frames presented");var clock=System.Diagnostics.Stopwatch.StartNew();while(clock.ElapsedMilliseconds<360){var image=new Bitmap(pane.Width,pane.Height);using(var g=Graphics.FromImage(image))g.CopyFromScreen(pane.Location,Point.Empty,pane.Size);images.Add(image);Thread.Sleep(16);}return images;});
                    void Frame(object? sender,EventArgs e){if(transition.Kind!=NavigationMotion.Inspector||!transition.Animating||transition.InspectorWidth is not{} width)return;var now=System.Diagnostics.Stopwatch.GetTimestamp();if(last!=0)gaps.Add(System.Diagnostics.Stopwatch.GetElapsedTime(last,now).TotalMilliseconds);last=now;widths.Add(width);}
                    void Signal(object? sender,EventArgs e){if(transition.Animating)presented.Set();}
                    transition.FramePresented+=Frame;transition.FramePresented+=Signal;window.ToggleInspector();await window.InspectorMotion;transition.FramePresented-=Frame;transition.FramePresented-=Signal;
                    var frames=await captures;for(var index=0;index<frames.Count;index++){using var frame=frames[index];frame.Save(Path.Combine(evidence,$"slide-{size.Width}-{direction}-{index:00}.png"));}
                    Require(!transition.CoversNativeVideo&&widths.DistinctBy(w=>(int)w).Count()>=12,"Inspector skipped its sliding frames");
                    Require(widths.Zip(widths.Skip(1),(a,b)=>direction=="open"?b>=a:a>=b).All(v=>v),"Inspector jittered in the wrong direction");
                    report.Add($"Inspector {size.Width} {direction}: {widths.Count} frames, max paint {transition.MaximumPaintMilliseconds:F2} ms, p95 interval {gaps.Order().ElementAt((int)((gaps.Count-1)*.95)):F2} ms, max interval {gaps.Max():F2} ms.");
                    Save($"inspector-{size.Width}-{direction}.png");
                }
            }
            File.WriteAllLines(Path.Combine(evidence,"resize.txt"),report);
            Console.WriteLine(string.Join(Environment.NewLine,report));
            Console.WriteLine("PASS native bidirectional resizing, limit reversal, growing lanes, expanded source audio, rounded card corners and compact/wide inspector motion");
        }
        finally{mouse_event(4,0,0,0,0);Cursor.Position=savedPointer;File.WriteAllLines(Path.Combine(evidence,"resize.txt"),report);}
        async Task Drag(int delta)
        {
            var point=grip.PointToScreen(new(grip.Width/2,grip.Height/2));
            report.Add($"grip {grip.Bounds}, hit self={WindowFromPoint(point)==grip.Handle}, height {workspace.TimelineHeight}");
            Require(WindowFromPoint(point)==grip.Handle,"Resize grip is obscured by another HWND");
            Cursor.Position=point;await Task.Delay(40);mouse_event(2,0,0,0,0);await Task.Delay(30);
            Require(grip.Capture,"Native pointer down failed to capture grip");
            var area=workspace.RectangleToScreen(new(Math.Max(0,workspace.Width/2-150),0,Math.Min(300,workspace.Width),workspace.Height));
            var captures=Task.Run(()=>{var images=new List<Bitmap>();var clock=System.Diagnostics.Stopwatch.StartNew();while(clock.ElapsedMilliseconds<360){var image=new Bitmap(area.Width,area.Height);using(var g=Graphics.FromImage(image))g.CopyFromScreen(area.Location,Point.Empty,area.Size);images.Add(image);Thread.Sleep(16);}return images;});
            for(var i=1;i<=15;i++){Cursor.Position=new(point.X,point.Y+delta*i/15);await Task.Delay(16);report.Add($"drag {i}: height={workspace.TimelineHeight}, capture={grip.Capture}, grip={grip.Top}");}
            mouse_event(4,0,0,0,0);await Task.Delay(60);
            var images=await captures;for(var index=0;index<images.Count;index++){using var image=images[index];image.Save(Path.Combine(evidence,$"drag-{(delta<0?"up":"down")}-{index:00}.png"));}
        }
        void Save(string name){using var image=new Bitmap(window.Width,window.Height);using(var g=Graphics.FromImage(image))g.CopyFromScreen(window.Location,Point.Empty,image.Size);image.Save(Path.Combine(evidence,name));}
    }
    private static int Difference(Color a,Color b)=>Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);
}
