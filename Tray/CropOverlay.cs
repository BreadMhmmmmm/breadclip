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
    internal bool Selecting => _drawNew || _anchor is not null;
    internal event Action? SelectionFinished;
    internal void BeginDraw()
    {
        _previous = Selection; _anchor = null; _moving = false; _drawNew = true; _dragged = false;
        ReleaseMouseCapture(); Editing = true; Focus(); InvalidateVisual();
    }
    internal void BeginAdjust()
    {
        _previous = Selection; _anchor = null; _moving = false; _drawNew = false;
        ReleaseMouseCapture(); Editing = true; Focus(); InvalidateVisual();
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
        var rect = new Rect(bounds.X + bounds.Width * Selection.Left, bounds.Y + bounds.Height * Selection.Top,
            bounds.Width * (Selection.Right - Selection.Left), bounds.Height * (Selection.Bottom - Selection.Top));
        drawing.DrawGeometry(new SolidColorBrush(System.Windows.Media.Color.FromArgb(150, 0, 0, 0)), null,
            new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(bounds), new RectangleGeometry(rect)));
        var accent = WindowTheme.Accent;
        drawing.DrawRectangle(null, new Pen(new SolidColorBrush(System.Windows.Media.Color.FromRgb(accent.R, accent.G, accent.B)), 2), rect);
        var guides = new Pen(new SolidColorBrush(System.Windows.Media.Color.FromArgb(100, 255, 255, 255)), 1);
        for (var i = 1; i <= 2; i++)
        {
            drawing.DrawLine(guides, new System.Windows.Point(rect.Left + rect.Width * i / 3, rect.Top), new System.Windows.Point(rect.Left + rect.Width * i / 3, rect.Bottom));
            drawing.DrawLine(guides, new System.Windows.Point(rect.Left, rect.Top + rect.Height * i / 3), new System.Windows.Point(rect.Right, rect.Top + rect.Height * i / 3));
        }
        foreach (var point in new[] { rect.TopLeft, rect.TopRight, rect.BottomLeft, rect.BottomRight })
            drawing.DrawRoundedRectangle(Brushes.White, new Pen(Brushes.Black, 1), new Rect(point.X - 4, point.Y - 4, 8, 8), 2, 2);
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
        if (visible.IsEmpty || !visible.Contains(location)) return false;
        _previous = Selection; _anchor = Editing ? Normalized(location) : location; _moving = false; _dragged = false;
        if (Editing && !_drawNew && VideoFraming.Valid(Selection))
        {
            var point = Normalized(location); var bounds = VideoBounds;
            var corners = new[] { new System.Windows.Point(Selection.Left, Selection.Top), new System.Windows.Point(Selection.Right, Selection.Top),
                new System.Windows.Point(Selection.Left, Selection.Bottom), new System.Windows.Point(Selection.Right, Selection.Bottom) };
            var corner = Array.FindIndex(corners, c => Math.Abs(c.X - point.X) * bounds.Width <= 10 && Math.Abs(c.Y - point.Y) * bounds.Height <= 10);
            if (corner >= 0) _anchor = corners[3 - corner];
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
                var p = Normalized(location); var bounds = VideoBounds;
                var left = Math.Abs(p.X - Selection.Left) * bounds.Width <= 10; var right = Math.Abs(p.X - Selection.Right) * bounds.Width <= 10;
                var top = Math.Abs(p.Y - Selection.Top) * bounds.Height <= 10; var bottom = Math.Abs(p.Y - Selection.Bottom) * bounds.Height <= 10;
                Cursor = _drawNew ? System.Windows.Input.Cursors.Cross : (left && top || right && bottom) ? System.Windows.Input.Cursors.SizeNWSE :
                    (right && top || left && bottom) ? System.Windows.Input.Cursors.SizeNESW :
                    p.X > Selection.Left && p.X < Selection.Right && p.Y > Selection.Top && p.Y < Selection.Bottom ? System.Windows.Input.Cursors.SizeAll : System.Windows.Input.Cursors.Cross;
            }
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
        var end = Normalized(location);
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
    protected override void OnLostMouseCapture(MouseEventArgs args) { if (_anchor is not null && _drawNew) CancelDraw(); else _anchor = null; base.OnLostMouseCapture(args); }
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
