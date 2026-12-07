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

// Zoom: carry the glass to the moment, and turn its rim for the amount.
internal sealed class ZoomLensTool(OnVideoLayer layer) : OnVideoTool(layer, EditorTool.Zoom)
{
    private const double Rim = 19, Sweep = 270;
    private static readonly Pen RimPen = OnVideoLayer.Line(Color.FromArgb(222, 28, 29, 32), Rim), Tick = OnVideoLayer.Line(Color.FromArgb(150, 255, 255, 255), 1.3), KnobEdge = OnVideoLayer.Line(Color.FromRgb(28, 29, 32), 3);
    private static readonly Brush Violet = OnVideoLayer.Fill(OnVideoLayer.Tint(EditorTool.Zoom)), Black = OnVideoLayer.Fill(Colors.Black);
    private VisualBrush? _glass;
    private bool _moving, _turning; private double _x, _y, _amount, _turned, _lastAngle; private Point _from;
    private double Radius => Math.Clamp(Layer.Picture.Height * .17, 60, 160);
    private OnVideoZoom Now => _moving || _turning ? new(_x, _y, _amount, true) : Edits.Zoom;
    private Point Place(double x, double y) { var picture = Layer.Picture; return new(picture.X + picture.Width * x, picture.Y + picture.Height * y); }
    internal override Point Centre => Place(Value("x", Edits.Zoom.X), Value("y", Edits.Zoom.Y));
    private static double Angle(double amount) => (amount - 1) / 3 * Sweep - Sweep / 2;
    internal static Point OnRim(Point centre, double radius, double degrees) { var turn = (degrees - 90) * Math.PI / 180; return new(centre.X + Math.Cos(turn) * radius, centre.Y + Math.Sin(turn) * radius); }
    internal override void ShownChanged(double shown) { if (shown < .004) _glass = null; }
    internal override bool Hit(Point at) => !Layer.Picture.IsEmpty && !Edits.Playing && (at - Centre).Length <= Radius + Rim + 8;
    // Inside the glass always moves it. Only the rim turns.
    private bool OnTheRim(Point at) => (at - Centre).Length > Radius - 2;
    internal override Cursor? CursorAt(Point at) => Hit(at) ? OnTheRim(at) ? Cursors.Hand : Cursors.SizeAll : null;
    internal override bool Press(Point at)
    {
        var zoom = Edits.Zoom; (_x, _y, _amount) = (Value("x", zoom.X), Value("y", zoom.Y), zoom.Amount); _from = new(_x, _y);
        _turning = OnTheRim(at); _moving = !_turning; _turned = zoom.Amount; _lastAngle = Degrees(at); return true;
    }
    private double Degrees(Point at) { var offset = at - Place(_x, _y); return Math.Atan2(offset.Y, offset.X) * 180 / Math.PI; }
    internal override void Drag(Point at, Vector moved)
    {
        if (_moving)
        {
            var picture = Layer.Picture;
            _x = UiSpring.Rubber(_from.X + moved.X / picture.Width, 0, 1, .4); _y = UiSpring.Rubber(_from.Y + moved.Y / picture.Height, 0, 1, .4); return;
        }
        var angle = Degrees(at); var change = angle - _lastAngle; _lastAngle = angle; if (change > 180) change -= 360; else if (change < -180) change += 360;
        _turned += change / Sweep * 3; _amount = Math.Clamp(Math.Round(UiSpring.Rubber(_turned, 1, 4, 1) * 100) / 100, 1, 4);
    }
    internal override void Release(Vector velocity, bool moved)
    {
        var moving = _moving; _moving = _turning = false; if (!moved) return;
        if (moving)
        {
            var picture = Layer.Picture; double vx = velocity.X / picture.Width, vy = velocity.Y / picture.Height;
            var x = Math.Clamp(_x + UiSpring.Project(vx, .985), 0, 1); var y = Math.Clamp(_y + UiSpring.Project(vy, .985), 0, 1);
            Fling("x", _x, x, vx); Fling("y", _y, y, vy); Edits.SetZoom(x, y, _amount);
        }
        else Edits.SetZoom(Math.Clamp(_x, 0, 1), Math.Clamp(_y, 0, 1), _amount);
    }
    internal override void Draw(DrawingContext drawing)
    {
        var picture = Layer.Picture; if (picture.IsEmpty) return;
        var zoom = Now; var x = Ease("x", zoom.X, _moving); var y = Ease("y", zoom.Y, _moving); var amount = Math.Max(1, Ease("amount", zoom.Amount, _turning, .3));
        var centre = Place(x, y); var radius = Radius; var rim = radius + Rim / 2;
        var away = 1 - Ease("playing", Edits.Playing ? 1 : 0, response: .25); if (away < .01) return;
        drawing.PushOpacity(away);
        if (Layer.Preview.PictureVisual is { } visual)
        {
            if (_glass is null || !ReferenceEquals(_glass.Visual, visual)) _glass = new VisualBrush(visual) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.RelativeToBoundingBox, TileMode = TileMode.None };
            var crop = Layer.Preview.Crop; double across = crop.Right - crop.Left, down = crop.Bottom - crop.Top;
            double width = Math.Min(1, radius * 2 / amount / (picture.Width / across)), height = Math.Min(1, radius * 2 / amount / (picture.Height / down));
            _glass.Viewbox = new Rect(Math.Clamp(crop.Left + Math.Clamp(x, 0, 1) * across - width / 2, 0, 1 - width), Math.Clamp(crop.Top + Math.Clamp(y, 0, 1) * down - height / 2, 0, 1 - height), width, height);
            drawing.DrawEllipse(Black, null, centre, radius + 1, radius + 1); drawing.DrawEllipse(_glass, null, centre, radius, radius);
        }
        drawing.DrawEllipse(null, RimPen, centre, rim, rim);
        for (var degrees = -Sweep / 2; degrees <= Sweep / 2 + .1; degrees += 6.75) drawing.DrawLine(Tick, OnRim(centre, rim - 5, degrees), OnRim(centre, rim + 5, degrees));
        var held = Ease("held", _turning ? 1 : 0, response: .2); var knob = OnRim(centre, rim, Angle(amount)); drawing.DrawEllipse(Violet, KnobEdge, knob, 11 + held * 3, 11 + held * 3);
        Layer.Label(drawing, $"{amount * 100:0}%", new Point(centre.X, centre.Y + radius - 24), 14);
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
        if (!Ready) { if (!picture.IsEmpty) Layer.Label(drawing, "Choose a look to compare it here", new Point(Layer.ActualWidth / 2, picture.Top + 30)); return; }
        var x = picture.X + picture.Width * at; drawing.DrawLine(Shade, new Point(x, picture.Top), new Point(x, picture.Bottom)); drawing.DrawLine(Edge, new Point(x, picture.Top), new Point(x, picture.Bottom));
        var size = 20 + Ease("held", _held ? 1 : 0, response: .2) * 3; var knob = new Point(Math.Clamp(x, picture.Left + 2, picture.Right - 2), picture.Top + picture.Height / 2);
        drawing.DrawEllipse(Brushes.White, Shade, knob, size, size); Layer.Centred(drawing, "", 11, Ink, new Point(knob.X - 7, knob.Y), OnVideoLayer.Icons); Layer.Centred(drawing, "", 11, Ink, new Point(knob.X + 7, knob.Y), OnVideoLayer.Icons);
        if (x - picture.Left > 110) Layer.Label(drawing, "Original", new Point(picture.Left + 54, picture.Top + 26)); if (picture.Right - x > 110) Layer.Label(drawing, Edits.FilterAtPlayhead!, new Point(picture.Right - 54, picture.Top + 26));
    }
}

