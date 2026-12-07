using System.Windows;
using System.Windows.Media;
using InstantReplay.Poc.Encoding;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Cursor = System.Windows.Input.Cursor;
using Cursors = System.Windows.Input.Cursors;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace InstantReplay.Tray;

// Trim: pull either yellow end. The video shows the exact frame being chosen.
internal sealed class TrimTool(OnVideoLayer layer) : OnVideoTool(layer, EditorTool.Trim)
{
    private enum Part { None, Start, End, Window, Seek }
    private const double Handle = 20, Shortest = .1;
    private static readonly Brush Yellow = OnVideoLayer.Fill(OnVideoLayer.Tint(EditorTool.Trim)), Shade = OnVideoLayer.Fill(Color.FromArgb(190, 12, 13, 15)), Mark = OnVideoLayer.Fill(Color.FromArgb(150, 0, 0, 0));
    private Part _part; private double _start, _end, _grab;
    private Rect Strip => Layer.Strip(64);
    internal override Point Centre => new(Layer.ActualWidth / 2, Strip.Top + 32);
    private (double Start, double End) Now => _part is Part.Start or Part.End or Part.Window ? (_start, _end) : Edits.Trim;
    private Part At(Point at)
    {
        var strip = Strip; if (at.Y < strip.Top - 14 || at.Y > strip.Bottom + 14) return Part.None;
        var (start, end) = Now; double left = Layer.X(strip, start), right = Layer.X(strip, end);
        // Each end is held from its own side, so the two never compete.
        if (at.X >= left - Handle - 8 && at.X <= left + Math.Min(8, (right - left) / 2)) return Part.Start;
        if (at.X <= right + Handle + 8 && at.X >= right - Math.Min(8, (right - left) / 2)) return Part.End;
        if (at.X < strip.Left || at.X > strip.Right) return Part.None;
        return at.Y < strip.Top + 7 || at.Y > strip.Bottom - 7 ? at.X > left && at.X < right ? Part.Window : Part.Seek : Part.Seek;
    }
    internal override bool Hit(Point at) => At(at) != Part.None;
    internal override Cursor? CursorAt(Point at) => At(at) switch { Part.Start or Part.End => Cursors.SizeWE, Part.Window => Cursors.SizeAll, Part.Seek => Cursors.Hand, _ => null };
    internal override bool Press(Point at)
    {
        var part = At(at); (_start, _end) = Edits.Trim; _part = part; var strip = Strip;
        _grab = part == Part.End ? at.X - Layer.X(strip, _end) : at.X - Layer.X(strip, _start);
        if (part == Part.Seek) Edits.SeekTo(Layer.Time(strip, at.X));
        else if (part == Part.Start) Edits.SeekTo(_start); else if (part == Part.End) Edits.SeekTo(_end);
        return part != Part.None;
    }
    internal override void Drag(Point at, Vector moved)
    {
        var strip = Strip; var time = Layer.Time(strip, at.X - _grab);
        switch (_part)
        {
            case Part.Start: _start = Math.Clamp(time, 0, Math.Max(0, _end - Shortest)); Edits.SetTrim(_start, _end, false); Edits.SeekTo(_start); break;
            case Part.End: _end = Math.Clamp(time, Math.Min(Edits.Duration, _start + Shortest), Edits.Duration); Edits.SetTrim(_start, _end, false); Edits.SeekTo(_end); break;
            case Part.Window:
                var length = _end - _start; _start = Math.Clamp(time, 0, Edits.Duration - length); _end = _start + length;
                Edits.SetTrim(_start, _end, false); Edits.SeekTo(_start); break;
            case Part.Seek: Edits.SeekTo(Layer.Time(strip, at.X)); break;
        }
    }
    internal override void Release(Vector velocity, bool moved)
    {
        var part = _part; var (start, end) = (_start, _end); _part = Part.None;
        if (moved && part is Part.Start or Part.End or Part.Window && moved) Edits.SetTrim(start, end, true);
    }
    internal override void Draw(DrawingContext drawing)
    {
        var strip = Strip; var duration = Math.Max(.001, Edits.Duration); var (start, end) = Now; var held = _part is Part.Start or Part.End or Part.Window;
        double left = strip.Left + strip.Width * Ease("start", start / duration, held), right = strip.Left + strip.Width * Ease("end", end / duration, held);
        DrawFilm(drawing, strip);
        drawing.PushClip(new RectangleGeometry(strip, 10, 10));
        if (left > strip.Left) drawing.DrawRectangle(Shade, null, new Rect(strip.Left, strip.Top, left - strip.Left, strip.Height));
        if (right < strip.Right) drawing.DrawRectangle(Shade, null, new Rect(right, strip.Top, strip.Right - right, strip.Height));
        drawing.Pop();
        drawing.DrawRectangle(Yellow, null, new Rect(left - 1, strip.Top - 4, Math.Max(2, right - left + 2), 4)); drawing.DrawRectangle(Yellow, null, new Rect(left - 1, strip.Bottom, Math.Max(2, right - left + 2), 4));
        void End(double x, int side, double grown)
        {
            var width = Handle + grown * 4; var box = side < 0 ? new Rect(x - width, strip.Top - 4 - grown * 3, width, strip.Height + 8 + grown * 6) : new Rect(x, strip.Top - 4 - grown * 3, width, strip.Height + 8 + grown * 6);
            var shape = new StreamGeometry(); const double r = 9;
            using (var path = shape.Open())
            {
                double inner = side < 0 ? box.Right : box.Left, outer = side < 0 ? box.Left : box.Right, turn = side < 0 ? r : -r;
                path.BeginFigure(new Point(inner, box.Top), true, true); path.LineTo(new Point(outer + turn, box.Top), false, false);
                path.QuadraticBezierTo(new Point(outer, box.Top), new Point(outer, box.Top + r), false, false); path.LineTo(new Point(outer, box.Bottom - r), false, false);
                path.QuadraticBezierTo(new Point(outer, box.Bottom), new Point(outer + turn, box.Bottom), false, false); path.LineTo(new Point(inner, box.Bottom), false, false);
            }
            drawing.DrawGeometry(Yellow, null, shape); drawing.DrawRoundedRectangle(Mark, null, new Rect(box.X + box.Width / 2 - 1.5, strip.Top + strip.Height / 2 - 11, 3, 22), 1.5, 1.5);
        }
        End(left, -1, Ease("startHeld", _part == Part.Start ? 1 : 0, response: .22)); End(right, 1, Ease("endHeld", _part == Part.End ? 1 : 0, response: .22));
        if (_part is not (Part.Start or Part.End)) DrawPlayhead(drawing, strip);
        if (_part == Part.Start) Layer.Label(drawing, OnVideoLayer.Clock(start), new Point(left - Handle / 2, strip.Top - 24));
        else if (_part == Part.End) Layer.Label(drawing, OnVideoLayer.Clock(end), new Point(right + Handle / 2, strip.Top - 24));
        else Layer.Label(drawing, $"{end - start:0.0} s", new Point((left + right) / 2, strip.Top - 24));
    }
}


