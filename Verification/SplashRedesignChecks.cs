using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Threading.Channels;
using InstantReplay.Tray;

internal static class SplashRedesignChecks
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint window, out NativeBounds bounds);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct NativeBounds { public int Left, Top, Right, Bottom; }
    private const BindingFlags Fields=BindingFlags.Instance|BindingFlags.NonPublic;
    private static void Check(bool value,string message){if(!value)throw new InvalidDataException(message);}
    private static object Metrics(List<double> values)
    {
        var sorted=values.Order().ToArray();
        return new{frames=sorted.Length,median=sorted.Length==0?0:sorted[sorted.Length/2],p95=sorted.Length==0?0:sorted[(int)((sorted.Length-1)*.95)],max=sorted.DefaultIfEmpty().Max(),over33=sorted.Count(value=>value>33.4)};
    }
    private static async Task Profile(TrayApplicationContext context,RecorderWindow window,string evidence,string name,Size size,bool sound)
    {
        window.Size=size;
        context.SetAppearance(context.Appearance with{LaunchAnimation=LaunchAnimation.ToastRise,SaveSound=sound});
        var bounds=window.Bounds;var clock=Stopwatch.StartNew();
        var visibleBounds=TransitionSurface.VisibleWindowBounds(window);
        context.ShowLaunchWindow();
        var splash=(LaunchSplash)typeof(TrayApplicationContext).GetField("_launchSplash",Fields)!.GetValue(context)!;
        var completion=context.LaunchPresentation;
        context.ShowLaunchWindow();
        Check(ReferenceEquals(completion,context.LaunchPresentation),"Repeated launch request restarted the splash.");
        var intervals=new List<double>();var reveal=new List<double>();var stalls=new List<object>();
        double? last=null;var previousWidth=0f;
        splash.FramePresented+=()=>
        {
            if(splash.Elapsed<=0)return;
            var now=clock.Elapsed.TotalMilliseconds;
            if(last is{} previous)
            {
                var interval=now-previous;intervals.Add(interval);if(splash.Growing)reveal.Add(interval);
                if(interval>16.7)stalls.Add(new{time=splash.Elapsed,interval});
            }
            last=now;
            Check(splash.VisibleBox.Width>=previousWidth,"Splash surface shrank during expansion.");previousWidth=splash.VisibleBox.Width;
            Check(window.Bounds==bounds,"Launch moved or resized the main window.");
            if(splash.Prepared)
            {
                Check(GetWindowRect(splash.Handle,out var actual),"Cannot read native splash geometry.");
                Check(Rectangle.FromLTRB(actual.Left,actual.Top,actual.Right,actual.Bottom)==visibleBounds,
                    "Expanded splash left its prepared screen bounds.");
            }
        };
        await completion.WaitAsync(TimeSpan.FromSeconds(15));
        Check(window.Opacity==1&&window.Bounds==bounds,"Native app handoff did not restore its saved geometry.");
        if(sound&&splash.AudioOutputOpened)Check(splash.AudioCueCount==7,"Sound cues were duplicated or missed.");
        Check(sound||splash.AudioCueCount==0,"Muted startup played sound cues.");
        Check(reveal.Count>20,"Reveal did not present enough frames.");
        File.WriteAllText(Path.Combine(evidence,name+".json"),JsonSerializer.Serialize(new{elapsed=clock.Elapsed.TotalMilliseconds,all=Metrics(intervals),reveal=Metrics(reveal),stalls,sound,cues=splash.AudioCueCount,output=splash.AudioOutputOpened},new JsonSerializerOptions{WriteIndented=true}));
        Check(reveal.Order().ElementAt((int)((reveal.Count-1)*.95))<20,"Reveal pacing missed the 60 Hz budget materially.");
    }
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        PixelWelcomeChecks.PetArtwork();PixelWelcomeChecks.Timing();
        var context=(TrayApplicationContext)typeof(RecorderWindow).GetField("_context",Fields)!.GetValue(window)!;
        var original=context.Appearance;
        try
        {
            window.StartPosition=FormStartPosition.Manual;
            window.Location=new(190,110);
            await Profile(context,window,evidence,"normal",new(1060,940),true);
            await Profile(context,window,evidence,"muted-wide",new(1500,950),false);
            window.WindowState=FormWindowState.Maximized;
            await Profile(context,window,evidence,"maximized",new(1500,950),false);
            window.WindowState=FormWindowState.Normal;
            window.Size=new(1060,940);window.Opacity=0;
            var gate=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var calls=0;
            using(var pending=new LaunchSplash(()=>{calls++;window.Opacity=1;},window,gate.Task,original with{SaveSound=false}))
            {
                pending.FormClosed+=(_,_)=>done.TrySetResult();pending.Show(window);
                await Task.Delay(3650);
                Check(pending.Elapsed>3&&!pending.Prepared&&!pending.Growing,"Delayed startup froze or revealed before readiness.");
                pending.CompleteImmediately();pending.CompleteImmediately();
                await Task.Delay(80);Check(calls==0,"Skip bypassed required startup work.");
                gate.SetResult();await done.Task.WaitAsync(TimeSpan.FromSeconds(3));
                Check(calls==1,"Skip completed more than once.");
            }
            window.Opacity=0;
            var skipped=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using(var immediate=new LaunchSplash(()=>window.Opacity=1,window,preferences:original with{SaveSound=false}))
            {
                immediate.FormClosed+=(_,_)=>skipped.TrySetResult();immediate.Show(window);immediate.CompleteImmediately();
                await skipped.Task.WaitAsync(TimeSpan.FromSeconds(3));
            }
            var art=Path.Combine(evidence,"art");Directory.CreateDirectory(art);
            for(var frame=0;frame<=165;frame++)
            {
                using var image=new Bitmap(640,440);using(var g=Graphics.FromImage(image))LaunchArtwork.Draw(g,new(0,0,640,440),frame/60d);
                image.Save(Path.Combine(art,$"{frame:0000}.png"));
            }
            foreach(var scale in new[]{1,2})
            {
                using var image=new Bitmap(640*scale,440*scale);using(var g=Graphics.FromImage(image))LaunchArtwork.Draw(g,new(0,0,image.Width,image.Height),1.85);
                image.Save(Path.Combine(evidence,$"pixel-grid-{scale}x.png"));
            }
            context.SetAppearance(original with{LaunchAnimation=LaunchAnimation.ToastRise,SaveSound=false});
            context.ShowLaunchWindow();
            var cancelled=(SplashPresentation)typeof(TrayApplicationContext).GetField("_splashPresentation",Fields)!.GetValue(context)!;
            cancelled.Cancel();
            await context.LaunchPresentation.WaitAsync(TimeSpan.FromSeconds(5));
            Check(cancelled.Window!.IsDisposed,"Closing during preparation leaked the splash UI thread.");
            context.SetAppearance(original with{LaunchAnimation=LaunchAnimation.None});
            context.ShowLaunchWindow();
            Check(context.LaunchPresentation.IsCompleted,"Disabled launch animation started another presentation.");
            await Capture(window,evidence,original);
            File.WriteAllText(Path.Combine(evidence,"checks.txt"),"PASS source identity, authored contact frames, cue/contact timing, controlled overshoot, monotonic reveal, mute, duplicate launch suppression, saved geometry, delayed readiness, safe skip/idempotence, integer art scaling and native capture. Pacing files report measured intervals.");
        }
        finally{context.SetAppearance(original);window.Opacity=1;}
    }
    internal static Task ColdAsync(string source,string evidence)
    {
        Directory.CreateDirectory(evidence);
        var work = Screen.AllScreens.OrderByDescending(screen => screen.WorkingArea.Width).First().WorkingArea;
        File.WriteAllText(Path.Combine(evidence, "window.json"), JsonSerializer.Serialize(new
        { Bounds = new Rectangle(work.Left + 100, work.Top + 80, 1200, 900), Maximized = true, Opened = Array.Empty<string>() }));
        var clips=Path.Combine(evidence,"Clips");Directory.CreateDirectory(clips);
        foreach(var file in Directory.EnumerateFiles(source,"*.mp4").Take(8))File.Copy(file,Path.Combine(clips,Path.GetFileName(file)));
        var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>
        {
            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);Application.EnableVisualStyles();
                Trace.Listeners.Add(new TextWriterTraceListener(Path.Combine(evidence,"construction.txt")));Trace.AutoFlush=true;
                var clock=Stopwatch.StartNew();var began=Stopwatch.GetTimestamp();
                using var context=new TrayApplicationContext(Path.GetFullPath(evidence),enableEdgeTab:false,startRecording:false);
                var application=SynchronizationContext.Current??new WindowsFormsSynchronizationContext();
                context.ShowLaunchWindow();
                var host=(SplashPresentation)typeof(TrayApplicationContext).GetField("_splashPresentation",Fields)!.GetValue(context)!;
                var splash=host.Window!;
                host.Failed += error =>
                {
                    File.WriteAllText(Path.Combine(evidence, "failure.txt"), error.ToString());
                    done.TrySetException(error);
                    _ = context.ExitAsync();
                };
                var intervals=new List<double>();var reveal=new List<double>();var stalls=new List<object>();
                double? last=null;double firstPixel=0;
                string? geometryError=null;
                splash.FramePresented+=()=>
                {
                    if (splash.Prepared)
                    {
                        var prepared = (Task<PreparedLaunch>)typeof(LaunchSplash).GetField("_preparedFrame", Fields)!.GetValue(splash)!;
                        if (!GetWindowRect(splash.Handle, out var actual)) geometryError = "Cannot read cold splash bounds.";
                        else if (Rectangle.FromLTRB(actual.Left, actual.Top, actual.Right, actual.Bottom) != prepared.Result.Bounds)
                            geometryError = $"Cold splash moved away from its destination. Expected {prepared.Result.Bounds}, actual {Rectangle.FromLTRB(actual.Left, actual.Top, actual.Right, actual.Bottom)}.";
                    }
                    if(firstPixel==0)firstPixel=clock.Elapsed.TotalMilliseconds;
                    if(splash.Elapsed<=0)return;
                    var now=clock.Elapsed.TotalMilliseconds;
                    if(last is{} previous)
                    {
                        var delta=now-previous;intervals.Add(delta);if(splash.Growing)reveal.Add(delta);
                        if(delta>16.7)stalls.Add(new{time=splash.Elapsed,interval=delta});
                    }
                    last=now;
                };
                splash.FormClosed+=(_,_)=>application.Post(async _=>await context.ExitAsync(),null);
                Application.Run(context);
                Check(geometryError is null, geometryError ?? "");
                intervals=host.Samples.Select(sample=>sample.Interval).ToList();
                reveal=host.Samples.Where(sample=>sample.Revealing).Select(sample=>sample.Interval).ToList();
                firstPixel=Stopwatch.GetElapsedTime(began,host.FirstFrameAt).TotalMilliseconds;
                File.WriteAllText(Path.Combine(evidence,"cold.json"),JsonSerializer.Serialize(new{elapsed=clock.Elapsed.TotalMilliseconds,firstPixel,mainVisible=Stopwatch.GetElapsedTime(began,host.RevealedAt).TotalMilliseconds,all=Metrics(intervals),reveal=Metrics(reveal),stalls=host.Samples.Where(sample=>sample.Interval>16.7)},new JsonSerializerOptions{WriteIndented=true}));
                done.TrySetResult();
            }
            catch(Exception error){done.TrySetException(error);}
        }){IsBackground=true};
        thread.SetApartmentState(ApartmentState.STA);thread.Start();return done.Task.WaitAsync(TimeSpan.FromSeconds(45));
    }

    private static async Task Capture(RecorderWindow window,string evidence,AppearancePreferences original)
    {
        var folder=Path.Combine(evidence,"native-frames");Directory.CreateDirectory(folder);
        var queue=Channel.CreateBounded<(Bitmap Image,int Index)>(16);
        var workers=Enumerable.Range(0,3).Select(_=>Task.Run(async()=>
        {
            await foreach(var frame in queue.Reader.ReadAllAsync())using(frame.Image)frame.Image.Save(Path.Combine(folder,$"{frame.Index:0000}.png"));
        })).ToArray();
        var times=new List<double>();var last=-1d;
        window.Opacity=0;var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var splash=new LaunchSplash(()=>window.Opacity=1,window,preferences:original with{SaveSound=false});
        splash.FormClosed+=(_,_)=>done.TrySetResult();
        splash.FramePresented+=()=>
        {
            var time=splash.Elapsed;
            if(time-last<1/60d-.002&&time<3.50)return;
            var image=splash.CopyPresentedFrame();
            Check(image.GetPixel(image.Width/2,image.Height/2).A==255,"Desktop leaked through the centre of the splash surface.");
            if(splash.VisibleBox.Width==splash.CanvasBounds.Width)
            {
                var app=(TransitionSurface)typeof(LaunchSplash).GetField("_app",Fields)!.GetValue(splash)!;
                var source=(Rectangle)typeof(LaunchSplash).GetField("_appSource",Fields)!.GetValue(splash)!;
                foreach(var point in new[]{new Point(100,100),new Point(300,260),new Point(500,500)})
                    Check(image.GetPixel(point.X,point.Y)==app.Image.GetPixel(point.X+source.X,point.Y+source.Y),"Final application frame was scaled or faded at handoff.");
            }
            if(queue.Writer.TryWrite((image,times.Count))){times.Add(time);last=time;}else image.Dispose();
        };
        splash.Show(window);await done.Task.WaitAsync(TimeSpan.FromSeconds(10));
        queue.Writer.Complete();await Task.WhenAll(workers);
        File.WriteAllText(Path.Combine(evidence,"capture-times.json"),JsonSerializer.Serialize(times));
    }
}
