using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

// The moving highlight of every menu. A press usually also builds a page, which holds the
// app's own thread, so the movement is drawn by a second thread in a small window over the
// menu. The real menu already has its final look underneath and is uncovered at rest.
// Each frame is one picture: the plain menu, with the lit menu showing through the highlight.
internal sealed class SelectionGlide(Control menu) : IDisposable
{
    internal const double Response = .34, Damping = .92;
    private readonly Control _menu = menu;
    private Run? _run; private Action<Graphics>? _rest; private Point _screen; private TaskCompletionSource? _done;
    // A still picture of the menu lies underneath while the real one changes size.
    internal bool Held { get; set; }
    internal bool Running => _run is not null;
    internal RectangleF? Current => _run?.Now;
    internal Task Completion => _run is null ? Task.CompletedTask : (_done ??= new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

    // Returns false when nothing can be shown moving; the caller then just has its final look.
    internal bool To(RectangleF from, RectangleF to, float radius, Action<Graphics, bool> paint)
    {
        var velocity = default((double, double, double, double));
        if (_run is { } moving) { (from, velocity) = moving.Catch(); }
        if (!UiMotion.Enabled || !_menu.Visible || !_menu.IsHandleCreated || from.Width < 1 || from.Height < 1 || to.Width < 1 || _menu.FindForm() is not { Visible: true, WindowState: not FormWindowState.Minimized } owner) { Cancel(); return false; }
        var area = Rectangle.Intersect(Rectangle.Inflate(Rectangle.Ceiling(RectangleF.Union(from, to)), 8, 8), _menu.ClientRectangle);
        // A menu on a scrolled page is covered only where it can be seen.
        var seen = _menu.RectangleToScreen(area); for (var parent = _menu.Parent; parent is not null; parent = parent.Parent) seen = Rectangle.Intersect(seen, parent.RectangleToScreen(parent.ClientRectangle));
        if (seen.Width < 2 || seen.Height < 2) { Cancel(); return false; }
        area = _menu.RectangleToClient(seen);
        Bitmap Picture(bool lit)
        {
            var image = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
            using var g = Graphics.FromImage(image); g.TranslateTransform(-area.X, -area.Y); paint(g, lit); return image;
        }
        var next = new Run(this, owner.Handle, seen, area.Location, from, velocity, to, radius, Picture(false), Picture(true));
        var old = _run; _run = next; Moving.Add(this); _screen = _menu.PointToScreen(Point.Empty);
        _rest = g =>
        {
            g.SetClip(area); paint(g, false); var at = to; at.Width = Math.Max(1, at.Width - 1); at.Height = Math.Max(1, at.Height - 1);
            using var shape = WindowTheme.Round(at, radius); using var lit = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
            using (var inner = Graphics.FromImage(lit)) { inner.TranslateTransform(-area.X, -area.Y); paint(inner, true); }
            using var light = new TextureBrush(lit, WrapMode.Clamp); light.TranslateTransform(area.X, area.Y); g.SmoothingMode = SmoothingMode.AntiAlias; g.FillPath(light, shape);
        };
        GlideThread.Show(next, old); UiFrameClock.Current.Subscribe(Watch);
        return true;
    }
    // The picture belongs to one place. If the menu moves or leaves, it goes at once.
    private void Watch() { if (_run is not null && !Held && (_menu.IsDisposed || !_menu.Visible || _menu.PointToScreen(Point.Empty) != _screen)) Cancel(); }
    private void Landed(Run run)
    {
        if (_run != run) return;
        if (Held) { Cancel(); return; }
        // A page picture that still lies over the menu may show the highlight half way.
        if (_menu.FindForm() is { } form && form.Controls.OfType<UiTransition>().FirstOrDefault(page => page.Covers(_menu)) is { } cover) { _ = LandAfter(cover.Completion, run); return; }
        if (!_menu.IsDisposed) { _menu.Invalidate(true); _menu.Update(); foreach (Control child in _menu.Controls) child.Update(); GdiFlush(); }
        Cancel();
    }
    private async Task LandAfter(Task page, Run run) { await page; await Task.Yield(); Landed(run); }
    // Page pictures are taken and shown while a highlight moves. They go under it.
    private static readonly HashSet<SelectionGlide> Moving = [];
    // A page picture taken from the screen would hold a highlight half way. It gets the final one.
    internal static void Settle(Graphics picture, Control content)
    {
        foreach (var glide in Moving) if (glide._rest is { } rest && content.Contains(glide._menu))
        { var state = picture.Save(); var at = content.PointToClient(glide._menu.PointToScreen(Point.Empty)); picture.TranslateTransform(at.X, at.Y); rest(picture); picture.Restore(state); }
    }
    internal static bool Owns(nint window) => Moving.Any(glide => glide._run?.Window == window);
    internal static void Raise() { foreach (var glide in Moving) if (glide._run is { Window: not 0 } run) SetWindowPos(run.Window, 0, 0, 0, 0, 0, 0x1 | 0x2 | 0x10 | 0x4000); }
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    internal void Cancel()
    {
        var run = _run; if (run is null) return; UiFrameClock.Current.Unsubscribe(Watch); _run = null; _rest = null; Held = false; Moving.Remove(this); GlideThread.Hide(run);
        var done = _done; _done = null; done?.TrySetResult();
    }
    public void Dispose() => Cancel();
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();

    internal sealed class Run(SelectionGlide owner, nint window, Rectangle screen, Point origin, RectangleF from, (double X, double Y, double W, double H) velocity, RectangleF to, float radius, Bitmap plain, Bitmap lit)
    {
        private readonly object _gate = new(); private double _x = from.X, _y = from.Y, _w = from.Width, _h = from.Height, _vx = velocity.X, _vy = velocity.Y, _vw = velocity.W, _vh = velocity.H; private long _last; private bool _landed;
        private NativeWindow? _stage; private TransitionSurface? _surface; private TextureBrush? _light; internal readonly ManualResetEventSlim Shown = new(false);
        internal RectangleF Now { get { lock (_gate) return new((float)_x, (float)_y, (float)_w, (float)_h); } }
        internal (RectangleF, (double, double, double, double)) Catch() { lock (_gate) return (new((float)_x, (float)_y, (float)_w, (float)_h), (_vx, _vy, _vw, _vh)); }
        // Everything below runs on the glide thread.
        internal void Open(Run? replaced)
        {
            // The one it replaces kept moving until now. Go on from exactly there.
            if (replaced is not null) { var (at, speed) = replaced.Catch(); lock (_gate) { (_x, _y, _w, _h) = (at.X, at.Y, at.Width, at.Height); (_vx, _vy, _vw, _vh) = speed; } }
            _stage = new(); _stage.CreateHandle(new CreateParams { Caption = "Bread Clip menu highlight", Style = unchecked((int)0x80000000), ExStyle = 0x00080000 | 0x20 | 0x08000000 | 0x80, X = screen.X, Y = screen.Y, Width = screen.Width, Height = screen.Height, Parent = window });
            _surface = new(screen.Width, screen.Height); _light = new(lit, WrapMode.Clamp); Draw(); ShowWindow(_stage.Handle, 4); Window = _stage.Handle; DwmFlush(); DwmFlush(); Shown.Set();
        }
        internal void Step()
        {
            if (_landed || _stage is null) return;
            var now = Stopwatch.GetTimestamp(); var seconds = _last == 0 ? .004 : Math.Min(.034, (now - _last) / (double)Stopwatch.Frequency); _last = now;
            lock (_gate)
            {
                (_x, _vx) = UiSpring.Step(_x, _vx, to.X, seconds, Response, Damping); (_y, _vy) = UiSpring.Step(_y, _vy, to.Y, seconds, Response, Damping);
                (_w, _vw) = UiSpring.Step(_w, _vw, to.Width, seconds, Response, Damping); (_h, _vh) = UiSpring.Step(_h, _vh, to.Height, seconds, Response, Damping);
                static bool Near(double value, double target, double speed) => Math.Abs(value - target) < .2 && Math.Abs(speed) < 6;
                if (Near(_x, to.X, _vx) && Near(_y, to.Y, _vy) && Near(_w, to.Width, _vw) && Near(_h, to.Height, _vh)) { (_x, _y, _w, _h) = (to.X, to.Y, to.Width, to.Height); _landed = true; }
            }
            Draw(); if (_landed) owner.Post(() => owner.Landed(this));
        }
        internal bool Landed => _landed;
        private void Draw()
        {
            using (var g = Graphics.FromImage(_surface!.Image))
            {
                g.CompositingMode = CompositingMode.SourceCopy; g.DrawImageUnscaled(plain, 0, 0); g.CompositingMode = CompositingMode.SourceOver;
                g.SmoothingMode = SmoothingMode.AntiAlias; var at = Now; at.Offset(-origin.X, -origin.Y); at.Width = Math.Max(1, at.Width - 1); at.Height = Math.Max(1, at.Height - 1);
                using var shape = WindowTheme.Round(at, radius); g.FillPath(_light!, shape);
            }
            _surface.PresentLayered(_stage!.Handle, screen.Location, opaque: true);
        }
        internal void Close() { _landed = true; Shown.Set(); _stage?.DestroyHandle(); _stage = null; _light?.Dispose(); _surface?.Dispose(); plain.Dispose(); lit.Dispose(); }
        internal nint Window { get; private set; }
        [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
        [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    }
    private void Post(Action action) { try { if (_menu.IsHandleCreated && !_menu.IsDisposed) _menu.BeginInvoke(action); } catch (InvalidOperationException) { } }

    // Created with the first movement. It sleeps in its message loop whenever nothing moves.
    private static class GlideThread
    {
        private static readonly List<Run> Active = []; private static readonly Lazy<Control> Post = new(Start); private static bool _turning;
        private static Control Start()
        {
            var ready = new TaskCompletionSource<Control>();
            var thread = new Thread(() => { var post = new Control(); _ = post.Handle; ready.SetResult(post); Application.Run(); }) { IsBackground = true, Name = "Bread Clip menu highlight", Priority = ThreadPriority.AboveNormal };
            thread.SetApartmentState(ApartmentState.STA); thread.Start(); return ready.Task.Result;
        }
        internal static void Show(Run run, Run? replaced)
        {
            Post.Value.BeginInvoke(() => { try { run.Open(replaced); Active.Add(run); } catch (Exception error) when (error is System.ComponentModel.Win32Exception or ExternalException or ArgumentException) { run.Close(); } if (replaced is not null) Remove(replaced); Turn(); });
            // The first picture matches the screen. Wait for it before the menu underneath changes.
            // The ordinary wait lets queued repaints through, which would show the final look early.
            _ = WaitForSingleObject(run.Shown.WaitHandle.SafeWaitHandle, 150);
        }
        [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(Microsoft.Win32.SafeHandles.SafeWaitHandle handle, uint milliseconds);
        internal static void Hide(Run run) => Post.Value.BeginInvoke(() => Remove(run));
        private static void Remove(Run run) { Active.Remove(run); run.Close(); }
        private static void Turn()
        {
            if (_turning) return; _turning = true;
            try
            {
                while (Active.Any(run => !run.Landed))
                {
                    if (DwmFlush() != 0) Thread.Sleep(4);
                    foreach (var run in Active.ToArray()) try { run.Step(); } catch (Exception error) when (error is System.ComponentModel.Win32Exception or ExternalException) { Remove(run); }
                    Application.DoEvents();
                }
            }
            finally { _turning = false; }
        }
        [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    }
}
