using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

internal sealed partial class TrayApplicationContext
{
    private LaunchSplash? _launchSplash;
    private SplashPresentation? _splashPresentation;
    private TaskCompletionSource? _launchPresentation;
    internal Task LaunchPresentation=>_launchPresentation?.Task??Task.CompletedTask;
    internal bool StartupReady => _startupReady.Task.IsCompleted;
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    internal void ShowOnboardingTour()
    {
        ShowWindow();
        if (_window is not { } window) return;
        window.BeginInvoke(async () =>
        {
            await _startupReady.Task;
            if (_exiting || window.IsDisposed || !window.Visible) return;
            window.ReloadSettings();
            await window.StartOnboardingTourAsync(required: true);
        });
    }

    internal void ShowLaunchWindow()
    {
        if(_splashPresentation is not null&&!LaunchPresentation.IsCompleted)return;
        if(Appearance.LaunchAnimation==LaunchAnimation.None||!UiMotion.Enabled){ShowWindow();return;}
        _launchPresentation=new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var host=new SplashPresentation(RecorderWindow.LaunchIntroBounds(AppDirectory,_window),Appearance,()=>
            {
                if(!_exiting&&_window is{IsDisposed:false})
                {
                    _window.Opacity=1;_window.Reveal();_window.Update();UpdateMenuState();_ = DwmFlush();
                }
            });
            _splashPresentation=host;_launchSplash=host.Window;
            host.Failed+=error=>ReportUiError("launch_animation_failed",error);
            _=CompleteLaunchPresentationAsync(host);
            _window??=new RecorderWindow(this);_window.Opacity=0;
            _window.WindowState=FormWindowState.Maximized;
            _window.Show();_window.ReloadSettings();
            if (_window.IsHandleCreated)
                _window.BeginInvoke(() => StartOnIdle(null, EventArgs.Empty));
            _=PrepareLaunchFrameAsync(host);
        }
        catch(Exception error)
        {
            _splashPresentation?.Cancel();_splashPresentation=null;_launchSplash=null;
            _launchPresentation.TrySetResult();ReportUiError("launch_presentation_failed",error);ShowWindow();
        }
    }
    private async Task PrepareLaunchFrameAsync(SplashPresentation host)
    {
        try
        {
            await _window!.PrepareLaunchAsync();
            await _startupReady.Task;
            await _window.WarmBeforeSplashRevealAsync();
            await Task.Yield();
            if(_exiting||_window.IsDisposed){host.Cancel();return;}
            var bounds=TransitionSurface.VisibleWindowBounds(_window);
            var frame=UiTransition.Snapshot(_window,includeWindowFrame:true);
            var regions=_window.CaptureLaunchRevealRegions(bounds);
            host.Supply(new(bounds,new(bounds.Left-_window.Left,bounds.Top-_window.Top,bounds.Width,bounds.Height),_window.Handle,frame,regions));
        }
        catch(Exception error){host.Fail(error);}
    }
    private async Task CompleteLaunchPresentationAsync(SplashPresentation host)
    {
        await host.Completion;
        if(!ReferenceEquals(host,_splashPresentation))return;
        _splashPresentation=null;_launchSplash=null;
        if(!_exiting&&_window is{IsDisposed:false}){_window.Opacity=1;_window.ScheduleEditorPrewarm();}
        _launchPresentation?.TrySetResult();
    }
}
