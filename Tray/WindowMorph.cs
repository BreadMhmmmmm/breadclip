using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace InstantReplay.Tray;

// The whole window while it jumps to a new size: one picture whose frame, panels and
// shadow travel together on springs. It is drawn on its own thread, so the time
// the interface thread needs to lay the real window out never shows.
internal sealed class WindowMorph : IDisposable
{
    internal sealed record Scene(TransitionSurface Picture, ResizeRegion[] Regions, int Radius);
    private enum Order { Begin, Track, Arrive, Settle, Hide, Stop }
    private sealed record Job(Order Order, Rectangle Stage = default, Rectangle From = default, Rectangle To = default, Scene? Scene = null,
        ResizeRegion[]? Expected = null, int Radius = 0, Point? Held = null, int Run = 0, ManualResetEventSlim? Ready = null, float Unit = 1, bool Drag = false);

    // Apple's own move and reposition: no bounce, most of the way there in a third of a second.
    private const double Pace = 2 * Math.PI / .40;
    private struct Spring
    {
        internal double At, Speed, Goal;
        internal void Step(double seconds)
        {
            var away = At - Goal; var c = Speed + Pace * away; var e = Math.Exp(-Pace * seconds);
            At = Goal + (away + c * seconds) * e; Speed = (Speed - Pace * c * seconds) * e;
        }
        internal readonly double Left => Math.Abs(At - Goal);
    }
    private struct Box
    {
        internal Spring L, T, R, B;
        internal static Box At(RectangleF r) => new() { L = new() { At = r.Left, Goal = r.Left }, T = new() { At = r.Top, Goal = r.Top }, R = new() { At = r.Right, Goal = r.Right }, B = new() { At = r.Bottom, Goal = r.Bottom } };
        internal void Aim(RectangleF r) { L.Goal = r.Left; T.Goal = r.Top; R.Goal = r.Right; B.Goal = r.Bottom; }
        internal void Step(double s) { L.Step(s); T.Step(s); R.Step(s); B.Step(s); }
        internal readonly RectangleF Now => RectangleF.FromLTRB((float)L.At, (float)T.At, (float)Math.Max(L.At + 1, R.At), (float)Math.Max(T.At + 1, B.At));
        internal readonly double Left => Math.Max(Math.Max(L.Left, T.Left), Math.Max(R.Left, B.Left));
    }
    private sealed class Piece
    {
        internal required string Key; internal Box Box; internal ResizeRegion? Old, New; internal Color4 OldFill, NewFill;
        // How much of it shows: a panel only one of the two layouts has comes or goes.
        internal double Shown = 1;
        internal ResizeRegion Look => New ?? Old!.Value;
    }

    private readonly BlockingCollection<Job> _jobs = new();
    private readonly Thread _thread;
    private readonly Action<int> _landed;
    private readonly List<double> _gaps = [];
    private nint _window;
    private ID3D11Device? _device; private ID2D1Factory1? _factory; private ID2D1Device? _d2d; private ID2D1DeviceContext? _draw;
    private IDXGISwapChain1? _chain; private ID2D1Bitmap1? _back, _scratch; private ID2D1Bitmap1? _oldPicture, _newPicture; private ID2D1SolidColorBrush? _brush; private ID2D1Layer? _layer;
    private Vortice.Direct2D1.Effects.GaussianBlur? _blur;
    private nint _composition, _target, _visual;
    private Rectangle _stage; private Box _frame; private Spring _corner; private List<Piece> _pieces = []; private Color4 _ground;
    private Rectangle _to; private Point? _held; private double _mix, _final, _blurAmount; private bool _arrived, _dragging; private int _run;
    internal string LastMetrics { get; private set; } = "idle";
    // For the checks: the frame on screen, each time one is shown.
    internal static Action<double, RectangleF>? Watched;
    internal bool Broken { get; private set; }
    private float _unit = 1;

    internal WindowMorph(Action<int> landed)
    {
        _landed = landed;
        _thread = new Thread(Run) { IsBackground = true, Name = "Bread Clip window motion", Priority = ThreadPriority.AboveNormal }; _thread.SetApartmentState(ApartmentState.MTA); _thread.Start();
    }

