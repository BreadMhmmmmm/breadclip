using System.Diagnostics;

namespace InstantReplay.Tray;

internal readonly record struct SplashFrameSample(double Time,double Interval,bool Revealing);

internal sealed record LaunchRevealRegions(Rectangle TitleBar, Rectangle Sidebar, Rectangle ReplayControls, Rectangle SavedClips, Rectangle Widgets, Rectangle StatusBar, RectangleF BrandClipTarget = default);

internal sealed record PreparedLaunch(Rectangle Bounds,Rectangle Source,nint Owner,TransitionSurface? Image,LaunchRevealRegions? Regions=null);

// Owns only the splash UI. Capture, settings and the application retain their existing UI/thread ownership.
internal sealed class SplashPresentation
{
    private readonly SynchronizationContext _application;
    private readonly Func<Task> _reveal;
    private readonly TaskCompletionSource<PreparedLaunch> _prepared=new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _shown=new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile bool _cancelled;
    private volatile TaskCompletionSource? _revealReady;
    internal long RevealedAt { get; private set; }
    private readonly List<SplashFrameSample> _samples=[];
    internal IReadOnlyList<SplashFrameSample> Samples=>_samples;
    internal long FirstFrameAt { get; private set; }
    internal LaunchSplash? Window { get; private set; }
    private readonly TaskCompletionSource _completion=new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal Task Completion=>_completion.Task;
    internal event Action<Exception>? Failed;
    internal SplashPresentation(Rectangle intro,AppearancePreferences preferences,Action reveal)
    {
        _application=SynchronizationContext.Current??new WindowsFormsSynchronizationContext();
        _reveal=()=>
        {
            if(_cancelled)return Task.CompletedTask;
            var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _revealReady=ready;
            if(_cancelled){ready.TrySetResult();return ready.Task;}
            _application.Post(_=>
            {
                try{if(!_cancelled){reveal();RevealedAt=Stopwatch.GetTimestamp();}ready.TrySetResult();}
                catch(Exception error){ready.TrySetException(error);}
            },null);
            return ready.Task;
        };
        var thread=new Thread(()=>Run(intro,preferences)){IsBackground=true,Name="Bread Clip splash"};
        thread.SetApartmentState(ApartmentState.STA);thread.Start();
        try{_shown.Task.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();}
        catch{Cancel();throw;}
    }
    private void Run(Rectangle intro,AppearancePreferences preferences)
    {
        try
        {
            using var splash=new LaunchSplash(prepared:_prepared.Task,handoff:_reveal,initialBounds:intro,preferences:preferences);
            Window=splash;
            long previous=0;
            splash.FramePresented+=()=>
            {
                var now=Stopwatch.GetTimestamp();
                if(FirstFrameAt==0)FirstFrameAt=now;
                _shown.TrySetResult();
                if(splash.Elapsed<=0)return;
                if(previous!=0&&_samples.Count<8192)_samples.Add(new(splash.Elapsed,Stopwatch.GetElapsedTime(previous,now).TotalMilliseconds,splash.Growing));
                previous=now;
            };
            splash.Failed+=error=>
            {
                _shown.TrySetException(error);
                _application.Post(_=>Failed?.Invoke(error),null);
            };
            if(_cancelled)return;
            Application.Run(splash);
        }
        catch(Exception error)
        {
            _shown.TrySetException(error);
            _application.Post(_=>Failed?.Invoke(error),null);
        }
        finally
        {
            _shown.TrySetResult();
            _completion.TrySetResult();
        }
    }
    internal void Supply(PreparedLaunch frame)
    {
        if(_cancelled||Completion.IsCompleted||!_prepared.TrySetResult(frame))frame.Image?.Dispose();
    }
    internal void Fail(Exception error)=>_prepared.TrySetException(error);
    internal void Cancel()
    {
        _cancelled=true;_revealReady?.TrySetResult();_prepared.TrySetCanceled();Window?.CompleteImmediately();
    }
}