// Audio: you are in the middle. Bring a sound closer to hear more of it.
internal sealed class AudioOrbitTool(OnVideoLayer layer) : OnVideoTool(layer, EditorTool.Audio)
{
    private static readonly Pen Ring = OnVideoLayer.Line(Color.FromArgb(170, 255, 255, 255), 1.6, dashes: [5, 5]), Faint = OnVideoLayer.Line(Color.FromArgb(60, 255, 255, 255), 1.2);
    private static readonly Brush Ink = OnVideoLayer.Fill(Color.FromRgb(16, 17, 19)), Scrim = OnVideoLayer.Fill(Color.FromArgb(120, 10, 11, 13));
    private readonly Dictionary<int, double> _angles = [];
    private int? _held; private Vector _grab; private double _gain; private Point _at;
    private Point Middle => new(Layer.ActualWidth / 2, Math.Max(80, (Layer.ActualHeight - 70) / 2));
    private double Bubble => Math.Clamp(Layer.ActualHeight * .064, 28, 56);
    private double Far => Math.Max(90, Math.Min(Middle.Y - Bubble - 10, 330));
    private double Near => Bubble * 1.75;
    internal override Point Centre => Middle;
    // 100% is the middle ring. Above it, each equal step inwards doubles the volume.
    internal static double Closeness(double gain) => gain <= 1 ? gain / 2 : .5 + Math.Log2(gain) / 4;
    internal static double GainAt(double closeness) { closeness = Math.Clamp(closeness, 0, 1); return closeness <= .5 ? closeness * 2 : Math.Pow(2, (closeness - .5) * 4); }
    private double AngleOf(int stream, int index, int count) => _angles.TryGetValue(stream, out var angle) ? angle : _angles[stream] = -Math.PI / 2 + (index + .5) * Math.Tau / Math.Max(1, count);
    internal void Reset() { _angles.Clear(); Forget("g"); }
    private Point PlaceOf(OnVideoTrack track, int index, int count, double closeness)
    { var radius = Far - (Far - Near) * closeness; var angle = AngleOf(track.Stream, index, count); return new(Middle.X + Math.Cos(angle) * radius, Middle.Y + Math.Sin(angle) * radius); }
    private int TrackAt(Point at)
    { var tracks = Edits.Tracks; for (var i = tracks.Count - 1; i >= 0; i--) if ((PlaceOf(tracks[i], i, tracks.Count, Value("g" + tracks[i].Stream, Closeness(tracks[i].Gain))) - at).Length <= Bubble + 4) return i; return -1; }
    internal override bool Hit(Point at) => TrackAt(at) >= 0;
    internal override Cursor? CursorAt(Point at) => Hit(at) ? Cursors.SizeAll : null;
    internal override bool Press(Point at)
    {
        var index = TrackAt(at); if (index < 0) return false; var tracks = Edits.Tracks; var track = tracks[index];
        _held = track.Stream; _gain = track.Gain; _at = PlaceOf(track, index, tracks.Count, Value("g" + track.Stream, Closeness(track.Gain))); _grab = at - _at; return true;
    }
    internal override void Drag(Point at, Vector moved)
    {
        if (_held is not { } stream) return;
        var offset = at - _grab - Middle; var radius = offset.Length; if (radius > 4) _angles[stream] = Math.Atan2(offset.Y, offset.X);
        var gain = GainAt((Far - radius) / Math.Max(1, Far - Near));
        // The bubble rests lightly on 100%, the level it was recorded at.
        _gain = Math.Abs(gain - 1) < .05 ? 1 : Math.Round(gain, 2); if (radius >= Far - 3) _gain = 0;
        _at = Middle + offset * (UiSpring.Rubber(radius, Near, Far, 120) / Math.Max(1, radius)); Edits.SetGain(stream, _gain);
    }
    internal override void Release(Vector velocity, bool moved)
    {
        if (_held is not { } stream) return; _held = null; if (!moved) return;
        var offset = _at - Middle; Fling("g" + stream, (Far - offset.Length) / Math.Max(1, Far - Near), Closeness(_gain), 0, .34, .7);
    }
    internal override void Draw(DrawingContext drawing)
    {
        var tracks = Edits.Tracks; if (tracks.Count == 0) return;
        var middle = Middle; var ring = Far - (Far - Near) * .5;
        drawing.DrawEllipse(Scrim, null, middle, Far + Bubble + 4, Far + Bubble + 4); drawing.DrawEllipse(null, Faint, middle, Far, Far); drawing.DrawEllipse(null, Ring, middle, ring, ring);
        Layer.Label(drawing, "100%", new Point(middle.X, middle.Y - ring), 12); Layer.Label(drawing, "Silent", new Point(middle.X, middle.Y - Far), 12);
        drawing.DrawEllipse(Brushes.White, null, middle, Bubble * .78, Bubble * .78); Layer.Centred(drawing, "You", 14, Ink, middle);
        for (var i = 0; i < tracks.Count; i++)
        {
            var track = tracks[i]; var held = _held == track.Stream; var closeness = Ease("g" + track.Stream, Closeness(track.Gain), held);
            var place = held ? _at : PlaceOf(track, i, tracks.Count, closeness); var grown = Ease("b" + track.Stream, held ? 1 : 0, response: .22, damping: .7); var radius = Bubble * (1 + grown * .1);
            var colour = EditorTrackColors.Source(track.Name); var ink = WindowTheme.Readable(colour) == System.Drawing.Color.White || track.Name.Contains("Discord") ? Brushes.White : Ink; drawing.PushOpacity(track.Gain == 0 ? .6 : 1);
            drawing.DrawLine(OnVideoLayer.Line(Color.FromArgb(120, colour.R, colour.G, colour.B), 2), middle + (place - middle) * (Bubble * .78 / Math.Max(1, (place - middle).Length)), place);
            drawing.DrawEllipse(OnVideoLayer.Fill(Color.FromRgb(colour.R, colour.G, colour.B)), null, place, radius, radius);
            var name = Layer.Words(WaveformTimeline.ShortAudioName(track.Name), Math.Max(10.5, radius * .31), ink); name.MaxTextWidth = radius * 1.8; name.MaxLineCount = 1; name.Trimming = TextTrimming.CharacterEllipsis; name.TextAlignment = TextAlignment.Center;
            drawing.DrawText(name, new Point(place.X - radius * .9, place.Y - name.Height - 1)); Layer.Centred(drawing, track.Gain == 0 ? "Muted" : $"{track.Gain * 100:0}%", Math.Max(11, radius * .36), ink, new Point(place.X, place.Y + radius * .28)); drawing.Pop();
        }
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