    // Returns once the picture is on screen in the window's place, so the window can be hidden behind it.
    internal bool Begin(int run, Rectangle stage, Rectangle from, Rectangle to, Scene? before, ResizeRegion[] expected, int radius, Point? held, float unit, bool drag = false)
    {
        if (Broken) { before?.Picture.Dispose(); return false; }
        using var ready = new ManualResetEventSlim();
        _jobs.Add(new(Order.Begin, stage, from, to, before, expected, radius, held, run, ready, unit, drag));
        ready.Wait(); return !Broken;
    }
    internal void Track(int run, Rectangle to, ResizeRegion[] expected) => _jobs.Add(new(Order.Track, To: to, Expected: expected, Run: run));
    internal void Arrive(int run, Scene after) => _jobs.Add(new(Order.Arrive, Scene: after, Run: run));
    // The pointer let go, or the window came to rest somewhere else.
    internal void Settle(Rectangle to) => _jobs.Add(new(Order.Settle, To: to));
    internal void Hide(int run) => _jobs.Add(new(Order.Hide, Run: run));
    public void Dispose() { _jobs.Add(new(Order.Stop)); _thread.Join(1000); }

    private void Run()
    {
        var moving = false; long last = 0, began = 0;
        while (true)
        {
            Job? job;
            if (moving) _jobs.TryTake(out job);
            else if (!_jobs.TryTake(out job, _device is null ? Timeout.Infinite : 20)) { if (_device is not null && began != 0 && Stopwatch.GetElapsedTime(began).TotalSeconds > 20) Release(); Pump(); continue; }
            Pump();
            try
            {
                while (job is not null)
                {
                    if (job.Order == Order.Stop) { Release(); return; }
                    if (job.Order == Order.Begin)
                    {
                        Start(job, moving); Render(0); if (!moving) { ShowWindow(_window, 8); SetWindowPos(_window, -1, _stage.X, _stage.Y, _stage.Width, _stage.Height, 0x50); } Commit(); DwmFlush(); DwmFlush();
                        moving = true; began = last = Stopwatch.GetTimestamp(); _gaps.Clear(); job.Ready!.Set(); job = null; continue;
                    }
                    Job? nextJob = null;
                    if (job.Order == Order.Track)
                    {
                        while (_jobs.TryTake(out var queued))
                        {
                            if (queued.Order == Order.Track) job = queued;
                            else { nextJob = queued; break; }
                        }
                        if (moving && job.Run == _run)
                        {
                            _to = job.To;
                            _frame = Box.At(_to);
                            if (job.Expected is { } expected) Snap(expected);
                        }
                        job = nextJob;
                        continue;
                    }
                    if (job.Order == Order.Arrive) { if (moving && job.Run == _run) Meet(job.Scene!); else job.Scene!.Picture.Dispose(); }
                    else if (job.Order == Order.Settle) { _dragging = false; _held = null; _to = job.To; }
                    else if (job.Order == Order.Hide && job.Run == _run) { ShowWindow(_window, 0); Forget(); moving = false; }
                    job = null;
                }
                if (!moving) continue;
                var now = Stopwatch.GetTimestamp(); var gap = Stopwatch.GetElapsedTime(last, now).TotalSeconds; last = now; _gaps.Add(gap * 1000);
                var before = _final; var beforeLeft = _frame.Left; var beforeBlur = _blurAmount; Render(Math.Clamp(gap, .0005, .034)); Watched?.Invoke(Stopwatch.GetElapsedTime(began).TotalMilliseconds, _frame.Now);
                if ((before < 1 || beforeLeft >= .5 || beforeBlur > .02) && _final >= 1 && _frame.Left < .5 && _blurAmount <= .02)
                {
                    var order = _gaps.Order().ToArray(); LastMetrics = $"Morph: {order.Length}f med={order[order.Length / 2]:0.0}ms p95={order[(int)(order.Length * .95)]:0.0}ms max={order[^1]:0.0}ms tot={Stopwatch.GetElapsedTime(began).TotalMilliseconds:0}ms";
                    _landed(_run);
                }
                else if (!_dragging && Stopwatch.GetElapsedTime(began).TotalSeconds > 3 && (_final < 1 || _blurAmount > .02)) { _final = 1; _blurAmount = 0; _landed(_run); }
            }
            catch (Exception failure)
            {
                // Whatever went wrong, the recorder carries on: the window simply changes size, as it does with motion turned off.
                Broken = true; LastMetrics = "broken: " + failure.Message; job?.Scene?.Picture.Dispose(); try { if (_window != 0) ShowWindow(_window, 0); Release(); } catch (Exception) { }
                moving = false; job?.Ready?.Set(); _landed(job?.Run > 0 ? job.Run : _run);
            }
        }
    }

