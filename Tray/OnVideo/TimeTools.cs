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

// Speed: a taller block is faster. Pull it up or down, slide it, or pull its edges.
internal sealed class SpeedTool(OnVideoLayer layer) : OnVideoTool(layer, EditorTool.Speed)
{
    internal static readonly double[] Rates = [.25, .5, .75, 1, 1.5, 2];
    private enum Part { None, Body, Rate, Slide, Left, Right, New, Seek }
    private static readonly Brush Well = OnVideoLayer.Fill(Color.FromArgb(150, 12, 13, 15)), Block = OnVideoLayer.Fill(OnVideoLayer.Tint(EditorTool.Speed, 205)), Picked = OnVideoLayer.Fill(OnVideoLayer.Tint(EditorTool.Speed, 240)), Ink = OnVideoLayer.Fill(Color.FromRgb(28, 18, 8)), Grip = OnVideoLayer.Fill(Color.FromArgb(130, 0, 0, 0));
    private static readonly Pen Normal = OnVideoLayer.Line(Color.FromArgb(150, 255, 255, 255), 1.5, dashes: [4, 4]);
    private Part _part; private int _index = -1; private SpeedSection? _live, _from; private double _height, _startHeight;
    private Rect Strip => Layer.Strip(132);
    internal override Point Centre => new(Layer.ActualWidth / 2, Strip.Top + 66);
    // Equal steps up the block for each halving or doubling, so 1x sits two thirds up.
    private static double HeightOf(double rate) => .16 + (Math.Log2(rate) + 2) / 3 * .8;
    private static double RateAt(double height) { var rate = Math.Pow(2, (height - .16) / .8 * 3 - 2); return Rates.MinBy(value => Math.Abs(Math.Log2(value) - Math.Log2(Math.Max(.05, rate)))); }
    private (Part Part, int Index) At(Point at)
    {
        var strip = Strip; if (at.Y < strip.Top - 10 || at.Y > strip.Bottom + 10 || at.X < strip.Left - 12 || at.X > strip.Right + 12) return (Part.None, -1);
        for (var i = 0; i < Edits.Speeds.Count; i++)
        {
            var section = Edits.Speeds[i]; double left = Layer.X(strip, section.Start), right = Layer.X(strip, section.End), edge = Math.Min(12, (right - left) / 4);
            if (at.X < left - 8 || at.X > right + 8 || at.Y < strip.Bottom - HeightOf(section.Rate) * strip.Height - 10) continue;
            return (at.X < left + edge ? Part.Left : at.X > right - edge ? Part.Right : Part.Body, i);
        }
        return (Part.New, -1);
    }
    internal override bool Hit(Point at) => At(at).Part != Part.None;
    internal override Cursor? CursorAt(Point at) => At(at).Part switch { Part.Left or Part.Right => Cursors.SizeWE, Part.Body => Cursors.SizeAll, Part.New => Cursors.Cross, _ => null };
    internal override bool Press(Point at)
    {
        (_part, _index) = At(at); if (_part == Part.None) return false;
        if (_index >= 0) { _live = _from = Edits.Speeds[_index]; _height = _startHeight = HeightOf(_from.Rate); Edits.SelectSpeed(_index); }
        else { _live = _from = null; Edits.SeekTo(Layer.Time(Strip, at.X)); }
        return true;
    }
    internal override void Drag(Point at, Vector moved)
    {
        var strip = Strip; var seconds = moved.X / strip.Width * Edits.Duration;
        if (_part == Part.Body) _part = Math.Abs(moved.Y) >= Math.Abs(moved.X) ? Part.Rate : Part.Slide;
        var before = _index > 0 ? Edits.Speeds[_index - 1].End : 0; var after = _index >= 0 && _index + 1 < Edits.Speeds.Count ? Edits.Speeds[_index + 1].Start : Edits.Duration;
        switch (_part)
        {
            case Part.Rate: _height = UiSpring.Rubber(_startHeight - moved.Y / strip.Height, HeightOf(.25), HeightOf(2), .3); _live = _from! with { Rate = RateAt(_height) }; break;
            case Part.Slide: var length = _from!.End - _from.Start; var start = Math.Clamp(_from.Start + seconds, before, Math.Max(before, after - length)); _live = _from with { Start = start, End = start + length }; break;
            case Part.Left: _live = _from! with { Start = Math.Clamp(_from.Start + seconds, before, _from.End - .1) }; break;
            case Part.Right: _live = _from! with { End = Math.Clamp(_from.End + seconds, _from.Start + .1, after) }; break;
            case Part.New:
                var from = Layer.Time(strip, at.X - moved.X); var to = Layer.Time(strip, at.X); var (a, b) = (Math.Min(from, to), Math.Max(from, to));
                // A new block stops at its neighbours.
                a = Math.Max(a, Edits.Speeds.Where(section => section.End <= from).Select(section => section.End).DefaultIfEmpty(0).Max());
                b = Math.Min(b, Edits.Speeds.Where(section => section.Start >= from).Select(section => section.Start).DefaultIfEmpty(Edits.Duration).Min());
                _height = HeightOf(.5); _live = b - a >= .1 ? new SpeedSection(a, b, .5) : null; break;
        }
    }
    internal override void Release(Vector velocity, bool moved)
    {
        var part = _part; var index = _index; var live = _live; _part = Part.None; _index = -1; _live = null;
        if (!moved || live is null) return;
        var strip = Strip; if (!Edits.SetSpeed(index, live)) return;
        if (part == Part.Rate) Fling("h" + index, _height, HeightOf(live.Rate), -velocity.Y / strip.Height, .34, .78);
    }
    internal override void Draw(DrawingContext drawing)
    {
        var strip = Strip; var normal = strip.Bottom - HeightOf(1) * strip.Height;
        drawing.DrawRoundedRectangle(Well, null, strip, 14, 14);
        drawing.DrawLine(Normal, new Point(strip.Left + 34, normal), new Point(strip.Right - 10, normal));
        drawing.DrawText(Layer.Words("1×", 12, Brushes.White), new Point(strip.Left + 10, normal - 9));
        void Draw(SpeedSection section, double height, bool picked)
        {
            double left = Layer.X(strip, section.Start), right = Math.Max(left + 4, Layer.X(strip, section.End)), top = strip.Bottom - height * strip.Height;
            drawing.DrawRoundedRectangle(picked ? Picked : Block, null, new Rect(left, top, right - left, strip.Bottom - top), Math.Min(10, (right - left) / 2), 10);
            if (right - left > 46) { Layer.Centred(drawing, $"{section.Rate:0.##}×", right - left > 80 ? 20 : 14, Ink, new Point((left + right) / 2, top + 20)); foreach (var x in new[] { left + 6, right - 9 }) drawing.DrawRoundedRectangle(Grip, null, new Rect(x, (top + strip.Bottom) / 2 - 10, 3, 20), 1.5, 1.5); }
            else Layer.Label(drawing, $"{section.Rate:0.##}×", new Point((left + right) / 2, top - 16), 12);
        }
        for (var i = 0; i < Edits.Speeds.Count; i++)
        {
            var held = i == _index && _live is not null; var section = held ? _live! : Edits.Speeds[i];
            Draw(section, Ease("h" + i, held && _part == Part.Rate ? _height : HeightOf(section.Rate), held && _part == Part.Rate, .3, .85), held || i == Edits.SelectedSpeed);
        }
        if (_part == Part.New && _live is not null) Draw(_live, HeightOf(_live.Rate), true);
        DrawPlayhead(drawing, strip);
        if (Edits.Speeds.Count == 0 && _live is null) Layer.Label(drawing, "Drag across the moment to slow it down", new Point(Layer.ActualWidth / 2, strip.Top - 22));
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

// Sound effects: throw a sound onto the strip, slide it into place, pull it off to remove it.
internal sealed class SoundsTool(OnVideoLayer layer) : OnVideoTool(layer, EditorTool.Sounds)
{
    private static readonly Brush Red = OnVideoLayer.Fill(OnVideoLayer.Tint(EditorTool.Sounds, 235)), Bright = OnVideoLayer.Fill(Color.FromRgb(246, 141, 141)), Ink = OnVideoLayer.Fill(Color.FromRgb(42, 13, 13)), Drop = OnVideoLayer.Fill(OnVideoLayer.Tint(EditorTool.Sounds, 70));
    private const double Off = 56, Pill = 32;
    private int _index = -1; private double _start, _from, _lift; private bool _seek;
    private double? _target;
    internal Rect Strip => Layer.Strip(54);
    internal override Point Centre => new(Layer.ActualWidth / 2, Strip.Top + 27);
    // A sound held over the video lights the place where it would land.
    internal void Target(double? seconds) { if (_target == seconds) return; _target = seconds; Layer.InvalidateVisual(); }
    internal void Landed(int index, double height, double velocity) => Fling("s" + index, Math.Clamp(height, -400, 400), 0, velocity, .38, .72);
    private Rect Box(Rect strip, int index, double start, double lift)
    {
        var sound = Edits.Sounds[index]; var x = Layer.X(strip, start); var width = Math.Max(Pill, Math.Min(strip.Right - x + Pill / 2, Math.Max(Layer.X(strip, start + sound.Duration) - x, Math.Min(150, Layer.Words(sound.Asset.Name, 13, Ink).Width + 24))));
        return new Rect(x, strip.Top + (strip.Height - Pill) / 2 - lift, width, Pill);
    }
    private int SoundAt(Point at)
    { var strip = Strip; for (var i = Edits.Sounds.Count - 1; i >= 0; i--) { var box = Box(strip, i, Edits.Sounds[i].Start, 0); box.Inflate(4, 6); if (box.Contains(at)) return i; } return -1; }
    internal override bool Hit(Point at) => SoundAt(at) >= 0 || Strip.Contains(at);
    internal override Cursor? CursorAt(Point at) => SoundAt(at) >= 0 ? Cursors.SizeAll : Strip.Contains(at) ? Cursors.Hand : null;
    internal override bool Press(Point at)
    {
        _index = SoundAt(at); _lift = 0; _seek = _index < 0;
        if (_seek) Edits.SeekTo(Layer.Time(Strip, at.X)); else { _start = _from = Edits.Sounds[_index].Start; Edits.SelectSound(_index); }
        return true;
    }
    internal override void Drag(Point at, Vector moved)
    {
        var strip = Strip; if (_seek) { Edits.SeekTo(Layer.Time(strip, at.X)); return; }
        _start = Math.Clamp(_from + moved.X / strip.Width * Edits.Duration, 0, Math.Max(0, Edits.Duration - Edits.Sounds[_index].Duration));
        _lift = Math.Max(0, -moved.Y); if (_lift < Off) _lift *= .45 + .55 * _lift / Off;
    }
    internal override void Release(Vector velocity, bool moved)
    {
        var index = _index; var lift = _lift; var away = lift + UiSpring.Project(-velocity.Y) * .5 > Off && lift > 14; _index = -1; _lift = 0;
        if (_seek || !moved || index < 0) { _seek = false; return; }
        if (away) { Forget("s"); Edits.RemoveSound(index); return; }
        Edits.MoveSound(index, _start); Forget("s");
        var landed = Enumerable.Range(0, Edits.Sounds.Count).FirstOrDefault(i => Math.Abs(Edits.Sounds[i].Start - _start) < .001); Landed(landed, lift, -velocity.Y);
    }
    internal override void Draw(DrawingContext drawing)
    {
        var strip = Strip; DrawFilm(drawing, strip); DrawPlayhead(drawing, strip);
        var lit = Ease("target", _target is null ? 0 : 1, response: .2);
        if (lit > .01) { drawing.PushOpacity(lit); drawing.DrawRoundedRectangle(Drop, OnVideoLayer.Line(OnVideoLayer.Tint(EditorTool.Sounds), 2), Rect.Inflate(strip, 4, 4), 14, 14); drawing.Pop(); }
        if (_target is { } at) { var x = Layer.X(strip, at); drawing.DrawLine(OnVideoLayer.Line(OnVideoLayer.Tint(EditorTool.Sounds), 4, true), new Point(x, strip.Top - 8), new Point(x, strip.Bottom + 8)); Layer.Label(drawing, OnVideoLayer.Clock(at), new Point(x, strip.Top - 26)); }
        for (var i = 0; i < Edits.Sounds.Count; i++)
        {
            var held = i == _index; var lift = held ? _lift : Ease("s" + i, 0); var box = Box(strip, i, held ? _start : Edits.Sounds[i].Start, lift);
            drawing.PushOpacity(held ? 1 - Math.Clamp((lift - Off * .6) / Off, 0, .6) : 1);
            drawing.DrawRoundedRectangle(held || i == Edits.SelectedSound ? Bright : Red, null, box, Pill / 2, Pill / 2);
            var name = Layer.Words(Edits.Sounds[i].Asset.Name, 13, Ink); name.MaxTextWidth = Math.Max(1, box.Width - 20); name.MaxLineCount = 1; name.Trimming = TextTrimming.CharacterEllipsis;
            drawing.DrawText(name, new Point(box.X + 12, box.Y + (Pill - name.Height) / 2)); drawing.Pop();
            if (held) Layer.Label(drawing, lift > Off ? "Release to remove" : OnVideoLayer.Clock(_start), new Point(box.X + box.Width / 2, box.Y - 18));
        }
        if (Edits.Sounds.Count == 0 && _target is null) Layer.Label(drawing, "Throw a sound here", new Point(Layer.ActualWidth / 2, strip.Top - 22));
    }
}
