using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using InstantReplay.Poc.Encoding;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Cursor = System.Windows.Input.Cursor;
using Cursors = System.Windows.Input.Cursors;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace InstantReplay.Tray;

// Parts of a box: 1 is the inside, 2 to 5 are the corners from the top left to the bottom right.
internal abstract class BoxTool(OnVideoLayer layer, EditorTool tool) : OnVideoTool(layer, tool)
{
    private static readonly Brush Knob = OnVideoLayer.Fill(Colors.White);
    private static readonly Pen KnobEdge = OnVideoLayer.Line(Color.FromArgb(110, 0, 0, 0), 1);
    protected static Point CornerOf(Rect box, int part) => new(part is 2 or 4 ? box.Left : box.Right, part is 2 or 3 ? box.Top : box.Bottom);
    // Corners reach outwards, so even a tiny box can still be moved from its middle.
    protected static int PartAt(Rect box, Point at, bool corners)
    {
        if (box.IsEmpty) return 0;
        if (corners)
        {
            var inner = Math.Min(12, Math.Min(box.Width, box.Height) / 4);
            for (var part = 5; part >= 2; part--)
            {
                var corner = CornerOf(box, part); double outX = (at.X - corner.X) * (part is 2 or 4 ? -1 : 1), outY = (at.Y - corner.Y) * (part is 2 or 3 ? -1 : 1);
                if (outX >= -inner && outX <= 16 && outY >= -inner && outY <= 16) return part;
            }
        }
        return box.Contains(at) ? 1 : 0;
    }
    protected static Cursor CursorOf(int part) => part switch { 2 or 5 => Cursors.SizeNWSE, 3 or 4 => Cursors.SizeNESW, _ => Cursors.SizeAll };
    protected void DrawCorners(DrawingContext drawing, Rect box)
    { var size = Layer.Steady(5.5); for (var part = 2; part <= 5; part++) drawing.DrawEllipse(Knob, KnobEdge, CornerOf(box, part), size, size); }
}

// Draw a box over something to hide it. Move it, or pull its corners.
internal sealed class BlurTool(OnVideoLayer layer) : BoxTool(layer, EditorTool.Blur)
{
    private static readonly Pen Chosen = OnVideoLayer.Line(Colors.White, 2), Other = OnVideoLayer.Line(Color.FromArgb(170, 255, 255, 255), 1.5, dashes: [4, 3]), Shade = OnVideoLayer.Line(Color.FromArgb(110, 0, 0, 0), 4);
    private const int Drawing = 6;
    private int _part, _index = -1; private VideoCrop _from = new(), _area = new(); private Point _start, _fixed; private Vector _grab;