    private void Start(Job job, bool moving)
    {
        Prepare(job.Stage, moving); _run = job.Run; _to = job.To; _held = job.Held; _final = 0; _arrived = false; _dragging = job.Drag;
        if (!moving) { _frame = Box.At(job.From); _corner = new() { At = job.Scene!.Radius }; _pieces = []; _blurAmount = 0; }
        _corner.Goal = job.Radius; _unit = job.Unit;
        if (job.Scene is { } scene)
        {
            _oldPicture?.Dispose(); _newPicture?.Dispose(); _newPicture = null; _oldPicture = Upload(scene.Picture); _mix = 0; _ground = Shade(scene.Picture, new(0, 0, scene.Picture.Width, scene.Picture.Height), WindowTheme.Background);
            foreach (var region in scene.Regions) _pieces.Add(new() { Key = region.Key, Old = region, OldFill = Shade(scene.Picture, region.Bounds, region.Surface), Box = Box.At(region.Bounds) });
            Sort(); scene.Picture.Dispose();
        }
        else if (_newPicture is not null)
        {
            // Turned round part way: what was arriving is now what leaves, from where it is.
            _oldPicture?.Dispose(); _oldPicture = _newPicture; _newPicture = null; _mix = 0; _pieces.RemoveAll(p => p.New is null);
            foreach (var piece in _pieces) { piece.Old = piece.New; piece.OldFill = piece.NewFill; piece.New = null; }
        }
        Aim(job.Expected!);
    }
    private void Sort() => _pieces = [.. _pieces.OrderBy(p => p.Look.ZOrder)];
    private void Aim(ResizeRegion[] regions) { var goals = regions.ToDictionary(r => r.Key, r => r.Bounds); foreach (var piece in _pieces) if (goals.TryGetValue(piece.Key, out var goal) && !Hops(piece.Look.Bounds, goal)) piece.Box.Aim(goal); }
    private void Snap(ResizeRegion[] regions) { var goals = regions.ToDictionary(r => r.Key, r => r.Bounds); foreach (var piece in _pieces) if (goals.TryGetValue(piece.Key, out var goal) && !Hops(piece.Look.Bounds, goal)) piece.Box = Box.At(goal); }
    // A control that changes rows would cross over its neighbours on the way. It leaves one place and appears in the other.
    private static bool Hops(RectangleF from, RectangleF to) => Math.Min(from.Bottom, to.Bottom) - Math.Max(from.Top, to.Top) < Math.Min(from.Height, to.Height) * .5f && Math.Abs(from.X - to.X) > 24;
    private void Meet(Scene after)
    {
        _newPicture?.Dispose(); _newPicture = Upload(after.Picture); _arrived = true; _corner.Goal = after.Radius;
        var known = _pieces.ToDictionary(p => p.Key);
        var across = _frame.Now.Width / Math.Max(1, after.Picture.Width);
        foreach (var region in after.Regions)
        {
            if (known.TryGetValue(region.Key, out var piece) && Hops(piece.Look.Bounds, region.Bounds)) { piece.Key += " leaving"; piece = null; }
            if (piece is null) { var b = (RectangleF)region.Bounds; _pieces.Add(piece = new() { Key = region.Key, Box = Box.At(new(b.X * across, b.Y, b.Width * across, b.Height)), Shown = 0 }); }
            piece.New = region; piece.NewFill = Shade(after.Picture, region.Bounds, region.Surface); piece.Box.Aim(region.Bounds);
        }
        Sort(); after.Picture.Dispose();
    }

