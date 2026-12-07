using System.Reflection;
using InstantReplay.Tray;
internal static class InspectorHandoffChecks
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static T Field<T>(object o,string n)=>(T)o.GetType().GetField(n,F)!.GetValue(o)!;
    static Bitmap Screen(Rectangle bounds)
    {
        var image=new Bitmap(bounds.Width,bounds.Height);
        using var graphics=Graphics.FromImage(image);graphics.CopyFromScreen(bounds.Location,Point.Empty,bounds.Size);return image;
    }
    internal static async Task RunAsync(RecorderWindow window,string evidence,UiTransition transition)
    {
        var body=Field<Control>(window,"_editorBody");var timeline=window.Editor.Timeline;var report=new List<string>();
        for(var run=0;run<4;run++)
        {
            if(run==2){window.Controls.Find("MoveEditorTools",true).OfType<Button>().Single().PerformClick();await transition.Completion;await Task.Delay(120);}
            Bitmap? endpoint=null;var fallback=false;
            void Frame(object? sender,EventArgs args)
            {
                if(transition.ToggleAngle is not{} angle)return;
                if(run>=2&&!fallback)
                {
                    fallback=true;var cover=Field<object>(transition,"_cover");
                    Field<IDisposable>(cover,"_expansionRenderer").Dispose();
                    cover.GetType().GetField("_expansionRenderer",F)!.SetValue(cover,null);
                    typeof(Control).GetMethod("SetStyle",F)!.Invoke(cover,[ControlStyles.OptimizedDoubleBuffer,true]);
                }
                var activeCover=Field<object>(transition,"_cover");
                if(Field<double>(activeCover,"_progress")<1||transition.Animating||endpoint is not null)return;
                typeof(UiTransition).GetMethod("DwmFlush",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,null);
                endpoint=Screen(transition.CoveredBounds);
            }
            var right=Field<bool>(window,"_inspectorRight");
            var probe=body.PointToScreen(new Point(right?body.Width-8:8,body.Height/2));
            using var initial=Screen(new Rectangle(probe,new Size(1,1)));
            var expected=initial.GetPixel(0,0);var threshold=expected.R+expected.G+expected.B-18;
            var screenBounds=body.RectangleToScreen(body.ClientRectangle);
            using var stop=new CancellationTokenSource();
            var samples=Task.Run(()=>
            {
                var capturedDark=false;var levels=new List<int>();using var pixel=new Bitmap(1,1);using var graphics=Graphics.FromImage(pixel);
                while(!stop.IsCancellationRequested)
                {
                    graphics.CopyFromScreen(probe,Point.Empty,new Size(1,1));
                    var colour=pixel.GetPixel(0,0);var level=colour.R+colour.G+colour.B;levels.Add(level);
                    if(level<threshold&&!capturedDark)
                    {capturedDark=true;using var dark=Screen(screenBounds);dark.Save(Path.Combine(evidence,$"dark-{run}.png"));}
                    Thread.Sleep(4);
                }
                return levels;
            });
            await Task.Delay(12);
            transition.FramePresented+=Frame;window.ToggleInspector();await window.InspectorMotion;transition.FramePresented-=Frame;
            await Task.Delay(24);stop.Cancel();var levels=await samples;
            if(levels.Count<8||levels.Any(level=>level<threshold))throw new InvalidDataException($"Pane flashed dark during transition {run}, minimum {levels.DefaultIfEmpty().Min()} vs threshold {threshold}.");
            report.Add($"flash {run}: {levels.Count} samples, minimum {levels.Min()}, allowed minimum {threshold}");
            await Task.Delay(120);
            using var native=Screen(body.RectangleToScreen(body.ClientRectangle));
            using var animated=endpoint??throw new InvalidDataException("No final inspector frame.");
            var at=body.PointToClient(timeline.PointToScreen(Point.Empty));
            var changed=0;var max=0;var sum=0L;var count=0;
            var bounds=Rectangle.Intersect(new Rectangle(at,timeline.Size),body.ClientRectangle);
            for(var y=bounds.Top;y<bounds.Bottom;y++)for(var x=bounds.Left;x<bounds.Right;x++)
            {
                var a=animated.GetPixel(x,y);var b=native.GetPixel(x,y);var delta=Math.Max(Math.Abs(a.R-b.R),Math.Max(Math.Abs(a.G-b.G),Math.Abs(a.B-b.B)));
                if(delta>3)changed++;max=Math.Max(max,delta);sum+=delta;count++;
            }
            native.Save(Path.Combine(evidence,$"handoff-native-{run}.png"));animated.Save(Path.Combine(evidence,$"handoff-animated-{run}.png"));
            if(changed!=0)
            {
                native.Save(Path.Combine(evidence,$"mismatch-native-{run}.png"));
                animated.Save(Path.Combine(evidence,$"mismatch-animated-{run}.png"));
                throw new InvalidDataException($"Timeline changes colour at handoff in {changed} pixels.");
            }
            var frame=Field<Control>(window,"_previewHost");var frameOrigin=body.PointToClient(frame.PointToScreen(Point.Empty));var edgeChanges=0;
            for(var y=0;y<frame.Height;y++)for(var x=0;x<frame.Width;x++)
            {
                if(x>=8&&x<frame.Width-8&&y>=8&&y<frame.Height-8)continue;
                var px=frameOrigin.X+x;var py=frameOrigin.Y+y;
                var a=animated.GetPixel(px,py);var b=native.GetPixel(px,py);
                if(Math.Abs(a.R-b.R)>3||Math.Abs(a.G-b.G)>3||Math.Abs(a.B-b.B)>3)edgeChanges++;
            }
            if(edgeChanges!=0)throw new InvalidDataException($"Preview border changes in {edgeChanges} pixels at handoff.");
            report.Add($"border {run}: {edgeChanges} changed pixels");
            var pane=window.Editor;var paneOrigin=body.PointToClient(pane.PointToScreen(Point.Empty));var paneChanges=0;
            for(var y=0;y<pane.Height;y++)for(var x=0;x<pane.Width;x++)
            {
                if(x>=5&&x<pane.Width-5&&y>=5&&y<pane.Height-5)continue;
                var a=animated.GetPixel(paneOrigin.X+x,paneOrigin.Y+y);var b=native.GetPixel(paneOrigin.X+x,paneOrigin.Y+y);
                if(Math.Abs(a.R-b.R)>3||Math.Abs(a.G-b.G)>3||Math.Abs(a.B-b.B)>3)paneChanges++;
            }
            if(paneChanges!=0)throw new InvalidDataException($"Inspector border changes in {paneChanges} pixels at handoff.");
            report.Add($"pane border {run}: {paneChanges} changed pixels");
            report.Add($"{run}: timeline changed {changed}/{count}, max {max}, mean {sum/(double)count:F4}");
            native.Save(Path.Combine(evidence,$"handoff-native-{run}.png"));animated.Save(Path.Combine(evidence,$"handoff-animated-{run}.png"));
        }
        File.WriteAllLines(Path.Combine(evidence,"handoff.txt"),report);Console.WriteLine(string.Join("\n",report));
    }
}
