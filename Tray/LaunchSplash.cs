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
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint window, int index, nint value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);
    private const int GwlExStyle = -20;
    private const nint WsExLayered = 0x00080000;
    private const uint SwpNoMoveNoSizeNoZOrderNoActivateFrameChanged = 0x0037;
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
    private Bitmap? _rawDesktop, _frostedBackdrop, _gpuFrostedBackdrop, _wordmarkSprite, _clipSprite;
    private SplashGpuRenderer? _gpu;
    private bool _gpuActive, _gpuTransitioning;
    private LaunchRevealRegions? _regions;
    private Graphics? _graphics;
    private double _growth, _transitionTime;
    private double? _revealAt;
    private bool _completed,_prepared,_closing;
    private volatile bool _skipRequested,_abortRequested;
    internal const int IntroMilliseconds=1340,GrowthMilliseconds=600;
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
            (_rawDesktop, _frostedBackdrop, _gpuFrostedBackdrop) = CaptureFrostedBackdrop(new Rectangle(_canvasLocation, Size));
            _surface=new(Width,Height,premultipliedAlpha:true);_graphics=Graphics.FromImage(_surface.Image);
            Present();
            if(_preparedFrame is not null)
            {
                await Task.WhenAny(_audio.Ready,Task.Delay(300));
                if(IsDisposed||_completed)return;
                Stage=SplashStage.SplashIntroduction;
                _clock.Start();_frames=UiFrameClock.Current;_frames.Subscribe(Frame,interactive:true);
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
            _clock.Start();_frames=UiFrameClock.Current;_frames.Subscribe(Frame,interactive:true);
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

    private static (Bitmap? Raw, Bitmap? Frosted, Bitmap? GpuFrosted) CaptureFrostedBackdrop(Rectangle screenBounds)
    {
        if (screenBounds.Width < 2 || screenBounds.Height < 2) return (null, null, null);
        Bitmap? raw = null;
        Bitmap? gpuFrosted = null;
        try
        {
            // Capture the desktop colors behind the splash once, then heavily downsample & bicubic-upsample
            // to create a creamy Apple frosted-glass backdrop (ambient colors visible, details unreadable, ~0 ms/frame).
            raw = new Bitmap(screenBounds.Width, screenBounds.Height, PixelFormat.Format32bppRgb);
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
            var veil = Color.FromArgb(WindowTheme.Light ? 155 : 172, WindowTheme.Background);
            gpuFrosted = new Bitmap(midW, midH, PixelFormat.Format32bppPArgb);
            using (var g2 = Graphics.FromImage(gpuFrosted))
            {
                g2.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g2.DrawImage(pass1, new Rectangle(0, 0, midW, midH));
                using var tint = new SolidBrush(veil);
                g2.FillRectangle(tint, 0, 0, midW, midH);
            }
            var frosted = new Bitmap(screenBounds.Width, screenBounds.Height, PixelFormat.Format32bppPArgb);
            using (var gf = Graphics.FromImage(frosted))
            {
                gf.InterpolationMode = InterpolationMode.HighQualityBicubic;
                gf.DrawImage(gpuFrosted, new Rectangle(0, 0, screenBounds.Width, screenBounds.Height));
            }
            return (raw, frosted, gpuFrosted);
        }
        catch
        {
            gpuFrosted?.Dispose();
            raw?.Dispose();
            return (null, null, null);
        }
    }

    private void Adopt(PreparedLaunch frame)
    {
        var introOnScreen=new RectangleF(Left+_intro.Left,Top+_intro.Top,_intro.Width,_intro.Height);
        _intro=new(introOnScreen.X-frame.Bounds.X,introOnScreen.Y-frame.Bounds.Y,introOnScreen.Width,introOnScreen.Height);
        _appSource=frame.Source;_app=frame.Image;_app?.MakeOpaqueAlpha();_regions=frame.Regions;
        _canvasLocation=frame.Bounds.Location;
        var oldRaw = _rawDesktop;
        var oldFrosted = _frostedBackdrop;
        var oldGpuFrosted = _gpuFrostedBackdrop;
        (_rawDesktop, _frostedBackdrop, _gpuFrostedBackdrop) = CaptureFrostedBackdrop(frame.Bounds);
        oldRaw?.Dispose();
        oldFrosted?.Dispose();
        oldGpuFrosted?.Dispose();
        var oldWordmark = _wordmarkSprite;
        var oldClip = _clipSprite;
        _wordmarkSprite = LaunchArtwork.CreateWordmarkSprite(_intro);
        _clipSprite = LaunchArtwork.CreateClipSprite();
        oldWordmark?.Dispose();
        oldClip?.Dispose();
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
                    // Stage: LayoutReadiness — hold opaque splash until preloaded layout is ready
                    // without redrawing the identical 2560x1440 layered bitmap every clock tick.
                    var enteringWait = Stage != SplashStage.LayoutReadiness;
                    Stage = SplashStage.LayoutReadiness;
                    if (enteringWait) Present();
                    return;
                }
                if(_app is null){Finish();return;}
                if(_revealAt is null){TryEnterGpuReveal();_revealAt=_clock.Elapsed.TotalSeconds;}
                _transitionTime=Math.Max(0,_clock.Elapsed.TotalSeconds-_revealAt.Value);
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
    private void TryEnterGpuReveal()
    {
        if (_gpuActive || _app is null || !IsHandleCreated || Width < 400 || Height < 300) return;
        nint oldStyle = 0;
        var styleChanged = false;
        try
        {
            oldStyle = GetWindowLongPtr(Handle, GwlExStyle);
            if ((oldStyle & WsExLayered) != 0)
            {
                _gpuTransitioning = true;
                SetWindowLongPtr(Handle, GwlExStyle, oldStyle & ~WsExLayered);
                SetWindowPos(Handle, 0, 0, 0, 0, 0, SwpNoMoveNoSizeNoZOrderNoActivateFrameChanged);
                styleChanged = true;
            }
            _wordmarkSprite ??= LaunchArtwork.CreateWordmarkSprite(_intro);
            _clipSprite ??= LaunchArtwork.CreateClipSprite();
            _gpu = new SplashGpuRenderer(Handle, Width, Height, _rawDesktop, _gpuFrostedBackdrop ?? _frostedBackdrop, _app, _wordmarkSprite, _clipSprite);
            _gpuActive = true;
        }
        catch
        {
            _gpu?.Dispose();
            _gpu = null;
            _gpuActive = false;
            if (styleChanged && IsHandleCreated)
            {
                SetWindowLongPtr(Handle, GwlExStyle, oldStyle);
                SetWindowPos(Handle, 0, 0, 0, 0, 0, SwpNoMoveNoSizeNoZOrderNoActivateFrameChanged);
            }
        }
        finally
        {
            _gpuTransitioning = false;
        }
    }

    private void ExitGpuReveal()
    {
        if (!_gpuActive) return;
        _gpuActive = false;
        _gpu?.Dispose();
        _gpu = null;
        if (IsHandleCreated)
        {
            var style = GetWindowLongPtr(Handle, GwlExStyle);
            if ((style & WsExLayered) == 0)
            {
                SetWindowLongPtr(Handle, GwlExStyle, style | WsExLayered);
                SetWindowPos(Handle, 0, 0, 0, 0, 0, SwpNoMoveNoSizeNoZOrderNoActivateFrameChanged);
            }
        }
    }

    private void Present()
    {
        if (_gpuActive && _gpu is not null)
        {
            if (_gpu.Render(VisibleBox, _intro, _appSource, _regions, _growth, _transitionTime, DeviceDpi / 96f))
            {
                FramePresented?.Invoke();
                return;
            }
            ExitGpuReveal();
        }
        if(_surface is null||_graphics is null)return;
        Draw(_graphics);_graphics.Flush(FlushIntention.Sync);_surface.PresentLayered(Handle,_canvasLocation);FramePresented?.Invoke();
    }
    internal Bitmap CopyPresentedFrame() => _gpuActive ? RenderFrame() : (Bitmap)_surface!.Image.Clone();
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
        g.SetClip(region, CombineMode.Intersect);
        var dest = new Rectangle(region.X, region.Y + dy, region.Width, region.Height);
        var src = new Rectangle(srcX, srcY, region.Width, region.Height);
        if (alpha >= 0.995f)
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(_app.Image, dest, src, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;
        }
        else
        {
            _app.BlendPremultiplied(g, dest, src, alpha);
        }
        g.Restore(clipState);
    }

    private void Draw(Graphics g)
    {
        g.ResetTransform();g.ResetClip();
        g.CompositingQuality=CompositingQuality.HighSpeed;
        var box=VisibleBox;
        var canvasColor=WindowTheme.Background;
        GraphicsPath? shape = null;
        var settleWindow = SplashTimeline.FrostedSettleDuration;
        var fullSolid = _revealAt is not null && _transitionTime >= settleWindow && _growth >= 0.985;
        if (fullSolid)
        {
            g.Clear(canvasColor);
        }
        else
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            shape = WindowTheme.Round(box, (float)(24 * (1 - _growth) + 8 * _growth));
        }
        var state=g.Save();
        if (shape is not null) g.SetClip(shape,CombineMode.Intersect);
        if (!fullSolid)
        {
            if(_frostedBackdrop is not null && (_revealAt is null || _transitionTime < settleWindow))
            {
                g.DrawImageUnscaled(_frostedBackdrop, 0, 0);
                if(_revealAt is not null && _transitionTime >= SplashTimeline.RevealStart)
                {
                    var settle = (float)MotionTokens.PageGlideEase(Math.Clamp((_transitionTime - SplashTimeline.RevealStart) / settleWindow, 0, 1));
                    using var settleFill = new SolidBrush(Color.FromArgb((int)Math.Round(255 * settle), canvasColor));
                    g.FillRectangle(settleFill, box);
                }
            }
            else
            {
                using var fill=new SolidBrush(canvasColor);
                g.FillRectangle(fill,box);
            }
        }

        // Stages 1 & 2: Signature Reveal animates centered within the intro frame, then holds
        // briefly (150ms post-lock) before full-screen Clip-Led Stagger expansion.
        if(_revealAt is null)
        {
            LaunchArtwork.DrawContent(g,_intro,_clock.Elapsed.TotalSeconds);
        }

        // Stage 3 & 4: Clip-Led Stagger (0.5x ~1.04s cadence) — never an empty box during expansion.
        double? clipGlideU = null;
        if(_revealAt is not null)
        {
            var u = Math.Clamp(_transitionTime / SplashTimeline.RevealDuration, 0.0, 1.0);
            clipGlideU = u;
            var wordFade = 1f - (float)(1.0 - Math.Pow(1.0 - Math.Clamp(u / 0.25, 0.0, 1.0), 3.0));
            if (wordFade > 0.005f) LaunchArtwork.DrawWordmarkAt(g, _intro, wordFade);

            if(_app is not null && _transitionTime >= SplashTimeline.RevealStart)
            {
                var dpi=DeviceDpi/96f;
                g.InterpolationMode=InterpolationMode.NearestNeighbor;
                if(_transitionTime>=SplashTimeline.RevealDuration-0.001)
                {
                    g.DrawImageUnscaled(_app.Image,-_appSource.X,-_appSource.Y);
                }
                else if(_regions is {} r)
                {
                    var scale = SplashTimeline.RegionTimeScale;
                    DrawRegion(g, r.TitleBar,       0.06 * scale, 0.36 * scale, 12f * dpi);
                    DrawRegion(g, r.Sidebar,        0.14 * scale, 0.42 * scale, 14f * dpi);
                    if (r.BrandClipTarget.Width > 4f && u < 0.78)
                    {
                        var hide = Rectangle.Ceiling(RectangleF.Inflate(r.BrandClipTarget, 2f, 6f));
                        using var maskBg = new SolidBrush(WindowTheme.Shell);
                        g.FillRectangle(maskBg, hide);
                    }
                    DrawRegion(g, r.ReplayControls, 0.26 * scale, 0.44 * scale, 16f * dpi);
                    DrawRegion(g, r.SavedClips,     0.36 * scale, 0.46 * scale, 18f * dpi);
                    DrawRegion(g, r.Widgets,        0.44 * scale, 0.48 * scale, 18f * dpi);
                    DrawRegion(g, r.StatusBar,      0.44 * scale, 0.36 * scale, 10f * dpi);
                }
                else
                {
                    var scale = SplashTimeline.RegionTimeScale;
                    DrawRegion(g, CanvasBounds, 0.06 * scale, 0.45 * scale, 14f * dpi);
                }
            }
        }
        g.Restore(state);

        // Draw gliding hero bread-clip OUTSIDE VisibleBox clip so it smoothly shrinks & travels into the far top-left corner.
        if (clipGlideU is { } glideU)
        {
            if (_regions is { BrandClipTarget.Width: > 4f } regions)
            {
                if (glideU < 0.90)
                {
                    var p = Math.Clamp(glideU / 0.78, 0.0, 1.0);
                    var heroP = (float)(p < 0.5 ? 8.0 * p * p * p * p : 1.0 - Math.Pow(-2.0 * p + 2.0, 4.0) / 2.0);
                    var srcClip = LaunchArtwork.IntroClipRect(_intro);
                    var dstClip = regions.BrandClipTarget;
                    var clipRect = new RectangleF(
                        srcClip.X + (dstClip.X - srcClip.X) * heroP,
                        srcClip.Y + (dstClip.Y - srcClip.Y) * heroP,
                        srcClip.Width + (dstClip.Width - srcClip.Width) * heroP,
                        srcClip.Height + (dstClip.Height - srcClip.Height) * heroP);
                    var clipAlpha = glideU >= 0.78 ? (float)(1.0 - Math.Clamp((glideU - 0.78) / 0.12, 0.0, 1.0)) : 1f;
                    LaunchArtwork.DrawClipInBounds(g, clipRect, clipAlpha);
                }
            }
            else
            {
                var wordFade = 1f - (float)(1.0 - Math.Pow(1.0 - Math.Clamp(glideU / 0.25, 0.0, 1.0), 3.0));
                if (wordFade > 0.005f)
                    LaunchArtwork.DrawClipInBounds(g, LaunchArtwork.IntroClipRect(_intro), wordFade);
            }
        }
        if (shape is not null && (_revealAt is null || _transitionTime < SplashTimeline.RevealStart + 0.12))
        {
            using var rim = new Pen(Color.FromArgb(WindowTheme.Light ? 52 : 36, Color.White), 1.1f);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.DrawPath(rim, shape);
        }
        shape?.Dispose();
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
    protected override void OnPaint(PaintEventArgs e)
    {
        if (_gpuTransitioning) return;
        if (_gpuActive && _gpu is not null)
        {
            _gpu.Render(VisibleBox, _intro, _appSource, _regions, _growth, _transitionTime, DeviceDpi / 96f);
            return;
        }
        if(_surface is not null)Draw(e.Graphics);
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){_frames?.Unsubscribe(Frame);_frames=null;_clock.Stop();_audio.Dispose();_gpu?.Dispose();_gpu=null;_wordmarkSprite?.Dispose();_wordmarkSprite=null;_clipSprite?.Dispose();_clipSprite=null;_rawDesktop?.Dispose();_rawDesktop=null;_frostedBackdrop?.Dispose();_frostedBackdrop=null;_gpuFrostedBackdrop?.Dispose();_gpuFrostedBackdrop=null;_graphics?.Dispose();_surface?.Dispose();_app?.Dispose();}
        base.Dispose(disposing);
    }
}