    private void Render(double seconds)
    {
        var to = _to; if (_held is { } held && GetCursorPos(out var pointer)) 
        {
            to.Offset(pointer.X - held.X, pointer.Y - held.Y);
            // Let go: it stays there, even if the window has not heard yet.
            if (((GetAsyncKeyState(1) | GetAsyncKeyState(2)) & 0x8000) == 0) { _held = null; _to = to; }
        }
        // What the pointer does is followed at once; only the change of size is eased.
        if (_shownTo != to) { if (seconds > 0 && _held is not null && !_shownTo.IsEmpty) { double x = to.X - _shownTo.X, y = to.Y - _shownTo.Y; _frame.L.At += x; _frame.R.At += x; _frame.T.At += y; _frame.B.At += y; } _shownTo = to; }
        if (_dragging)
        {
            _frame = Box.At(to); _shownTo = to;
            _blurAmount = Math.Min(1, _blurAmount + seconds / .12);
        }
        else
        {
            _frame.Aim(to); _frame.Step(seconds); _corner.Step(seconds);
            var left = _frame.Left;
            double fadeLeft = 0;
            foreach (var piece in _pieces)
            {
                piece.Box.Step(seconds);
                piece.Shown = Math.Clamp(piece.Shown + (piece.New is null && _arrived ? -seconds / .09 : piece.Old is null ? seconds / .16 : 0), 0, 1);
                if (piece.New is not null) left = Math.Max(left, piece.Box.Left);
                if (piece.New is null && _arrived) fadeLeft = Math.Max(fadeLeft, piece.Shown);
                else if (piece.Old is null) fadeLeft = Math.Max(fadeLeft, 1 - piece.Shown);
            }
            if (_arrived) _mix = Math.Min(1, _mix + seconds / .16);
            if (_arrived && _mix >= 1 && left < .75 && fadeLeft < .05) _final = Math.Min(1, _final + seconds / .10);
            if (!_arrived || _mix < 1 || left >= 2.0) _blurAmount = Math.Min(1, _blurAmount + seconds / .09);
            else _blurAmount = Math.Max(0, _blurAmount - seconds / .14);
        }

        var d = _draw!;
        var frame = _frame.Now; if (_final >= 1 && _frame.Left < .5) frame = to; var corner = (float)Math.Max(0, _corner.At); var depth = Math.Min(1, corner / 8);
        var blurT = _blurAmount * _blurAmount * (3 - 2 * _blurAmount);
        var sigma = (float)(blurT * 7.5 * _unit);
        void DrawContent(Matrix3x2 originTransform, RectangleF fillBounds)
        {
            d.Transform = originTransform;
            _brush!.Color = _ground; d.FillRectangle(fillBounds, _brush);
            if (_final < 1) foreach (var piece in _pieces) if (piece.Shown > .01) Paint(d, piece);
            if (_final > 0 && _newPicture is not null)
            {
                var finalAlpha = (float)(_final * _final * (3 - 2 * _final));
                var dstRect = Raw(new RectangleF(0, 0, frame.Width, frame.Height));
                var srcRect = Raw(new RectangleF(0, 0, _newPicture.PixelSize.Width, _newPicture.PixelSize.Height));
                d.DrawBitmap(_newPicture, dstRect, finalAlpha, InterpolationMode.Linear, srcRect, null);
            }
        }
        if (sigma > .15f && _scratch is not null && _blur is not null)
        {
            var drawW = Math.Clamp(frame.Width, 1f, _scratch.PixelSize.Width);
            var drawH = Math.Clamp(frame.Height, 1f, _scratch.PixelSize.Height);
            d.Target = _scratch; d.BeginDraw(); d.Clear(new Color4(0, 0, 0, 0));
            DrawContent(Matrix3x2.Identity, new RectangleF(0, 0, drawW, drawH));
            d.EndDraw().CheckError();

            d.Target = _back; d.BeginDraw(); d.Clear(new Color4(0, 0, 0, 0)); d.Transform = Matrix3x2.CreateTranslation(-_stage.X, -_stage.Y);
            if (depth > .02f) for (var i = 14; i > 0; i--) { _brush!.Color = new Color4(0, 0, 0, .016f * depth); var halo = RectangleF.Inflate(frame, i * 1.6f, i * 1.6f); halo.Offset(0, 6); d.FillRoundedRectangle(new RoundedRectangle(halo, corner + i * 1.6f, corner + i * 1.6f), _brush); }
            using (var shape = _factory!.CreateRoundedRectangleGeometry(new RoundedRectangle(frame, corner, corner)))
            {
                d.PushLayer(new LayerParameters { ContentBounds = Raw(frame), GeometricMask = corner > .3f ? shape : null, MaskAntialiasMode = AntialiasMode.PerPrimitive, MaskTransform = Matrix3x2.Identity, Opacity = 1 }, null!);
                _blur.SetInput(0, _scratch, true);
                _blur.StandardDeviation = sigma;
                using var output = _blur.Output;
                d.DrawImage(output, new Vector2(frame.X, frame.Y), Raw(new RectangleF(0, 0, drawW, drawH)), InterpolationMode.Linear, CompositeMode.SourceOver);
                d.PopLayer();
            }
            d.EndDraw().CheckError(); _chain!.Present(1, PresentFlags.None).CheckError();
            return;
        }
        d.Target = _back; d.BeginDraw(); d.Clear(new Color4(0, 0, 0, 0)); d.Transform = Matrix3x2.CreateTranslation(-_stage.X, -_stage.Y);
        if (depth > .02f) for (var i = 14; i > 0; i--) { _brush!.Color = new Color4(0, 0, 0, .016f * depth); var halo = RectangleF.Inflate(frame, i * 1.6f, i * 1.6f); halo.Offset(0, 6); d.FillRoundedRectangle(new RoundedRectangle(halo, corner + i * 1.6f, corner + i * 1.6f), _brush); }
        using (var shape = _factory!.CreateRoundedRectangleGeometry(new RoundedRectangle(frame, corner, corner)))
        {
            d.PushLayer(new LayerParameters { ContentBounds = Raw(frame), GeometricMask = corner > .3f ? shape : null, MaskAntialiasMode = AntialiasMode.PerPrimitive, MaskTransform = Matrix3x2.Identity, Opacity = 1 }, null!);
            _brush!.Color = _ground; d.FillRectangle(frame, _brush);
            DrawContent(Matrix3x2.CreateTranslation(frame.X - _stage.X, frame.Y - _stage.Y), new RectangleF(0, 0, frame.Width, frame.Height));
            d.PopLayer();
        }
        d.EndDraw().CheckError(); _chain!.Present(1, PresentFlags.None).CheckError();
    }
    private Rectangle _shownTo;

