using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Cursor = System.Windows.Input.Cursor;
using Cursors = System.Windows.Input.Cursors;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace InstantReplay.Tray;

// Zoom: the frame is what the viewer will see. Move it, or pull a corner.
internal sealed class ZoomFrameTool(OnVideoLayer layer) : OnVideoTool(layer, EditorTool.Zoom)
{
    private const double Reach = 24, Arm = 26;
    private static readonly Brush Dim = OnVideoLayer.Fill(Color.FromArgb(135, 8, 9, 11));
    private static readonly Pen Line = OnVideoLayer.Line(Colors.White, 2), Waiting = OnVideoLayer.Line(Color.FromArgb(220, 255, 255, 255), 2, dashes: [5, 4]), Thirds = OnVideoLayer.Line(Color.FromArgb(90, 255, 255, 255), 1);
    private static readonly Pen Corner = OnVideoLayer.Line(Colors.White, 5, true), CornerShade = OnVideoLayer.Line(Color.FromArgb(90, 0, 0, 0), 8, true);
    private int _part; // 0 nothing, 1 the frame, 2 to 5 a corner.
    private double _x, _y, _size; private Point _from, _fixed; private Vector _grab;
    private OnVideoZoom Now => _part != 0 ? new(_x, _y, 1 / _size, true) : Edits.Zoom;
    // The exported zoom never shows past the edge of the picture, so neither does the frame.
    private static double Keep(double middle, double size) => Math.Clamp(middle, size / 2, 1 - size / 2);
    private Rect Frame(double x, double y, double size)
    { var picture = Layer.Picture; return new(picture.X + picture.Width * (x - size / 2), picture.Y + picture.Height * (y - size / 2), picture.Width * size, picture.Height * size); }
    private Rect Resting() { var zoom = Edits.Zoom; var size = 1 / Math.Max(1, zoom.Amount); return Frame(Keep(zoom.X, size), Keep(zoom.Y, size), size); }
    private static Point CornerOf(Rect frame, int part) => new(part is 2 or 4 ? frame.Left : frame.Right, part is 2 or 3 ? frame.Top : frame.Bottom);
    internal Rect FrameNow => Resting();
    internal override Point Centre { get { var frame = Layer.Picture.IsEmpty ? new Rect(0, 0, Layer.ActualWidth, Layer.ActualHeight) : Resting(); return new(frame.X + frame.Width / 2, frame.Y + frame.Height / 2); } }
    private int At(Point at)
    {
        if (Layer.Picture.IsEmpty || Edits.Playing) return 0;
        var frame = Resting(); for (var part = 2; part <= 5; part++) if ((at - CornerOf(frame, part)).Length <= Reach) return part;
        return frame.Contains(at) ? 1 : 0;
    }
    internal override bool Hit(Point at) => At(at) != 0;
    internal override Cursor? CursorAt(Point at) => At(at) switch { 1 => Cursors.SizeAll, 2 or 5 => Cursors.SizeNWSE, 3 or 4 => Cursors.SizeNESW, _ => null };
    internal override bool Press(Point at)
    {
        var part = At(at); if (part == 0) return false;
        var zoom = Edits.Zoom; _size = 1 / Math.Max(1, zoom.Amount); _x = Keep(zoom.X, _size); _y = Keep(zoom.Y, _size); _from = new(_x, _y); _part = part;
        if (part > 1) { var frame = Frame(_x, _y, _size); _fixed = CornerOf(frame, 7 - part); _grab = CornerOf(frame, part) - at; }
        return true;
    }
    internal override void Drag(Point at, Vector moved)
    {
        var picture = Layer.Picture; if (picture.IsEmpty) return;
        if (_part == 1)
        {
            _x = UiSpring.Rubber(_from.X + moved.X / picture.Width, _size / 2, 1 - _size / 2, .25); _y = UiSpring.Rubber(_from.Y + moved.Y / picture.Height, _size / 2, 1 - _size / 2, .25); return;
        }
        // The opposite corner stays where it is until the frame meets the edge of the picture.
        int across = _part is 2 or 4 ? -1 : 1, down = _part is 2 or 3 ? -1 : 1; var pull = at + _grab - _fixed;
        var size = Math.Clamp((pull.X * across / picture.Width + pull.Y * down / picture.Height) / 2, .25, 1); size = 1 / (Math.Round(100 / size) / 100);
        _size = size; _x = Keep((_fixed.X - picture.X) / picture.Width + across * size / 2, size); _y = Keep((_fixed.Y - picture.Y) / picture.Height + down * size / 2, size);
    }
    internal override void Release(Vector velocity, bool moved)
    {
        var part = _part; _part = 0; if (!moved || part == 0) return;
        double x = Keep(_x, _size), y = Keep(_y, _size);
        if (part == 1) { Fling("x", _x, x, 0, .3, 1); Fling("y", _y, y, 0, .3, 1); }
        Edits.SetZoom(x, y, Math.Clamp(1 / _size, 1, 4));
    }
    internal override void Draw(DrawingContext drawing)
    {
        var picture = Layer.Picture; if (picture.IsEmpty) return;
        var zoom = Now; var held = _part != 0; var target = 1 / Math.Max(1, zoom.Amount);
        var size = Ease("size", target, held, .3); var x = Ease("x", held ? _x : Keep(zoom.X, target), held, .3); var y = Ease("y", held ? _y : Keep(zoom.Y, target), held, .3);
        var away = 1 - Ease("playing", Edits.Playing ? 1 : 0, response: .25); if (away < .01) return;
        var frame = Frame(x, y, size); drawing.PushOpacity(away); drawing.PushClip(new RectangleGeometry(Rect.Inflate(picture, 6, 6)));
        drawing.DrawGeometry(Dim, null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(picture), new RectangleGeometry(frame)));
        var grid = Ease("grid", held ? 1 : 0, response: .2);
        if (grid > .01)
        {
            drawing.PushOpacity(grid);
            for (var i = 1; i < 3; i++) { drawing.DrawLine(Thirds, new(frame.X + frame.Width * i / 3, frame.Top), new(frame.X + frame.Width * i / 3, frame.Bottom)); drawing.DrawLine(Thirds, new(frame.Left, frame.Y + frame.Height * i / 3), new(frame.Right, frame.Y + frame.Height * i / 3)); }
            drawing.Pop();
        }
        drawing.DrawRectangle(null, zoom.Exists ? Line : Waiting, frame);
        var arm = Math.Min(Arm, Math.Min(frame.Width, frame.Height) / 3);
        foreach (var pen in new[] { CornerShade, Corner })
            for (var part = 2; part <= 5; part++)
            { var at = CornerOf(frame, part); drawing.DrawLine(pen, at, new(at.X + (part is 2 or 4 ? arm : -arm), at.Y)); drawing.DrawLine(pen, at, new(at.X, at.Y + (part is 2 or 3 ? arm : -arm))); }
        drawing.Pop();
        Layer.Label(drawing, zoom.Exists ? $"{100 / size:0}%" : "Move this frame to zoom in here", new Point(frame.X + frame.Width / 2, frame.Top + Layer.Steady(26)), 14);
        drawing.Pop();
    }
}
// Filters: wipe between the original picture and the look.
internal sealed class FilterWipeTool(OnVideoLayer layer) : OnVideoTool(layer, EditorTool.Filters)
{
    private static readonly Pen Edge = OnVideoLayer.Line(Colors.White, 3), Shade = OnVideoLayer.Line(Color.FromArgb(70, 0, 0, 0), 6);
    private static readonly Brush Ink = OnVideoLayer.Fill(Color.FromRgb(34, 34, 36));
    private double _at = .5, _from; private bool _held;
    private bool Ready => Edits.FilterAtPlayhead is not null && !Layer.Picture.IsEmpty;
    internal override void Opening() { _at = .5; Fling("wipe", 0, .5, 0, .5, 1); }
    internal override void ShownChanged(double shown) { if (shown < .004) Layer.Preview.FilterWipe = 0; }
    private double Line => Layer.Picture.X + Layer.Picture.Width * Value("wipe", _at);
    internal override bool Hit(Point at) => Ready && Math.Abs(at.X - Line) < 24 && at.Y > Layer.Picture.Top && at.Y < Layer.Picture.Bottom;
    internal override Cursor? CursorAt(Point at) => Hit(at) ? Cursors.SizeWE : null;
    internal override bool Press(Point at) { _held = true; _from = _at = Value("wipe", _at); return true; }
    internal override void Drag(Point at, Vector moved) => _at = Math.Clamp(_from + moved.X / Layer.Picture.Width, 0, 1);
    internal override void Release(Vector velocity, bool moved)
    {
        _held = false; if (!moved) return; var speed = velocity.X / Layer.Picture.Width; var target = Math.Clamp(_at + UiSpring.Project(speed, .985), 0, 1);
        Fling("wipe", _at, target, speed, .4, 1); _at = target;
    }
    internal override void Draw(DrawingContext drawing)
    {
        var at = Math.Clamp(Ease("wipe", _at, _held), 0, 1); var picture = Layer.Picture;
        // The picture behind a crop is wider than what shows, so convert to the whole frame.
        var crop = Layer.Preview.Crop; Layer.Preview.FilterWipe = Ready && Layer.Active == this ? crop.Left + at * (crop.Right - crop.Left) : 0;
        if (!Ready) { if (!picture.IsEmpty) Layer.Label(drawing, "Choose a look to compare it here", new Point(Layer.ActualWidth / 2, picture.Top + Layer.Steady(30))); return; }
        var x = picture.X + picture.Width * at; drawing.DrawLine(Shade, new Point(x, picture.Top), new Point(x, picture.Bottom)); drawing.DrawLine(Edge, new Point(x, picture.Top), new Point(x, picture.Bottom));
        var size = 20 + Ease("held", _held ? 1 : 0, response: .2) * 3; var knob = new Point(Math.Clamp(x, picture.Left + 2, picture.Right - 2), picture.Top + picture.Height / 2);
        drawing.DrawEllipse(Brushes.White, Shade, knob, size, size); Layer.Centred(drawing, "", 11, Ink, new Point(knob.X - 7, knob.Y), OnVideoLayer.Icons); Layer.Centred(drawing, "", 11, Ink, new Point(knob.X + 7, knob.Y), OnVideoLayer.Icons);
        if (x - picture.Left > 110) Layer.Label(drawing, "Original", new Point(picture.Left + 54, picture.Top + 26)); if (picture.Right - x > 110) Layer.Label(drawing, Edits.FilterAtPlayhead!, new Point(picture.Right - 54, picture.Top + 26));
    }
}