    // The box is kept on the recorded picture, which can be larger than the part shown.
    internal Rect Box(VideoCrop area)
    {
        var picture = Layer.Picture; if (picture.IsEmpty) return Rect.Empty; var crop = Layer.Preview.Crop; double wide = picture.Width / (crop.Right - crop.Left), high = picture.Height / (crop.Bottom - crop.Top);
        return new(picture.X + (area.Left - crop.Left) * wide, picture.Y + (area.Top - crop.Top) * high, Math.Max(0, area.Right - area.Left) * wide, Math.Max(0, area.Bottom - area.Top) * high);
    }
    private Point Source(Point at)
    {
        var picture = Layer.Picture; var crop = Layer.Preview.Crop;
        return new(crop.Left + (at.X - picture.X) / picture.Width * (crop.Right - crop.Left), crop.Top + (at.Y - picture.Y) / picture.Height * (crop.Bottom - crop.Top));
    }
    private IEnumerable<int> Here() { var at = Edits.Position; for (var i = Edits.Blurs.Count - 1; i >= 0; i--) if (Edits.Blurs[i].Covers(at)) yield return i; }
    private (int Index, int Part) At(Point at)
    {
        if (Layer.Picture.IsEmpty || Edits.Playing) return (-1, 0);
        var here = Here().ToArray(); var chosen = Edits.SelectedBlur;
        if (here.Contains(chosen) && PartAt(Box(Edits.Blurs[chosen].Area), at, true) is > 0 and var part) return (chosen, part);
        foreach (var i in here) if (PartAt(Box(Edits.Blurs[i].Area), at, false) > 0) return (i, 1);
        return Layer.Picture.Contains(at) ? (-1, Drawing) : (-1, 0);
    }
    internal override bool Hit(Point at) => At(at).Part != 0;
    internal override Cursor? CursorAt(Point at) => At(at).Part switch { 0 => null, Drawing => Cursors.Cross, var part => CursorOf(part) };
    internal override bool Press(Point at)
    {
        (_index, _part) = At(at); if (_part == 0) return false; _start = at;
        if (_index >= 0)
        {
            if (Edits.SelectedBlur != _index) Edits.ChooseOverlay(EditorTool.Blur, _index);
            _from = _area = Edits.Blurs[_index].Area; var box = Box(_from);
            if (_part > 1) { _fixed = CornerOf(box, 7 - _part); _grab = CornerOf(box, _part) - at; }
        }
        else { _fixed = at; _grab = default; _area = new(); }
        return true;
    }
    internal override void Drag(Point at, Vector moved)
    {
        if (_part == 0 || Layer.Picture.IsEmpty) return;
        if (_part == 1)
        {
            var by = Source(at) - Source(_start); double width = _from.Right - _from.Left, height = _from.Bottom - _from.Top;
            var left = Math.Clamp(_from.Left + by.X, 0, 1 - width); var top = Math.Clamp(_from.Top + by.Y, 0, 1 - height); _area = new(left, top, Math.Min(1, left + width), Math.Min(1, top + height));
        }
        else
        {
            // Pulling a corner past the opposite one turns the box over.
            var a = Source(_fixed); var b = Source(at + _grab);
            double left = Math.Clamp(Math.Min(a.X, b.X), 0, 1), right = Math.Clamp(Math.Max(a.X, b.X), 0, 1), top = Math.Clamp(Math.Min(a.Y, b.Y), 0, 1), bottom = Math.Clamp(Math.Max(a.Y, b.Y), 0, 1);
            const double least = BlurSection.SmallestSide;
            if (right - left < least) { left = Math.Min(left, 1 - least); right = left + least; }
            if (bottom - top < least) { top = Math.Min(top, 1 - least); bottom = top + least; }
            _area = new(left, top, right, bottom);
        }
        var shown = Edits.Blurs.ToList(); if (_index >= 0) shown[_index] = shown[_index] with { Area = _area }; else shown.Add(new(0, Edits.Duration, _area, Edits.NextBlur));
        Layer.Preview.SetOverlays(Edits.Texts, shown);
    }
    internal override void Release(Vector velocity, bool moved)
    {
        var (part, index) = (_part, _index); _part = 0; _index = -1; if (part == 0) return;
        if (!moved) { if (part == Drawing) Edits.ChooseOverlay(EditorTool.Blur, -1); return; }
        var box = Box(_area);
        // A slip of the hand is not a box.
        if (part == Drawing && (box.Width < 6 || box.Height < 6)) { Layer.Preview.SetOverlays(Edits.Texts, Edits.Blurs); return; }
        Edits.ChangeBlur(index, _area);
    }
    internal override void Draw(DrawingContext drawing)
    {
        var picture = Layer.Picture; if (picture.IsEmpty) return;
        var away = 1 - Ease("playing", Edits.Playing ? 1 : 0, response: .25); if (away < .01) return;
        var here = Here().ToArray(); drawing.PushOpacity(away); drawing.PushClip(new RectangleGeometry(Rect.Inflate(picture, 8, 8)));
        foreach (var i in here.Reverse())
        {
            var held = i == _index && _part is > 0 and < Drawing; var chosen = i == Edits.SelectedBlur; var box = Box(held ? _area : Edits.Blurs[i].Area); if (box.IsEmpty) continue;
            if (chosen) { drawing.DrawRectangle(null, Shade, box); drawing.DrawRectangle(null, Chosen, box); DrawCorners(drawing, box); } else drawing.DrawRectangle(null, Other, box);
        }
        if (_part == Drawing && _area != new VideoCrop()) { var box = Box(_area); drawing.DrawRectangle(null, Shade, box); drawing.DrawRectangle(null, Chosen, box); }
        drawing.Pop();
        var hint = Ease("hint", here.Length == 0 && _part == 0 ? 1 : 0, response: .25);
        if (hint > .01) { drawing.PushOpacity(hint); Layer.Label(drawing, "Drag a box over what you want to hide", new Point(picture.X + picture.Width / 2, picture.Top + Layer.Steady(30)), 14); drawing.Pop(); }
        drawing.Pop();
    }
}

// Words are moved and sized where they will be seen.
internal sealed class TextTool(OnVideoLayer layer) : BoxTool(layer, EditorTool.Text)
{
    private static readonly Pen Chosen = OnVideoLayer.Line(Colors.White, 2), Other = OnVideoLayer.Line(Color.FromArgb(120, 255, 255, 255), 1.5, dashes: [4, 3]), Shade = OnVideoLayer.Line(Color.FromArgb(90, 0, 0, 0), 4);
    private static readonly Pen Guide = OnVideoLayer.Line(OnVideoLayer.Tint(EditorTool.Text), 1.5);
    private int _part, _index = -1; private TextSection? _text; private TextSection _from = null!; private Point _middle; private double _reach; private bool _again, _centreX, _centreY;