    private void Paint(ID2D1DeviceContext d, Piece piece)
    {
        var now = piece.Box.Now; var look = piece.Look; var round = look.Radius > .5f; var mix = piece.Old is null ? 1 : piece.New is null ? 0 : (float)(_mix * _mix * (3 - 2 * _mix));
        using var shape = round ? _factory!.CreateRoundedRectangleGeometry(new RoundedRectangle(now, look.Radius, look.Radius)) : null;
        if (round || piece.Shown < 1) d.PushLayer(new LayerParameters { ContentBounds = Raw(now), GeometricMask = shape, MaskAntialiasMode = AntialiasMode.PerPrimitive, MaskTransform = Matrix3x2.Identity, Opacity = (float)piece.Shown }, null!);
        else d.PushAxisAlignedClip(Raw(now), AntialiasMode.PerPrimitive);
        var fill = piece.Old is null ? piece.NewFill : piece.New is null ? piece.OldFill : Blend(piece.OldFill, piece.NewFill, mix); _brush!.Color = fill; d.FillRectangle(now, _brush);
        if (look.Mode != RegionContentMode.Stretch || look.DrawBorder)
        {
            if (piece.Old is { } old && mix < 1 && _oldPicture is not null) Lay(d, _oldPicture, old, now, 1, piece.OldFill);
            if (piece.New is { } fresh && mix > 0 && _newPicture is not null) Lay(d, _newPicture, fresh, now, mix, piece.NewFill);
        }
        if (round || piece.Shown < 1) d.PopLayer(); else d.PopAxisAlignedClip();
    }
    private static void DrawNineSlice(ID2D1DeviceContext d, ID2D1Bitmap1 picture, RectangleF source, RectangleF now, float border, float alpha)
    {
        float b = Math.Min(border, Math.Min(Math.Min(source.Width, source.Height), Math.Min(now.Width, now.Height)) / 2f);
        if (b < 1f) { d.DrawBitmap(picture, Raw(now), alpha, InterpolationMode.Linear, Raw(source), null); return; }
        float[] sx = [source.X, source.X + b, source.Right - b, source.Right];
        float[] sy = [source.Y, source.Y + b, source.Bottom - b, source.Bottom];
        float[] dx = [now.X, now.X + b, now.Right - b, now.Right];
        float[] dy = [now.Y, now.Y + b, now.Bottom - b, now.Bottom];
        for (var r = 0; r < 3; r++)
            for (var c = 0; c < 3; c++)
            {
                if (sx[c + 1] <= sx[c] || sy[r + 1] <= sy[r] || dx[c + 1] <= dx[c] || dy[r + 1] <= dy[r]) continue;
                d.DrawBitmap(picture, new RawRectF(dx[c], dy[r], dx[c + 1], dy[r + 1]), alpha, InterpolationMode.Linear,
                    new RawRectF(sx[c], sy[r], sx[c + 1], sy[r + 1]), null);
            }
    }
    // One layout's picture of a panel, put where the panel is now.
    private void Lay(ID2D1DeviceContext d, ID2D1Bitmap1 picture, ResizeRegion region, RectangleF now, float alpha, Color4 fill)
    {
        var source = (RectangleF)region.Bounds; source.Intersect(new(0, 0, picture.PixelSize.Width, picture.PixelSize.Height)); if (source.Width < 1 || source.Height < 1) return;
        void Put(RectangleF at, RectangleF from) { if (at.Width > 0 && at.Height > 0 && from.Width > 0 && from.Height > 0) d.DrawBitmap(picture, Raw(at), alpha, InterpolationMode.Linear, Raw(from), null); }
        if (region.Mode == RegionContentMode.Stretch)
        {
            DrawNineSlice(d, picture, source, now, Math.Clamp(region.Radius, 8f, 26f), alpha);
            return;
        }
        if (region.DrawBorder && Math.Abs(now.Width - source.Width) <= 2 && Math.Abs(now.Height - source.Height) <= 2)
        {
            Put(now, source);
            return;
        }
        if (region.DrawBorder)
        {
            DrawNineSlice(d, picture, source, now, Math.Clamp(region.Radius, 6f, 22f), alpha);
        }
        else if (alpha < 1 && Math.Abs(now.Width - source.Width) + Math.Abs(now.Height - source.Height) > 2)
        {
            _brush!.Color = new Color4(fill.R, fill.G, fill.B, alpha);
            d.FillRectangle(now, _brush);
        }
        var edge = region.DrawBorder ? Math.Min(4f, Math.Min(Math.Min(source.Width, source.Height), Math.Min(now.Width, now.Height)) / 4f) : 0f;
        source.Inflate(-edge, -edge); now.Inflate(-edge, -edge); if (source.Width < 1 || now.Width < 1) return;
        switch (region.Mode)
        {
            case RegionContentMode.Split:
                var half = Math.Min(source.Width, now.Width) / 2;
                Put(new(now.X, now.Y, half, source.Height), new(source.X, source.Y, half, source.Height)); Put(new(now.Right - half, now.Y, half, source.Height), new(source.Right - half, source.Y, half, source.Height)); break;
            case RegionContentMode.Timeline:
                // The buttons and track names keep their size; the tracks themselves lengthen with the window.
                float bar = Math.Min(source.Height, _unit * 40), names = Math.Min(Math.Min(source.Width, now.Width) / 2, _unit * 172), wide = Math.Min(source.Width, now.Width);
                Put(new(now.X, now.Y, wide, bar), new(source.X, source.Y, wide, bar)); Put(new(now.X, now.Y + bar, names, source.Height - bar), new(source.X, source.Y + bar, names, source.Height - bar));
                Put(new(now.X + names, now.Y + bar, now.Width - names, source.Height - bar), new(source.X + names, source.Y + bar, source.Width - names, source.Height - bar)); break;
            case RegionContentMode.Tile:
                // Its name stays in the corner and what it shows stays in the middle.
                var name = source.Height * .27f; Put(new(now.X, now.Y, Math.Min(source.Width, now.Width), name), new(source.X, source.Y, Math.Min(source.Width, now.Width), name));
                Put(new(now.X + (now.Width - source.Width) / 2, now.Y + name, source.Width, source.Height - name), new(source.X, source.Y + name, source.Width, source.Height - name)); break;
            case RegionContentMode.Centered:
                Put(new(now.X + (now.Width - source.Width) / 2, now.Y + (now.Height - source.Height) / 2, source.Width, source.Height), source); break;
            case RegionContentMode.AspectFit when region.MediaSubRect is { Width: > 1, Height: > 1 } media:
                var video = (RectangleF)media; float top = Math.Max(0, video.Top - source.Top), bottom = Math.Max(0, source.Bottom - video.Bottom), side = Math.Max(0, video.Left - source.Left);
                side = Math.Min(side, 12); var room = new SizeF(Math.Max(1, now.Width - side * 2), Math.Max(1, now.Height - Math.Min(top, 48) - Math.Min(bottom, 64))); var scale = Math.Min(room.Width / video.Width, room.Height / video.Height);
                var size = new SizeF(video.Width * scale, video.Height * scale); Put(new(now.X + (now.Width - size.Width) / 2, now.Y + Math.Min(top, 48) + (room.Height - size.Height) / 2, size.Width, size.Height), video); break;
            case RegionContentMode.AspectFit:
                var grown = now.Width / source.Width; Put(new(now.X, now.Y, now.Width, source.Height * grown), source); break;
            default: Put(new(now.X, now.Y, source.Width, source.Height), source); break;
        }
    }