// Highlights: click to drop a pin, drag to move it, pull it off the strip to remove it.
internal sealed class PinsTool(OnVideoLayer layer) : OnVideoTool(layer, EditorTool.Highlights)
{
    private static readonly Brush Gold = OnVideoLayer.Fill(OnVideoLayer.Tint(EditorTool.Highlights)), Halo = OnVideoLayer.Fill(OnVideoLayer.Tint(EditorTool.Highlights, 80)), Ink = OnVideoLayer.Fill(Color.FromRgb(35, 26, 14));
    private static readonly Pen Stem = OnVideoLayer.Line(OnVideoLayer.Tint(EditorTool.Highlights), 3, true);
    private const double Off = 58;
    private int _index = -1; private double _time, _from, _lift; private bool _new;
    private Rect Strip => Layer.Strip(54);
    internal override Point Centre => new(Layer.ActualWidth / 2, Strip.Top + 27);
    private int PinAt(Point at)
    {
        var strip = Strip; if (at.Y < strip.Top - 42 || at.Y > strip.Bottom + 8) return -1;
        var reach = at.Y < strip.Top - 4 ? 18 : 9; var best = -1; var near = double.MaxValue;
        for (var i = 0; i < Edits.Markers.Count; i++) { var gap = Math.Abs(Layer.X(strip, Edits.Markers[i].Seconds) - at.X); if (gap <= reach && gap < near) { near = gap; best = i; } }
        return best;
    }
    internal override bool Hit(Point at) { var strip = Strip; return PinAt(at) >= 0 || strip.Contains(at); }
    internal override Cursor? CursorAt(Point at) => PinAt(at) >= 0 ? Cursors.SizeAll : Strip.Contains(at) ? Cursors.Hand : null;
    internal override bool Press(Point at)
    {
        _index = PinAt(at); _lift = 0; _new = _index < 0;
        _time = _from = _new ? Layer.Time(Strip, at.X) : Edits.Markers[_index].Seconds; Edits.SeekTo(_time); return true;
    }
    internal override void Drag(Point at, Vector moved)
    {
        var strip = Strip; _time = Math.Clamp(_from + moved.X / strip.Width * Edits.Duration, 0, Edits.Duration);
        // The pin resists at first, then comes away with the hand.
        _lift = _new ? 0 : Math.Max(0, -moved.Y); if (_lift < Off) _lift *= .45 + .55 * _lift / Off;
        Edits.SeekTo(_time);
    }
    internal override void Release(Vector velocity, bool moved)
    {
        var index = _index; var isNew = _new; var time = Math.Round(_time, 3); var away = !isNew && _lift + UiSpring.Project(-velocity.Y) * .5 > Off && _lift > 14; var lift = _lift;
        _index = -1; _new = false; _lift = 0;
        var markers = Edits.Markers.ToList();
        if (away) { markers.RemoveAt(index); Forget("p"); Edits.SetMarkers(markers.ToArray(), -1); return; }
        if (!isNew && !moved) { Edits.SetMarkers(markers.ToArray(), index); return; }
        var marker = isNew ? new ClipMarker(time) : markers[index] with { Seconds = time };
        if (isNew) markers.Add(marker); else markers[index] = marker;
        var ordered = markers.OrderBy(value => value.Seconds).ToArray(); var at = Array.FindIndex(ordered, value => ReferenceEquals(value, marker));
        Edits.SetMarkers(ordered, at); Forget("p");
        Fling("p" + at, isNew ? -34 : lift, 0, isNew ? 0 : -velocity.Y, .32, .62);
    }
    internal override void Draw(DrawingContext drawing)
    {
        var strip = Strip; DrawFilm(drawing, strip); DrawPlayhead(drawing, strip);
        void Pin(double seconds, double lift, bool picked)
        {
            var x = Layer.X(strip, seconds); var y = strip.Top - 18 - lift; var gone = Math.Clamp((lift - Off * .6) / Off, 0, .65);
            drawing.PushOpacity(1 - gone); drawing.DrawLine(Stem, new Point(x, y + 10), new Point(x, strip.Bottom - 4 - lift));
            if (picked) drawing.DrawEllipse(Halo, null, new Point(x, y), 19, 19);
            drawing.DrawEllipse(Gold, null, new Point(x, y), 14, 14); Layer.Centred(drawing, "", 13, Ink, new Point(x, y), OnVideoLayer.Icons); drawing.Pop();
        }
        for (var i = 0; i < Edits.Markers.Count; i++) if (i != _index) Pin(Edits.Markers[i].Seconds, Ease("p" + i, 0), i == Edits.SelectedMarker);
        if (_index >= 0 || _new)
        {
            Pin(_time, _lift, true);
            Layer.Label(drawing, _lift > Off ? "Release to remove" : OnVideoLayer.Clock(_time), new Point(Layer.X(strip, _time), strip.Top - 50 - _lift));
        }
        else if (Edits.Markers.Count == 0) Layer.Label(drawing, "Click the strip to pin a moment", new Point(Layer.ActualWidth / 2, strip.Top - 22));
    }
}