// Captions: drag the caption itself. It rests at the bottom, the middle or the top.
internal sealed class CaptionTool(OnVideoLayer layer) : OnVideoTool(layer, EditorTool.Captions)
{
    private static readonly double[] Rests = [0, .5, 1];
    private static readonly Pen Guide = OnVideoLayer.Line(OnVideoLayer.Tint(EditorTool.Captions), 2);
    private static readonly Pen Outline = OnVideoLayer.Line(OnVideoLayer.Tint(EditorTool.Captions, 220), 2);
    private bool _held; private double _place, _from;
    internal override void Opening() => Forget("place");
    internal override void ShownChanged(double shown) { if (shown < .004 && Layer.Active != this) Layer.Preview.ShowCaptionAt(Edits.CaptionPlace); }
    internal override bool Hit(Point at) { var box = Layer.Preview.CaptionArea; box.Inflate(6, 6); return !box.IsEmpty && box.Contains(at); }
    internal override Cursor? CursorAt(Point at) => Hit(at) ? Cursors.SizeNS : null;
    internal override bool Press(Point at) { _held = true; _from = _place = Value("place", Edits.CaptionPlace); return true; }
    internal override void Drag(Point at, Vector moved)
    {
        var range = Math.Max(1, Layer.Preview.CaptionTravel); var place = UiSpring.Rubber(_from + moved.Y / range, 0, 1, .25);
        foreach (var rest in Rests) if (Math.Abs(place - rest) * range < 7) place = rest;
        _place = place;
    }
    internal override void Release(Vector velocity, bool moved)
    {
        _held = false; if (!moved) return; var range = Math.Max(1, Layer.Preview.CaptionTravel); var speed = velocity.Y / range; var target = Math.Clamp(_place + UiSpring.Project(speed, .985), 0, 1);
        foreach (var rest in Rests) if (Math.Abs(target - rest) < .07) target = rest;
        Fling("place", _place, target, speed); Edits.SetCaptionPlace(target, true);
    }
    internal override void Draw(DrawingContext drawing)
    {
        var place = Ease("place", _held ? _place : Edits.CaptionPlace, _held); if (Layer.Preview.CaptionPlace != place) Layer.Preview.ShowCaptionAt(place);
        var box = Layer.Preview.CaptionArea; if (box.IsEmpty) return; var picture = Layer.Picture;
        var lit = Ease("guide", _held && Rests.Contains(_place) ? 1 : 0, response: .16);
        if (lit > .01) { drawing.PushOpacity(lit); var y = box.Y + box.Height / 2; drawing.DrawLine(Guide, new Point(picture.Left, y), new Point(box.Left - 8, y)); drawing.DrawLine(Guide, new Point(box.Right + 8, y), new Point(picture.Right, y)); drawing.Pop(); }
        drawing.DrawRoundedRectangle(null, Outline, Rect.Inflate(box, 3, 3), 11, 11);
    }
}