    private static RawRectF Raw(RectangleF r) => new(r.Left, r.Top, r.Right, r.Bottom);
    private static Color4 Shade(System.Drawing.Color c, float alpha) => new(c.R / 255f, c.G / 255f, c.B / 255f, alpha);
    private static Color4 Blend(Color4 a, Color4 b, float t) => new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, 1);
    // The panel's own colour: whatever its picture has most of just inside the edges.
    private static Color4 Shade(TransitionSurface picture, Rectangle area, System.Drawing.Color otherwise)
    {
        area.Intersect(new(0, 0, picture.Width, picture.Height)); if (area.Width < 12 || area.Height < 12) return Shade(otherwise, 1);
        var seen = new Dictionary<int, int>();
        for (var i = 1; i < 12; i++) foreach (var (x, y) in new[] { (area.X + area.Width * i / 12, area.Y + 5), (area.X + area.Width * i / 12, area.Bottom - 6), (area.X + 5, area.Y + area.Height * i / 12), (area.Right - 6, area.Y + area.Height * i / 12) })
        { var c = Marshal.ReadInt32(picture.Bits, (y * picture.Width + x) * 4) & 0xffffff; seen[c] = seen.GetValueOrDefault(c) + 1; }
        return Shade(System.Drawing.Color.FromArgb(unchecked((int)0xff000000) | seen.MaxBy(p => p.Value).Key), 1);
    }

    // ---- The graphics card ----
    private static readonly PixelFormat Opaque = new(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Ignore), Clear = new(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied);
    private ID2D1Bitmap1 Upload(TransitionSurface picture) => _draw!.CreateBitmap(new Vortice.Mathematics.SizeI(picture.Width, picture.Height), picture.Bits, (uint)(picture.Width * 4), new BitmapProperties1(Opaque, 96, 96, BitmapOptions.None));
    private void Prepare(Rectangle stage, bool moving)
    {
        if (_device is null)
        {
            D3D11.D3D11CreateDevice(null, Vortice.Direct3D.DriverType.Hardware, DeviceCreationFlags.BgraSupport, [Vortice.Direct3D.FeatureLevel.Level_11_0, Vortice.Direct3D.FeatureLevel.Level_10_0], out _device).CheckError();
            using var dxgi = _device!.QueryInterface<IDXGIDevice1>(); dxgi.MaximumFrameLatency = 1; _factory = D2D1.D2D1CreateFactory<ID2D1Factory1>(Vortice.Direct2D1.FactoryType.SingleThreaded); _d2d = _factory.CreateDevice(dxgi); _draw = _d2d.CreateDeviceContext(DeviceContextOptions.None); _draw.UnitMode = UnitMode.Pixels;
            _brush = _draw.CreateSolidColorBrush(new Color4(0, 0, 0, 1));
            _blur = new Vortice.Direct2D1.Effects.GaussianBlur(_draw) { Optimization = GaussianBlurOptimization.Speed, BorderMode = BorderMode.Hard };
            // Seen through, clicked through, never active and never in the taskbar.
            if (_window == 0) { _window = CreateWindowExW(0x08000000 | 0x00200000 | 0x00080000 | 0x20 | 0x80 | 0x8, "Static", "Bread Clip motion", 0x80000000, stage.X, stage.Y, stage.Width, stage.Height, 0, 0, 0, 0); if (_window == 0) throw new InvalidOperationException("No window for the motion."); SetLayeredWindowAttributes(_window, 0, 255, 2); }
            var id = new Guid("C37EA93A-E7AA-450D-B16F-9746CB0407F3"); Marshal.ThrowExceptionForHR(DCompositionCreateDevice(dxgi.NativePointer, ref id, out _composition));
            Marshal.ThrowExceptionForHR(Method<CreateTarget>(_composition, 6)(_composition, _window, 1, out _target)); Marshal.ThrowExceptionForHR(Method<CreateVisual>(_composition, 7)(_composition, out _visual)); Marshal.ThrowExceptionForHR(Method<SetObject>(_target, 3)(_target, _visual));
        }
        if (_chain is not null && _stage == stage) return;
        _draw!.Target = null; _back?.Dispose(); _back = null; _scratch?.Dispose(); _scratch = null; _chain?.Dispose(); _stage = stage;
        using (var dxgi = _device.QueryInterface<IDXGIDevice>()) using (var adapter = dxgi.GetAdapter()) using (var maker = adapter.GetParent<IDXGIFactory2>())
            _chain = maker.CreateSwapChainForComposition(_device, new SwapChainDescription1 { Width = (uint)stage.Width, Height = (uint)stage.Height, Format = Format.B8G8R8A8_UNorm, SampleDescription = new(1, 0), BufferUsage = Usage.RenderTargetOutput, BufferCount = 2, Scaling = Scaling.Stretch, SwapEffect = SwapEffect.FlipSequential, AlphaMode = Vortice.DXGI.AlphaMode.Premultiplied });
        using (var surface = _chain.GetBuffer<IDXGISurface>(0)) _back = _draw.CreateBitmapFromDxgiSurface(surface, new BitmapProperties1(Clear, 96, 96, BitmapOptions.Target | BitmapOptions.CannotDraw));
        _scratch = _draw.CreateBitmap(new Vortice.Mathematics.SizeI(stage.Width, stage.Height), new BitmapProperties1(Clear, 96, 96, BitmapOptions.Target));
        Marshal.ThrowExceptionForHR(Method<SetObject>(_visual, 15)(_visual, _chain.NativePointer)); if (moving) SetWindowPos(_window, -1, stage.X, stage.Y, stage.Width, stage.Height, 0x10);
    }
    private void Commit() => Marshal.ThrowExceptionForHR(Method<JustCall>(_composition, 3)(_composition));
    // The pictures and the screen-sized buffers go as soon as the window is back.
    private void Forget()
    {
        _pieces = []; _shownTo = default; _blurAmount = 0; _oldPicture?.Dispose(); _newPicture?.Dispose(); _oldPicture = _newPicture = null; if (_draw is not null) _draw.Target = null; _back?.Dispose(); _back = null; _scratch?.Dispose(); _scratch = null;
        if (_visual != 0) { _ = Method<SetObject>(_visual, 15)(_visual, 0); Commit(); } _chain?.Dispose(); _chain = null; _device?.ImmediateContext.Flush();
    }
    private void Release()
    {
        Forget(); if (_visual != 0) Marshal.Release(_visual); if (_target != 0) Marshal.Release(_target); if (_composition != 0) Marshal.Release(_composition); _visual = _target = _composition = 0;
        _blur?.Dispose(); _brush?.Dispose(); _draw?.Dispose(); _d2d?.Dispose(); _factory?.Dispose(); _device?.Dispose(); _blur = null; _brush = null; _draw = null; _d2d = null; _factory = null; _device = null; if (_window != 0) { DestroyWindow(_window); _window = 0; }
    }
    private static void Pump() { while (PeekMessageW(out var message, 0, 0, 0, 1)) DispatchMessageW(ref message); }

    private static T Method<T>(nint thing, int slot) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(thing), slot * nint.Size));
    private delegate int JustCall(nint self);
    private delegate int CreateTarget(nint self, nint window, int topMost, out nint target);
    private delegate int CreateVisual(nint self, out nint visual);
    private delegate int SetObject(nint self, nint value);
    [StructLayout(LayoutKind.Sequential)] private struct Note { internal nint Window; internal uint Id; internal nint W, L; internal uint Time; internal int X, Y; internal uint Extra; }
    [DllImport("dcomp.dll")] private static extern int DCompositionCreateDevice(nint dxgi, ref Guid id, out nint device);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateWindowExW(uint ex, string type, string name, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint data);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int how);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern bool PeekMessageW(out Note note, nint window, uint first, uint last, uint remove);
    [DllImport("user32.dll")] private static extern nint DispatchMessageW(ref Note note);
}
