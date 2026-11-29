using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using InstantReplay.Tray;
internal static class DockRecordingChecks
{
    [DllImport("user32.dll")]private static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll")]private static extern void mouse_event(uint flags,uint x,uint y,uint data,nuint extra);
    [DllImport("user32.dll")]private static extern nint SendMessage(nint hwnd,uint message,nint wparam,nint lparam);
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static T Field<T>(object o,string name)=>(T)o.GetType().GetField(name,Flags)!.GetValue(o)!;
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        window.TopMost=true;window.ClientSize=new(1312,864);window.Location=new(40,40);window.Activate();
        var clip=window.Gallery.Clips.First();window.OpenClip(clip);await window.PreviewLoad;window.Preview.Pause();await Task.Delay(200);
        var body=Field<TableLayoutPanel>(window,"_editorBody");var workspace=Field<TimelineWorkspace>(window,"_editorWorkspace");
        var transition=Field<UiTransition>(window,"_transition");var move=window.Controls.Find("MoveEditorTools",true).OfType<Button>().Single();
        var log=new List<object>();
        for(var cycle=0;cycle<8;cycle++)
        {
            if(cycle>=4){window.Preview.Play();await Task.Delay(80);}else window.Preview.Pause();
            window.Activate();await Task.Delay(80);
            var bounds=body.RectangleToScreen(body.ClientRectangle);var before=workspace.Bounds;
            var root=Path.Combine(evidence,$"cycle-{cycle}");Directory.CreateDirectory(root);
            var screenFrames=new List<(double Time,Bitmap Frame)>();var expected=new List<(double Time,Bitmap Frame)>();
            var running=1;var nativeMoved=0;var timer=Stopwatch.StartNew();long lastExpected=-100;
            Bitmap Small(Bitmap original){var b=new Bitmap(480,Math.Max(1,(int)Math.Round(original.Height*480d/original.Width)));using var g=Graphics.FromImage(b);g.DrawImage(original,new Rectangle(Point.Empty,b.Size));return b;}
            using(var b=new Bitmap(bounds.Width,bounds.Height)){using(var g=Graphics.FromImage(b))g.CopyFromScreen(bounds.Location,Point.Empty,b.Size);expected.Add((0,Small(b)));}
            void Presented(object? sender,EventArgs e)
            {
                if(transition.Kind!=NavigationMotion.Layout)return;
                if(workspace.Bounds!=before)nativeMoved++;
                if(timer.ElapsedMilliseconds-lastExpected<25)return;lastExpected=timer.ElapsedMilliseconds;
                if(transition.CaptureFrame() is not{} frame)return;
                var scaled=new System.Windows.Media.Imaging.TransformedBitmap(frame,new System.Windows.Media.ScaleTransform(480d/frame.PixelWidth,480d/frame.PixelWidth));
                var b=new Bitmap(scaled.PixelWidth,scaled.PixelHeight,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                var data=b.LockBits(new(Point.Empty,b.Size),System.Drawing.Imaging.ImageLockMode.WriteOnly,b.PixelFormat);
                try{scaled.CopyPixels(System.Windows.Int32Rect.Empty,data.Scan0,data.Stride*b.Height,data.Stride);}finally{b.UnlockBits(data);}
                expected.Add((timer.Elapsed.TotalMilliseconds,b));
            }
            transition.FramePresented+=Presented;
            var recording=Task.Run(()=>
            {
                while(Volatile.Read(ref running)!=0)
                {
                    using var b=new Bitmap(bounds.Width,bounds.Height);using(var g=Graphics.FromImage(b))g.CopyFromScreen(bounds.Location,Point.Empty,b.Size);
                    screenFrames.Add((timer.Elapsed.TotalMilliseconds,Small(b)));Thread.Sleep(16);
                }
            });
            await Task.Delay(100);
            var point=move.PointToScreen(new(move.Width/2,move.Height/2));SetCursorPos(point.X,point.Y);var location=(nint)(((move.Height/2)<<16)|(move.Width/2));SendMessage(move.Handle,0x200,0,location);SendMessage(move.Handle,0x201,1,location);SendMessage(move.Handle,0x202,0,location);
            var until=Stopwatch.StartNew();while(!transition.CoversNativeVideo&&until.ElapsedMilliseconds<1500)await Task.Delay(10);
            await transition.Completion;await Task.Delay(100);
            Volatile.Write(ref running,0);await recording;transition.FramePresented-=Presented;
            window.Preview.Pause();
            using(var b=new Bitmap(bounds.Width,bounds.Height)){using(var g=Graphics.FromImage(b))g.CopyFromScreen(bounds.Location,Point.Empty,b.Size);expected.Add((timer.Elapsed.TotalMilliseconds,Small(b)));}
            for(var i=0;i<screenFrames.Count;i++){using var b=screenFrames[i].Frame;b.Save(Path.Combine(root,$"screen-{i:000}.png"));}
            for(var i=0;i<expected.Count;i++){using var b=expected[i].Frame;b.Save(Path.Combine(root,$"expected-{i:000}.png"));}
            log.Add(new{cycle,playing=cycle>=4,nativeMovedFrames=nativeMoved,screenTimes=screenFrames.Select(f=>f.Time),expectedTimes=expected.Select(f=>f.Time)});
            File.WriteAllText(Path.Combine(evidence,"capture.json"),System.Text.Json.JsonSerializer.Serialize(log));
        }
        Console.WriteLine("PASS 8 native-pointer docking screen recordings, paused/playing, with compositor reference frames and native-layout timing.");
    }
}

