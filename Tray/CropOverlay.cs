using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using InstantReplay.Poc.Encoding;
using Brushes = System.Windows.Media.Brushes;
using Pen = System.Windows.Media.Pen;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace InstantReplay.Tray;

internal sealed class CropOverlay : FrameworkElement
{
    internal VideoCrop Selection { get; private set; } = new();
    internal int VideoWidth { get; set; }
    internal int VideoHeight { get; set; }
    private System.Windows.Point? _anchor;
    private VideoCrop _previous = new();
    private bool _editing, _panning;
    private bool _moving;
    private bool _drawNew, _dragged;
    private Vector _grab;
    internal bool Selecting => _drawNew || _anchor is not null;
    internal event Action? SelectionFinished;
    internal void BeginDraw()
    {
        _previous = Selection; _anchor = null; _moving = false; _drawNew = true; _dragged = false;
        ReleaseMouseCapture(); Editing = true; Focus(); InvalidateVisual();
    }
    internal void BeginAdjust(bool focus = true)
    {
        _previous = Selection; _anchor = null; _moving = false; _drawNew = false; _snap = true;
        ReleaseMouseCapture(); Editing = true; if (focus) Focus(); InvalidateVisual();
    }
    internal void CancelDraw()
    {
        if (_drawNew || _anchor is not null) Selection = _previous;
        _anchor = null; _drawNew = false; ReleaseMouseCapture(); InvalidateVisual(); Changed?.Invoke(Selection); SelectionFinished?.Invoke();
    }
    internal double? AspectRatio { get; set; }
    internal event Action<VideoCrop>? Changed;
    internal bool Editing
    {
        get => _editing;
        set { _editing = value; UpdateInteraction(); }
    }
    internal bool Panning { get => _panning; set { _panning = value; UpdateInteraction(); } }
    internal CropOverlay() { Focusable = true; UpdateInteraction(); }
    private void UpdateInteraction()
    {
        IsHitTestVisible = Editing || Panning;
        Cursor = Editing ? System.Windows.Input.Cursors.Cross : Panning ? System.Windows.Input.Cursors.SizeAll : System.Windows.Input.Cursors.Arrow;
        InvalidateVisual();
    }
    internal void Reset() { Selection = new(); _anchor = null; _drawNew = false; ReleaseMouseCapture(); InvalidateVisual(); Changed?.Invoke(Selection); }
    internal void Set(VideoCrop crop) { Selection = crop; InvalidateVisual(); Changed?.Invoke(Selection); }
    private Rect VideoBounds
    {
        get
        {
            if (VideoWidth <= 0 || VideoHeight <= 0) return Rect.Empty;
            return VideoFraming.Fit(ActualWidth, ActualHeight, VideoWidth, VideoHeight);
        }
    }
    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        if ((!Editing && !Panning) || VideoBounds is not { IsEmpty: false } bounds) return;
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (!Editing) return;
        if (Selection.Right <= Selection.Left || Selection.Bottom <= Selection.Top) return;
        // A chosen shape glides into place. A drag follows the hand exactly.
        double Edge(int index, double value)
        {
            var edge = _edges[index] ??= new UiSpring(value, _ => InvalidateVisual(), rest: .0004);
            if (_anchor is not null || _snap) { if (edge.Value != value || edge.Running) edge.Place(value); }
            else if (edge.Target != value) edge.To(value);
            return Math.Clamp(edge.Value, 0, 1);
        }
        double left = Edge(0, Selection.Left), top = Edge(1, Selection.Top), right = Edge(2, Selection.Right), bottom = Edge(3, Selection.Bottom); _snap = false;
        var rect = new Rect(bounds.X + bounds.Width * left, bounds.Y + bounds.Height * top, bounds.Width * Math.Max(0, right - left), bounds.Height * Math.Max(0, bottom - top));
        var held = _anchor is not null;
        drawing.DrawGeometry(held ? LightShade : Shade, null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(bounds), new RectangleGeometry(rect)));
        for (var i = 1; i <= 2; i++)
        {
            drawing.DrawLine(held ? BrightThird : Third, new System.Windows.Point(rect.Left + rect.Width * i / 3, rect.Top), new System.Windows.Point(rect.Left + rect.Width * i / 3, rect.Bottom));
            drawing.DrawLine(held ? BrightThird : Third, new System.Windows.Point(rect.Left, rect.Top + rect.Height * i / 3), new System.Windows.Point(rect.Right, rect.Top + rect.Height * i / 3));
        }
        if (rect.Width < 8 || rect.Height < 8) return;
        drawing.DrawRectangle(null, Frame, Rect.Inflate(rect, -1, -1));
        // Brackets sit inside the frame, so they stay visible at the edge of the video.
        var length = Math.Min(28, Math.Min(rect.Width, rect.Height) / 3); var inner = Rect.Inflate(rect, -3, -3);
        foreach (var (x, y, sx, sy) in new[] { (inner.Left, inner.Top, 1, 1), (inner.Right, inner.Top, -1, 1), (inner.Left, inner.Bottom, 1, -1), (inner.Right, inner.Bottom, -1, -1) })
        {
            var corner = new StreamGeometry();
            using (var path = corner.Open()) { path.BeginFigure(new(x + sx * length, y), false, false); path.LineTo(new(x, y), true, true); path.LineTo(new(x, y + sy * length), true, true); }
            drawing.DrawGeometry(null, Bracket, corner);
        }
        if (AspectRatio is not null || length < 20) return;
        double cx = rect.Left + rect.Width / 2, cy = rect.Top + rect.Height / 2;
        drawing.DrawLine(Bracket, new(cx - 13, inner.Top), new(cx + 13, inner.Top)); drawing.DrawLine(Bracket, new(cx - 13, inner.Bottom), new(cx + 13, inner.Bottom));
        drawing.DrawLine(Bracket, new(inner.Left, cy - 13), new(inner.Left, cy + 13)); drawing.DrawLine(Bracket, new(inner.Right, cy - 13), new(inner.Right, cy + 13));
    }
    private const double Reach = 22;
    private readonly UiSpring?[] _edges = new UiSpring?[4];
    private bool _snap = true;
    private int _side = -1;
    private static readonly System.Windows.Media.Brush Shade = OnVideoLayer.Fill(System.Windows.Media.Color.FromArgb(165, 0, 0, 0)), LightShade = OnVideoLayer.Fill(System.Windows.Media.Color.FromArgb(115, 0, 0, 0));
    private static readonly Pen Third = OnVideoLayer.Line(System.Windows.Media.Color.FromArgb(70, 255, 255, 255), 1), BrightThird = OnVideoLayer.Line(System.Windows.Media.Color.FromArgb(150, 255, 255, 255), 1),
        Frame = OnVideoLayer.Line(Colors.White, 2), Bracket = OnVideoLayer.Line(Colors.White, 5, true);
    // The corner or side under the pointer: corners 0 to 3, then left, top, right and bottom.
    private int HandleAt(System.Windows.Point point)
    {
        var bounds = VideoBounds; double Across(double value) => (value - point.X) * bounds.Width; double Down(double value) => (value - point.Y) * bounds.Height;
        // Small frames keep room in the middle for moving.
        var x = Math.Min(Reach, (Selection.Right - Selection.Left) * bounds.Width / 4); var y = Math.Min(Reach, (Selection.Bottom - Selection.Top) * bounds.Height / 4);
        double l = Math.Abs(Across(Selection.Left)), r = Math.Abs(Across(Selection.Right)), t = Math.Abs(Down(Selection.Top)), b = Math.Abs(Down(Selection.Bottom));
        if (l <= x && t <= y) return 0; if (r <= x && t <= y) return 1; if (l <= x && b <= y) return 2; if (r <= x && b <= y) return 3;
        if (AspectRatio is not null) return -1;
        var within = point.X > Selection.Left && point.X < Selection.Right; var level = point.Y > Selection.Top && point.Y < Selection.Bottom;
        return level && l <= x * .6 ? 4 : within && t <= y * .6 ? 5 : level && r <= x * .6 ? 6 : within && b <= y * .6 ? 7 : -1;
    }
    private System.Windows.Point Normalized(System.Windows.Point point)
    {
        var bounds = VideoBounds;
        return new System.Windows.Point(Math.Clamp((point.X - bounds.X) / bounds.Width, 0, 1), Math.Clamp((point.Y - bounds.Y) / bounds.Height, 0, 1));
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs args)
    {
        if (!BeginSelection(args.GetPosition(this))) return;
        Focus(); CaptureMouse(); args.Handled = true;
    }
    internal bool BeginSelection(System.Windows.Point location)
    {
        var visible = Editing ? VideoBounds : VideoFraming.Fit(ActualWidth, ActualHeight,
            VideoWidth * (Selection.Right - Selection.Left), VideoHeight * (Selection.Bottom - Selection.Top));
        if (visible.IsEmpty) return false;
        // The outer half of a handle can lie outside the picture.
        if (Editing && !_drawNew) visible.Inflate(14, 14);
        if (!visible.Contains(location)) return false;
        _side = -1;
        _grab = default; _previous = Selection; _anchor = Editing ? Normalized(location) : location; _moving = false; _dragged = false;
        if (Editing && !_drawNew && VideoFraming.Valid(Selection))
        {
            var point = Normalized(location);
            var corners = new[] { new System.Windows.Point(Selection.Left, Selection.Top), new System.Windows.Point(Selection.Right, Selection.Top),
                new System.Windows.Point(Selection.Left, Selection.Bottom), new System.Windows.Point(Selection.Right, Selection.Bottom) };
            var handle = HandleAt(point);
            if (handle is >= 0 and < 4) { _anchor = corners[3 - handle]; _grab = corners[handle] - point; }
            else if (handle >= 4) _side = handle - 4;
            else _moving = point.X > Selection.Left && point.X < Selection.Right && point.Y > Selection.Top && point.Y < Selection.Bottom;
        }
        return true;
    }
    protected override void OnMouseMove(MouseEventArgs args)
    {
        if (_anchor is not null && args.LeftButton != MouseButtonState.Pressed) return;
        MoveSelection(args.GetPosition(this));
        if (_anchor is not null) args.Handled = true;
    }
    internal void MoveSelection(System.Windows.Point location)
    {
        if (_anchor is not { } start)
        {
            if (Editing && !VideoBounds.IsEmpty)
            {
                var p = Normalized(location); var handle = _drawNew ? -1 : HandleAt(p);
                Cursor = _drawNew ? System.Windows.Input.Cursors.Cross : handle is 0 or 3 ? System.Windows.Input.Cursors.SizeNWSE :
                    handle is 1 or 2 ? System.Windows.Input.Cursors.SizeNESW : handle is 4 or 6 ? System.Windows.Input.Cursors.SizeWE : handle is 5 or 7 ? System.Windows.Input.Cursors.SizeNS :
                    p.X > Selection.Left && p.X < Selection.Right && p.Y > Selection.Top && p.Y < Selection.Bottom ? System.Windows.Input.Cursors.SizeAll : System.Windows.Input.Cursors.Cross;
            }
            return;
        }
        if (Editing && _side >= 0)
        {
            var moved = Normalized(location) - start; double x = 16d / VideoWidth, y = 16d / VideoHeight; _dragged = true;
            Set(_side switch
            {
                0 => _previous with { Left = Math.Clamp(_previous.Left + moved.X, 0, _previous.Right - x) }, 1 => _previous with { Top = Math.Clamp(_previous.Top + moved.Y, 0, _previous.Bottom - y) },
                2 => _previous with { Right = Math.Clamp(_previous.Right + moved.X, _previous.Left + x, 1) }, _ => _previous with { Bottom = Math.Clamp(_previous.Bottom + moved.Y, _previous.Top + y, 1) }
            });
            return;
        }
        if (Editing && _moving)
        {
            var point = Normalized(location); Set(VideoFraming.Pan(_previous, point.X - start.X, point.Y - start.Y)); return;
        }
        if (!Editing && Panning)
        {
            var bounds = VideoFraming.Fit(ActualWidth, ActualHeight, VideoWidth * (_previous.Right - _previous.Left), VideoHeight * (_previous.Bottom - _previous.Top));
            if (bounds.IsEmpty) return;
            var point = location;
            Set(VideoFraming.Pan(_previous, -(point.X - start.X) / bounds.Width * (_previous.Right - _previous.Left),
                -(point.Y - start.Y) / bounds.Height * (_previous.Bottom - _previous.Top)));
            return;
        }
        var end = Normalized(location) + _grab; end = new(Math.Clamp(end.X, 0, 1), Math.Clamp(end.Y, 0, 1));
        if (AspectRatio is { } ratio)
        {
            var normalized = ratio * VideoHeight / VideoWidth;
            var dx = end.X - start.X; var dy = end.Y - start.Y;
            var sx = dx < 0 ? -1 : 1; var sy = dy < 0 ? -1 : 1;
            var w = Math.Max(Math.Abs(dx), Math.Abs(dy) * normalized);
            w = Math.Min(w, Math.Min(sx > 0 ? 1 - start.X : start.X, (sy > 0 ? 1 - start.Y : start.Y) * normalized));
            end = new System.Windows.Point(start.X + sx * w, start.Y + sy * w / normalized);
        }
        if (Math.Abs(end.X - start.X) * VideoWidth < 16 || Math.Abs(end.Y - start.Y) * VideoHeight < 16) return;
        _dragged = true;
        Selection = new VideoCrop(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y), Math.Max(start.X, end.X), Math.Max(start.Y, end.Y));
        InvalidateVisual(); Changed?.Invoke(Selection);
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs args)
    {
        if (_anchor is null) return;
        CompleteSelection(); args.Handled = true;
    }
    internal void CompleteSelection()
    {
        if (_anchor is null) return;
        var finish = _drawNew;
        if (Editing && (_drawNew && !_dragged || (Selection.Right - Selection.Left)*VideoWidth < 16 || (Selection.Bottom - Selection.Top)*VideoHeight < 16)) Selection = _previous;
        _anchor = null; _drawNew = false; ReleaseMouseCapture(); InvalidateVisual(); Changed?.Invoke(Selection);
        if (finish) SelectionFinished?.Invoke();
    }
    protected override void OnLostMouseCapture(MouseEventArgs args) { if (_anchor is not null && _drawNew) CancelDraw(); else CompleteSelection(); base.OnLostMouseCapture(args); }
    protected override void OnKeyDown(KeyEventArgs args)
    {
        if (Editing && args.Key == Key.Escape) { CancelDraw(); args.Handled = true; return; }
        if (!Editing && Panning && args.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            var x = args.Key == Key.Left ? -.05 : args.Key == Key.Right ? .05 : 0;
            var y = args.Key == Key.Up ? -.05 : args.Key == Key.Down ? .05 : 0;
            Set(VideoFraming.Pan(Selection, x * (Selection.Right - Selection.Left), y * (Selection.Bottom - Selection.Top)));
            args.Handled = true;
        }
        base.OnKeyDown(args);
    }
}