    private Rect Frame => Layer.Preview.TextFrame;
    private IEnumerable<int> Here() { var at = Edits.Position; for (var i = Edits.Texts.Count - 1; i >= 0; i--) if (at >= Edits.Texts[i].Start - .001 && at <= Edits.Texts[i].End + .001) yield return i; }
    private (int Index, int Part) At(Point at)
    {
        if (Frame.IsEmpty || Edits.Playing) return (-1, 0);
        var here = Here().ToArray(); var chosen = Edits.SelectedText;
        if (here.Contains(chosen) && PartAt(TextPainter.Bounds(Edits.Texts[chosen], Frame), at, true) is > 0 and var part) return (chosen, part);
        foreach (var i in here) if (PartAt(TextPainter.Bounds(Edits.Texts[i], Frame), at, false) > 0) return (i, 1);
        // Pressing beside the chosen words lets them go.
        return chosen >= 0 && Frame.Contains(at) ? (-1, 6) : (-1, 0);
    }
    internal override bool Hit(Point at) => At(at).Part != 0;
    internal override Cursor? CursorAt(Point at) => At(at).Part switch { 0 => null, 6 => Cursors.Arrow, var part => CursorOf(part) };
    private static Point Middle(Rect box) => new(box.X + box.Width / 2, box.Y + box.Height / 2);
    internal override bool Press(Point at)
    {
        (_index, _part) = At(at); if (_part == 0) return false; if (_index < 0) return true;
        _again = Edits.SelectedText == _index; if (!_again) Edits.ChooseOverlay(EditorTool.Text, _index);
        _from = _text = Edits.Texts[_index]; _middle = Middle(TextPainter.Bounds(_from, Frame)); _reach = Math.Max(8, (at - _middle).Length); return true;
    }
    internal override void Drag(Point at, Vector moved)
    {
        var frame = Frame; if (_index < 0 || frame.IsEmpty) return;
        if (_part == 1)
        {
            double x = _middle.X + moved.X, y = _middle.Y + moved.Y; _centreX = Math.Abs(x - frame.X - frame.Width / 2) < 7; _centreY = Math.Abs(y - frame.Y - frame.Height / 2) < 7;
            _text = _from with { X = _centreX ? .5 : Math.Clamp((x - frame.X) / frame.Width, 0, 1), Y = _centreY ? .5 : Math.Clamp((y - frame.Y) / frame.Height, 0, 1) };
        }
        else _text = _from with { Size = Math.Clamp(_from.Size * (at - _middle).Length / _reach, TextSection.SmallestSize, TextSection.LargestSize) };
        var shown = Edits.Texts.ToArray(); shown[_index] = _text; Layer.Preview.SetOverlays(shown, Edits.Blurs);
    }
    internal override void Release(Vector velocity, bool moved)
    {
        var (part, index, text) = (_part, _index, _text); _part = 0; _index = -1; _text = null; _centreX = _centreY = false; if (part == 0) return;
        if (index < 0) { Edits.ChooseOverlay(EditorTool.Text, -1); return; }
        if (!moved) { if (part == 1 && _again) Edits.TypeText(); return; }
        // Keep the place where the words are, not where the hand went past the edge.
        var frame = Frame; var middle = Middle(TextPainter.Bounds(text!, frame));
        Edits.ChangeText(index, text! with { X = text.X == .5 ? .5 : Math.Clamp((middle.X - frame.X) / frame.Width, 0, 1), Y = text.Y == .5 ? .5 : Math.Clamp((middle.Y - frame.Y) / frame.Height, 0, 1) });
    }
    internal override void Draw(DrawingContext drawing)
    {
        var frame = Frame; if (frame.IsEmpty) return;
        var away = 1 - Ease("playing", Edits.Playing ? 1 : 0, response: .25); if (away < .01) return; drawing.PushOpacity(away);
        double across = Ease("x", _centreX ? 1 : 0, response: .14), down = Ease("y", _centreY ? 1 : 0, response: .14);
        if (across > .01) { drawing.PushOpacity(across); var x = frame.X + frame.Width / 2; drawing.DrawLine(Guide, new(x, frame.Top), new(x, frame.Bottom)); drawing.Pop(); }
        if (down > .01) { drawing.PushOpacity(down); var y = frame.Y + frame.Height / 2; drawing.DrawLine(Guide, new(frame.Left, y), new(frame.Right, y)); drawing.Pop(); }
        foreach (var i in Here().Reverse())
        {
            var text = i == _index && _text is { } held ? held : Edits.Texts[i]; var box = TextPainter.Bounds(text, frame); if (box.IsEmpty) continue;
            if (i != Edits.SelectedText) { drawing.DrawRoundedRectangle(null, Other, box, 4, 4); continue; }
            drawing.DrawRoundedRectangle(null, Shade, box, 4, 4); drawing.DrawRoundedRectangle(null, Chosen, box, 4, 4); DrawCorners(drawing, box);
            if (Edits.TextCaret is >= 0 and var caret) { var line = TextPainter.Caret(text, frame, caret); if (!line.IsEmpty) drawing.DrawLine(Guide, line.TopLeft, line.BottomLeft); }
        }
        drawing.Pop();
    }
}