// Sound effects: the video only answers while a sound is held over it.
internal sealed class SoundDropTool(OnVideoLayer layer) : OnVideoTool(layer, EditorTool.Sounds)
{
    private static readonly Brush Glow = OnVideoLayer.Fill(OnVideoLayer.Tint(EditorTool.Sounds, 46));
    private static readonly Pen Edge = OnVideoLayer.Line(OnVideoLayer.Tint(EditorTool.Sounds), 3);
    private bool _over;
    internal void Over(bool over) { if (_over == over) return; _over = over; Layer.InvalidateVisual(); }
    internal override bool Hit(Point at) => false;
    internal override bool Press(Point at) => false;
    internal override void Drag(Point at, Vector moved) { }
    internal override void Release(Vector velocity, bool moved) { }
    internal override void Draw(DrawingContext drawing)
    {
        var lit = Ease("over", _over ? 1 : 0, response: .22); var picture = Layer.Picture; if (lit < .01 || picture.IsEmpty) return;
        drawing.PushOpacity(lit); drawing.DrawRoundedRectangle(Glow, Edge, Rect.Inflate(picture, -6, -6), 12, 12);
        Layer.Label(drawing, $"Drop to play it at {OnVideoLayer.Clock(Edits.Position)}", new Point(picture.X + picture.Width / 2, picture.Y + picture.Height / 2), 16); drawing.Pop();
    }
}
