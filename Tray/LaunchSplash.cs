using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

// Fixed native-size surface. The rounded reveal clips a 1:1 UI image; it never rescales the UI.
internal sealed class LaunchSplash : Form
{
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(nint window,uint affinity);
    private readonly Action? _ready;
    private readonly Task<PreparedLaunch>? _preparedFrame;
    private readonly Func<Task>? _handoff;
    private readonly Form? _target;
    private readonly Task _startup;
    private readonly SplashAudio _audio;
    private readonly Stopwatch _clock=new();
    private RectangleF _intro;
    private Rectangle _appSource;
    private Point _canvasLocation;
    private UiFrameClock? _frames;
    private TransitionSurface? _surface,_app;
    private Bitmap? _frostedBackdrop;
    private LaunchRevealRegions? _regions;
    private Graphics? _graphics;
    private double _growth, _transitionTime;
    private double? _revealAt;
    private bool _completed,_prepared,_closing;
    private volatile bool _skipRequested,_abortRequested;
    internal const int IntroMilliseconds=2750,GrowthMilliseconds=750;
    internal static double ExpansionProgress(double t)=>SplashTimeline.Expansion(t);
    internal event Action? FramePresented;
    internal event Action<Exception>? Failed;
    internal SplashStage Stage { get; private set; } = SplashStage.Preloading;
    internal Rectangle CanvasBounds=>new(0,0,_surface?.Width??Width,_surface?.Height??Height);
    internal RectangleF VisibleBox=>Mix(_intro,CanvasBounds,_growth);
    internal RectangleF AppBox=>VisibleBox;
    internal bool Growing=>_revealAt is not null&&_transitionTime<SplashTimeline.RevealDuration;
    internal bool Prepared=>_prepared;
    internal double Elapsed=>_clock.Elapsed.TotalSeconds;
    internal int AudioCueCount=>_audio.CueCount;
    internal bool AudioOutputOpened=>_audio.OutputOpened;
    private static RectangleF Mix(RectangleF a,RectangleF b,double t)=>new(
        (float)(a.X+(b.X-a.X)*t),(float)(a.Y+(b.Y-a.Y)*t),
        (float)(a.Width+(b.Width-a.Width)*t),(float)(a.Height+(b.Height-a.Height)*t));
    internal LaunchSplash(Action? ready=null,Form? target=null,Task? startup=null,AppearancePreferences? preferences=null,Task<PreparedLaunch>? prepared=null,Func<Task>? handoff=null,Rectangle? initialBounds=null)
    {
        _ready=ready;_target=target;_startup=startup??Task.CompletedTask;_preparedFrame=prepared;_handoff=handoff;
        _audio=new(preferences??new AppearancePreferences());
        Name="LaunchSplash";Text="Welcome to Bread Clip";
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=target?.TopMost??false;
        AutoScaleMode=AutoScaleMode.None;BackColor=WindowTheme.Background;KeyPreview=true;
        AccessibleRole=AccessibleRole.Dialog;AccessibleName="Welcome to Bread Clip. Click or press Escape to skip.";
        if(target is not null)
        {
            StartPosition=FormStartPosition.Manual;Bounds=TransitionSurface.VisibleWindowBounds(target);
            _appSource=new(Left-target.Left,Top-target.Top,Width,Height);
            var scale=Math.Max(1,Math.Floor(Math.Min(target.DeviceDpi/96d,Math.Min((Width-32)/800d,(Height-32)/540d))));
            // Generous intro canvas so the 640x440 pixel toaster breathes comfortably.
            var size=new SizeF(800f*(float)scale,540f*(float)scale);
            _intro=new((Width-size.Width)/2,(Height-size.Height)/2,size.Width,size.Height);
        }
        else if(initialBounds is{} initial)
        {
            StartPosition=FormStartPosition.Manual;Bounds=initial;_intro=ClientRectangle;
        }
        else{StartPosition=FormStartPosition.CenterScreen;ClientSize=LaunchArtwork.Size;_intro=ClientRectangle;}
        _canvasLocation=Location;
        MouseDown+=(_,_)=>CompleteImmediately();
        KeyDown+=(_,e)=>{if(e.KeyCode is Keys.Enter or Keys.Escape or Keys.Space){e.Handled=e.SuppressKeyPress=true;CompleteImmediately();}};
    }
    protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x00080000;return p;}}
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);SetWindowDisplayAffinity(Handle,0x11);}
    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _canvasLocation=Location;
        try
        {
            // Decode the complete atlas before the animation clock starts.
            await Task.Run(LaunchArtwork.Preload);
            if(IsDisposed||_completed||_abortRequested){Abort();return;}
            _frostedBackdrop = CaptureFrostedBackdrop(new Rectangle(_canvasLocation, Size));
            _surface=new(Width,Height,premultipliedAlpha:true);_graphics=Graphics.FromImage(_surface.Image);
            Present();
            if(_preparedFrame is not null)
            {
                await Task.WhenAny(_audio.Ready,Task.Delay(300));
                if(IsDisposed||_completed)return;
                Stage=SplashStage.SplashIntroduction;
                _clock.Start();_frames=UiFrameClock.Current;_frames.Subscribe(Frame,interactive:true,highRefresh:true);
                var prepared=await _preparedFrame;
                if(IsDisposed||_completed){prepared.Image?.Dispose();return;}
                Adopt(prepared);
                _prepared=true;if(_skipRequested)Finish();return;
            }
            await Task.WhenAny(Task.WhenAll(_audio.Ready,_startup),Task.Delay(350));
            if(IsDisposed||_completed)return;
            if(_startup.IsCompleted)
            {
                await _startup;
                CaptureTargetSnapshot();
                _prepared=true;
            }
            Stage=SplashStage.SplashIntroduction;
            _clock.Start();_frames=UiFrameClock.Current;_frames.Subscribe(Frame,interactive:true,highRefresh:true);
            if(_prepared){if(_skipRequested)Finish();return;}
            await _startup;
            if(IsDisposed||_completed)return;
            // One native snapshot outside the timed frame callback, before reveal.
            CaptureTargetSnapshot();
            _prepared=true;
            if(_skipRequested)Finish();
        }
        catch(OperationCanceledException){Abort();}
        catch(Exception error) when(error is System.ComponentModel.Win32Exception or ExternalException or ArgumentException or IOException or InvalidOperationException or TypeInitializationException)
        {Failed?.Invoke(error);_prepared=true;Finish();}
    }
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")]
    private static extern nint SetOwner(nint window,int index,nint owner);
    private void CaptureTargetSnapshot()
    {
        if(_target is not { IsDisposed: false }) return;
        _app = UiTransition.Snapshot(_target, includeWindowFrame: true);
        _app?.MakeOpaqueAlpha();
        if (_target is RecorderWindow rw)
            _regions = rw.CaptureLaunchRevealRegions(TransitionSurface.VisibleWindowBounds(rw));
    }

    private static Bitmap? CaptureFrostedBackdrop(Rectangle screenBounds)
    {
        if (screenBounds.Width < 2 || screenBounds.Height < 2) return null;
        try
        {
            // Capture the desktop colors behind the splash once, then heavily downsample & bicubic-upsample
            // to create a creamy Apple frosted-glass backdrop (ambient colors visible, details unreadable, ~0 ms/frame).
            using var raw = new Bitmap(screenBounds.Width, screenBounds.Height, PixelFormat.Format32bppRgb);
            using (var rg = Graphics.FromImage(raw))
                rg.CopyFromScreen(screenBounds.Location, Point.Empty, screenBounds.Size, CopyPixelOperation.SourceCopy);

            var tinyW = Math.Max(8, screenBounds.Width / 28);
            var tinyH = Math.Max(6, screenBounds.Height / 28);
            using var pass1 = new Bitmap(tinyW, tinyH, PixelFormat.Format32bppRgb);
            using (var g1 = Graphics.FromImage(pass1))
            {
                g1.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g1.SmoothingMode = SmoothingMode.HighQuality;
                g1.DrawImage(raw, new Rectangle(0, 0, tinyW, tinyH));
            }
            var midW = Math.Max(16, screenBounds.Width / 12);
            var midH = Math.Max(12, screenBounds.Height / 12);
            using var pass2 = new Bitmap(midW, midH, PixelFormat.Format32bppRgb);
            using (var g2 = Graphics.FromImage(pass2))
            {
                g2.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g2.DrawImage(pass1, new Rectangle(0, 0, midW, midH));
            }
            var frosted = new Bitmap(screenBounds.Width, screenBounds.Height, PixelFormat.Format32bppPArgb);
            using (var gf = Graphics.FromImage(frosted))
            {
                gf.InterpolationMode = InterpolationMode.HighQualityBicubic;
                gf.DrawImage(pass2, new Rectangle(0, 0, screenBounds.Width, screenBounds.Height));
                // Translucent theme-aware frosted veil so ambient colors shine through softly while keeping toaster crisp.
                var veil = Color.FromArgb(WindowTheme.Light ? 155 : 172, WindowTheme.Background);
                using var tint = new SolidBrush(veil);
                gf.FillRectangle(tint, 0, 0, screenBounds.Width, screenBounds.Height);
            }
            return frosted;
        }
        catch { return null; }
    }

    private void Adopt(PreparedLaunch frame)
    {
        var introOnScreen=new RectangleF(Left+_intro.Left,Top+_intro.Top,_intro.Width,_intro.Height);
        _intro=new(introOnScreen.X-frame.Bounds.X,introOnScreen.Y-frame.Bounds.Y,introOnScreen.Width,introOnScreen.Height);
        _appSource=frame.Source;_app=frame.Image;_app?.MakeOpaqueAlpha();_regions=frame.Regions;
        _canvasLocation=frame.Bounds.Location;
        var oldFrosted = _frostedBackdrop;
        _frostedBackdrop = CaptureFrostedBackdrop(frame.Bounds);
        oldFrosted?.Dispose();
        var oldGraphics=_graphics;var oldSurface=_surface;
        _surface=new(frame.Bounds.Width,frame.Bounds.Height,premultipliedAlpha:true);
        _graphics=Graphics.FromImage(_surface.Image);
        // UpdateLayeredWindow changes position and size atomically. The visible
        // intro remains at the same absolute coordinates during this canvas swap.
        Draw(_graphics);_graphics.Flush(FlushIntention.Sync);
        _surface.PresentLayered(Handle,frame.Bounds.Location);
        if(frame.Owner!=0)SetOwner(Handle,-8,frame.Owner);
        oldGraphics?.Dispose();oldSurface?.Dispose();
    }
    internal void Abort()
    {
        _abortRequested=true;
        if(IsDisposed||!IsHandleCreated)return;
        if(InvokeRequired){try{BeginInvoke(Abort);}catch(InvalidOperationException){ }return;}
        if(_closing)return;
        _completed=true;_frames?.Unsubscribe(Frame);_frames=null;_audio.Dispose();_closing=true;Close();
    }

    private void Frame()
    {
        if(IsDisposed||_completed)return;
        try
        {
            var elapsed=_clock.Elapsed.TotalSeconds;
            if(!UiMotion.Enabled){CompleteImmediately();return;}
            _audio.Advance(elapsed);
            if(SplashTimeline.Phase(elapsed)==SplashPhase.Reveal)
            {
                if(!_prepared)
                {
                    // Stage: LayoutReadiness — hold opaque splash until preloaded layout is ready.
                    Stage=SplashStage.LayoutReadiness;
                    Present();
                    return;
                }
                if(_app is null){Finish();return;}
                if(_revealAt is null){_revealAt=elapsed;_audio.Trigger(SplashCue.Reveal);}
                _transitionTime=Math.Max(0,elapsed-_revealAt.Value);
                _growth=ExpansionProgress(Math.Min(1,_transitionTime/SplashTimeline.ExpansionDuration));
                Stage=_transitionTime<SplashTimeline.RevealStart?SplashStage.WindowExpansion:SplashStage.ProgressiveReveal;
                if(_transitionTime>=SplashTimeline.RevealDuration)
                {
                    _growth=1;_transitionTime=SplashTimeline.RevealDuration;Stage=SplashStage.ApplicationReady;
                    Present();Finish();return;
                }
            }
            Present();
        }
        catch(Exception error) when(error is System.ComponentModel.Win32Exception or ExternalException or ArgumentException)
        {Failed?.Invoke(error);_prepared=true;Finish();}
    }
    private void Present()
    {
        if(_surface is null||_graphics is null)return;
        Draw(_graphics);_graphics.Flush(FlushIntention.Sync);_surface.PresentLayered(Handle,_canvasLocation);FramePresented?.Invoke();
    }
    internal Bitmap CopyPresentedFrame() => (Bitmap)_surface!.Image.Clone();
    internal Bitmap RenderFrame()
    {var image=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb);using var g=Graphics.FromImage(image);Draw(g);return image;}
    private void DrawRegion(Graphics g, Rectangle region, double startSec, double durationSec, float glidePx)
    {
        if (_app is null || region.Width <= 0 || region.Height <= 0) return;
        var local = (_transitionTime - startSec) / durationSec;
        if (local <= 0) return;
        var eased = (float)MotionTokens.PageGlideEase(Math.Min(1, local));
        var alpha = Math.Clamp(eased, 0f, 1f);
        var dy = (int)Math.Round(glidePx * (1f - eased));
        var srcX = _appSource.X + region.X;
        var srcY = _appSource.Y + region.Y;
        var clipState = g.Save();
        // Clip strictly to the region's final slot so no neighboring UI bleeds or overlaps.
        g.SetClip(region, CombineMode.Intersect);
        var dest = new Rectangle(region.X, region.Y + dy, region.Width, region.Height);
        var src = new Rectangle(srcX, srcY, region.Width, region.Height);
        _app.BlendPremultiplied(g, dest, src, alpha);
        g.Restore(clipState);
    }

    private void Draw(Graphics g)
    {
        g.ResetTransform();g.ResetClip();g.Clear(Color.Transparent);
        g.CompositingQuality=CompositingQuality.HighSpeed;
        var box=VisibleBox;var state=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;
        using var shape=WindowTheme.Round(box,(float)(24*(1-_growth)+8*_growth));g.SetClip(shape,CombineMode.Intersect);
        // Frosted-glass ambient backdrop during intro & expansion, smoothly settling to solid WindowTheme.Background
        // as the Progressive Reveal brings in the application UI (zero visual bleed, zero abrupt color jump).
        var canvasColor=WindowTheme.Background;
        if(_frostedBackdrop is not null && (_revealAt is null || _transitionTime < SplashTimeline.RevealDuration - 0.02))
        {
            g.DrawImageUnscaled(_frostedBackdrop, 0, 0);
            if(_revealAt is not null && _transitionTime >= SplashTimeline.RevealStart)
            {
                var settle = (float)MotionTokens.PageGlideEase(Math.Clamp((_transitionTime - SplashTimeline.RevealStart) / 0.24, 0, 1));
                using var settleFill = new SolidBrush(Color.FromArgb((int)Math.Round(255 * settle), canvasColor));
                g.FillRectangle(settleFill, box);
            }
        }
        else
        {
            using var fill=new SolidBrush(canvasColor);
            g.FillRectangle(fill,box);
        }

        // Stage 1 & 2: keep the 8-bit toaster artwork centered & crisp during intro, then fade
        // out cleanly while the frosted window expands and the preloaded UI glides in immediately.
        if(_revealAt is null)
        {
            LaunchArtwork.DrawContent(g,_intro,_clock.Elapsed.TotalSeconds);
        }

        // Stage 3 & 4: Progressive Reveal — preloaded UI glides vertically in DURING window expansion!
        if(_app is not null && _revealAt is not null && _transitionTime >= SplashTimeline.RevealStart)
        {
            var dpi=DeviceDpi/96f;
            g.InterpolationMode=InterpolationMode.NearestNeighbor;
            if(_transitionTime>=SplashTimeline.RevealDuration-0.001)
            {
                // Stage 5: Final settled 1:1 native frame before seamless handoff.
                g.DrawImageUnscaled(_app.Image,-_appSource.X,-_appSource.Y);
            }
            else if(_regions is {} r)
            {
                // 5 choreographed disjoint groups gliding in while the frosted window expands:
                // TitleBar -> Sidebar -> ReplayControls -> SavedClips -> Widgets & Status.
                DrawRegion(g, r.TitleBar,       SplashTimeline.RevealStart,         0.220, 12f * dpi);
                DrawRegion(g, r.Sidebar,        SplashTimeline.RevealStart + 0.055, 0.240, 14f * dpi);
                DrawRegion(g, r.ReplayControls, SplashTimeline.RevealStart + 0.115, 0.260, 16f * dpi);
                DrawRegion(g, r.SavedClips,     SplashTimeline.RevealStart + 0.175, 0.280, 18f * dpi);
                DrawRegion(g, r.Widgets,        SplashTimeline.RevealStart + 0.235, 0.300, 18f * dpi);
                DrawRegion(g, r.StatusBar,      SplashTimeline.RevealStart + 0.235, 0.240, 10f * dpi);
            }
            else
            {
                // Fallback when previewed without a RecorderWindow layout.
                DrawRegion(g, CanvasBounds, SplashTimeline.RevealStart, 0.300, 14f * dpi);
            }
        }
        g.Restore(state);
        if (_revealAt is null || _transitionTime < SplashTimeline.RevealStart + 0.12)
        {
            using var rim = new Pen(Color.FromArgb(WindowTheme.Light ? 52 : 36, Color.White), 1.1f);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.DrawPath(rim, shape);
        }
    }
    internal void CompleteImmediately()
    {
        _skipRequested=true;
        if(_completed||!IsHandleCreated)return;
        if(InvokeRequired){try{BeginInvoke(CompleteImmediately);}catch(InvalidOperationException){ }return;}
        _audio.Dispose();
        if(_prepared)Finish();
    }
    private async void Finish()
    {
        if(_completed)return;_completed=true;_frames?.Unsubscribe(Frame);_frames=null;_audio.Dispose();
        try{if(_handoff is not null)await _handoff();else{_ready?.Invoke();_target?.Update();_ = DwmFlush();}}
        catch(Exception error){Failed?.Invoke(error);}
        finally{if(!_closing){_closing=true;Close();}}
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if(!_completed&&!_abortRequested&&e.CloseReason!=CloseReason.WindowsShutDown)
        {
            e.Cancel=true;CompleteImmediately();return;
        }
        _closing=true;base.OnFormClosing(e);
    }
    protected override void OnPaintBackground(PaintEventArgs e){ }
    protected override void OnPaint(PaintEventArgs e){if(_surface is not null)Draw(e.Graphics);}
    protected override void Dispose(bool disposing)
    {
        if(disposing){_frames?.Unsubscribe(Frame);_frames=null;_clock.Stop();_audio.Dispose();_frostedBackdrop?.Dispose();_frostedBackdrop=null;_graphics?.Dispose();_surface?.Dispose();_app?.Dispose();}
        base.Dispose(disposing);
    }
}
