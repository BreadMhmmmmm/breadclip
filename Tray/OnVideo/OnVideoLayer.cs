using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Cursor = System.Windows.Input.Cursor;
using Cursors = System.Windows.Input.Cursors;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace InstantReplay.Tray;

internal readonly record struct OnVideoZoom(double X, double Y, double Amount, bool Exists);

// What the on-video tools may read and change. The editor applies its own rules,
// so a gesture and the matching field in the pane always make the same edit.
internal interface IOnVideoEdits
{
    double Duration { get; }
    double Position { get; }
    bool Playing { get; }
    void BeginGesture();
    void EndGesture();
    void SeekTo(double seconds);
    (double Start, double End) Trim { get; }
    void SetTrim(double start, double end, bool final);
    OnVideoZoom Zoom { get; }
    void SetZoom(double x, double y, double amount);
    IReadOnlyList<ClipMarker> Markers { get; }
    int SelectedMarker { get; }
    void SetMarkers(ClipMarker[] markers, int selected);
    string? FilterAtPlayhead { get; }
    double CaptionPlace { get; }
    void SetCaptionPlace(double place, bool final);
    IReadOnlyList<TextSection> Texts { get; }
    IReadOnlyList<BlurSection> Blurs { get; }
    int SelectedText { get; }
    int SelectedBlur { get; }
    BlurLook NextBlur { get; }
    // Where the typing line is in the chosen text, or -1 when nothing is being typed.
    int TextCaret { get; }
    void ChooseOverlay(EditorTool tool, int index);
    void ChangeText(int index, TextSection text);
    // An index of -1 adds one.
    void ChangeBlur(int index, VideoCrop area);
    void TypeText();
}

// The open editing tool, drawn over the video. It redraws only when something
// changes and takes the mouse only where it has something to hold.
internal sealed class OnVideoLayer : FrameworkElement, IDisposable
{
    internal static readonly Typeface Face = new(new System.Windows.Media.FontFamily("Inter, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    internal static readonly Typeface Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    private readonly Dictionary<EditorTool, OnVideoTool> _tools;
    private readonly Dictionary<EditorTool, UiSpring> _shown = [];
    private readonly PointerSpeed _speed = new();
    private OnVideoTool? _active, _held;
    private Point _pressed;
    private bool _moved;
    internal IOnVideoEdits Edits { get; }
    internal ClipPreview Preview { get; }
    internal ImageSource[] Film { get; private set; } = [];
    internal OnVideoTool? Active => _active;
    internal bool Holding => _held is not null;

    internal OnVideoLayer(ClipPreview preview, IOnVideoEdits edits)
    {
        Preview = preview; Edits = edits; Focusable = false; ClipToBounds = true;
        _tools = new OnVideoTool[] { new TrimTool(this), new ZoomFrameTool(this), new FilterWipeTool(this), new PinsTool(this), new SoundDropTool(this), new CaptionTool(this), new TextTool(this), new BlurTool(this) }
            .ToDictionary(tool => tool.Tool);
        foreach (var tool in _tools.Values) _shown[tool.Tool] = new(0, value => { tool.ShownChanged(value); InvalidateVisual(); }, rest: .004);
    }

    internal T Get<T>() where T : OnVideoTool => _tools.Values.OfType<T>().Single();
    internal double Shown(EditorTool tool) => _shown.TryGetValue(tool, out var spring) ? spring.Value : 0;

    internal void Show(EditorTool? tool)
    {
        var next = tool is { } wanted ? _tools.GetValueOrDefault(wanted) : null;
        if (ReferenceEquals(next, _active)) { InvalidateVisual(); return; }
        Release(cancel: true);
        if (_active is { } old) _shown[old.Tool].To(0, response: .22);
        _active = next;
        if (next is not null) { next.Opening(); _shown[next.Tool].To(1, response: .34); }
        Cursor = null; InvalidateVisual();
    }
    internal void Settle() { foreach (var spring in _shown.Values) spring.Settle(); foreach (var tool in _tools.Values) tool.Settle(); InvalidateVisual(); }
    internal void SetFilm(IEnumerable<ImageSource> frames) { Film = frames.ToArray(); InvalidateVisual(); }
    internal void Refresh() { if (_active is not null) InvalidateVisual(); }

    // Where the picture is drawn, without the bars beside it.
    internal Rect Picture => Preview.PictureArea;
    // A row for time, clear of the playback controls at the bottom of the video.
    internal Rect Strip(double height)
    {
        var width = Math.Min(ActualWidth - 72, Math.Max(Math.Min(460, ActualWidth - 72), Picture.IsEmpty ? 0 : Picture.Width - 88));
        var compact = ActualHeight < 420; height = compact ? Math.Min(height, Math.Max(36, ActualHeight * .2)) : height;
        return new Rect((ActualWidth - Math.Max(60, width)) / 2, Math.Max(40, ActualHeight - (compact ? 84 : 112) - height), Math.Max(60, width), height);
    }
    internal double X(Rect strip, double seconds) => strip.Left + strip.Width * (Edits.Duration <= 0 ? 0 : seconds / Edits.Duration);
    internal double Time(Rect strip, double x) => Edits.Duration <= 0 ? 0 : Math.Clamp((x - strip.Left) / strip.Width, 0, 1) * Edits.Duration;

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        if (Edits.Duration <= 0 || ActualWidth < 120 || ActualHeight < 120) return;
        foreach (var tool in _tools.Values)
        {
            var shown = Shown(tool.Tool); if (shown < .004) continue;
            // A tool arrives from just below its size, and leaves the same way.
            var scale = .965 + .035 * Math.Min(1, shown); var centre = tool.Centre;
            drawing.PushOpacity(Math.Clamp(shown, 0, 1)); drawing.PushTransform(new ScaleTransform(scale, scale, centre.X, centre.Y));
            tool.Draw(drawing); drawing.Pop(); drawing.Pop();
        }
    }
    // Only a tool's own parts take the mouse; the rest reaches the video below.
    protected override HitTestResult? HitTestCore(PointHitTestParameters parameters)
        => _held is not null || _active?.Hit(parameters.HitPoint) == true ? new PointHitTestResult(this, parameters.HitPoint) : null;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs args)
    {
        base.OnMouseLeftButtonDown(args);
        if (Press(args.GetPosition(this))) { CaptureMouse(); args.Handled = true; }
    }
    protected override void OnMouseMove(MouseEventArgs args)
    {
        base.OnMouseMove(args); var at = args.GetPosition(this);
        if (_held is null) { Cursor = _active?.CursorAt(at); return; }
        if (args.LeftButton != MouseButtonState.Pressed) { Release(); return; }
        Drag(at); args.Handled = true;
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs args) { base.OnMouseLeftButtonUp(args); if (_held is null) return; Release(); args.Handled = true; }
    protected override void OnLostMouseCapture(MouseEventArgs args) { base.OnLostMouseCapture(args); Release(); }

    internal bool Press(Point at)
    {
        if (_active is not { } tool || Edits.Duration <= 0 || !tool.Hit(at)) return false;
        _speed.Begin(at.X, at.Y); _pressed = at; _moved = false;
        Edits.BeginGesture(); _held = tool;
        if (!tool.Press(at)) { _held = null; Edits.EndGesture(); return false; }
        InvalidateVisual(); return true;
    }
    internal void Drag(Point at)
    {
        if (_held is not { } tool) return;
        _speed.Add(at.X, at.Y);
        if (!_moved && (at - _pressed).Length < 3) return;
        _moved = true; tool.Drag(at, at - _pressed); InvalidateVisual();
    }
    internal void Release(bool cancel = false)
    {
        if (_held is not { } tool) return;
        _held = null; if (IsMouseCaptured) ReleaseMouseCapture();
        var (x, y) = _moved && !cancel ? _speed.Read() : (0, 0);
        try { tool.Release(new Vector(x, y), _moved); }
        finally { Edits.EndGesture(); InvalidateVisual(); }
    }
    public void Dispose() { foreach (var spring in _shown.Values) spring.Dispose(); foreach (var tool in _tools.Values) tool.Dispose(); }

    internal static Color Tint(EditorTool tool, byte alpha = 255) { var colour = EditorToolRail.Tint(tool); return Color.FromArgb(alpha, colour.R, colour.G, colour.B); }
    internal static Brush Fill(Color colour) { var brush = new SolidColorBrush(colour); brush.Freeze(); return brush; }
    internal static Pen Line(Color colour, double width, bool round = false, double[]? dashes = null)
    {
        var pen = new Pen(Fill(colour), width); if (round) pen.StartLineCap = pen.EndLineCap = PenLineCap.Round;
        if (dashes is not null) pen.DashStyle = new DashStyle(dashes, 0); pen.Freeze(); return pen;
    }
    internal FormattedText Words(string text, double size, Brush colour, Typeface? face = null)
        => new(text, CultureInfo.CurrentUICulture, System.Windows.FlowDirection.LeftToRight, face ?? Face, size, colour, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    internal void Centred(DrawingContext drawing, string text, double size, Brush colour, Point at, Typeface? face = null)
    { var words = Words(text, size, colour, face); drawing.DrawText(words, new Point(at.X - words.Width / 2, at.Y - words.Height / 2)); }
    private static readonly Brush Glass = Fill(Color.FromArgb(214, 24, 25, 28));
    // A small label that never leaves the video.
    // While the pane moves the whole picture is drawn larger or smaller; its words keep their size.
    private double _shownScale = 1; internal double Steady(double length) => length / _shownScale;
    internal void SetShownScale(double scale) { if (Math.Abs(scale - _shownScale) < .001) return; _shownScale = scale; Refresh(); }
    internal void Label(DrawingContext drawing, string text, Point at, double size = 13)
    {
        if (_shownScale != 1) drawing.PushTransform(new ScaleTransform(1 / _shownScale, 1 / _shownScale, at.X, at.Y));
        var words = Words(text, size, Brushes.White); var width = words.Width + 20; var height = words.Height + 8;
        var box = new Rect(Math.Clamp(at.X - width / 2, 4, Math.Max(4, ActualWidth - width - 4)), Math.Max(4, at.Y - height / 2), width, height);
        drawing.DrawRoundedRectangle(Glass, null, box, height / 2, height / 2); drawing.DrawText(words, new Point(box.X + 10, box.Y + 4));
        if (_shownScale != 1) drawing.Pop();
    }
    internal static string Clock(double seconds) => $"{(int)(seconds / 60)}:{seconds % 60:00.0}";
}

internal abstract class OnVideoTool(OnVideoLayer layer, EditorTool tool) : IDisposable
{
    protected readonly OnVideoLayer Layer = layer;
    private readonly Dictionary<string, UiSpring> _springs = [];
    internal EditorTool Tool { get; } = tool;
    protected IOnVideoEdits Edits => Layer.Edits;
    internal virtual Point Centre => new(Layer.ActualWidth / 2, Layer.ActualHeight / 2);
    internal abstract void Draw(DrawingContext drawing);
    internal abstract bool Hit(Point at);
    internal abstract bool Press(Point at);
    internal abstract void Drag(Point at, Vector moved);
    internal abstract void Release(Vector velocity, bool moved);
    internal virtual Cursor? CursorAt(Point at) => Hit(at) ? Cursors.Hand : null;
    internal virtual void Opening() { }
    internal virtual void ShownChanged(double shown) { }
    internal void Settle() { foreach (var spring in _springs.Values) spring.Settle(); }

    private UiSpring Spring(string key, double start) => _springs.TryGetValue(key, out var spring) ? spring : _springs[key] = new(start, _ => Layer.InvalidateVisual(), rest: .0006);
    // The drawn value glides to a changed target, or follows the hand exactly.
    protected double Ease(string key, double target, bool held = false, double response = UiSpring.DefaultResponse, double damping = 1)
    {
        var spring = Spring(key, target);
        if (held) { if (spring.Value != target || spring.Running) spring.Place(target); }
        else if (spring.Target != target) spring.To(target, response: response, damping: damping);
        return spring.Value;
    }
    // Continue a release at the hand's speed.
    protected void Fling(string key, double from, double target, double velocity, double response = .4, double damping = .86)
    { var spring = Spring(key, from); spring.Place(from); spring.To(target, velocity, response, damping); }
    protected double Value(string key, double fallback) => _springs.TryGetValue(key, out var spring) ? spring.Value : fallback;
    protected void Forget(string prefix)
    { foreach (var key in _springs.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToArray()) { _springs[key].Dispose(); _springs.Remove(key); } }
    public void Dispose() { foreach (var spring in _springs.Values) spring.Dispose(); }

    private static readonly Pen PlayheadPen = OnVideoLayer.Line(Colors.White, 3, true);
    private static readonly Pen PlayheadShade = OnVideoLayer.Line(Color.FromArgb(120, 0, 0, 0), 5, true);
    protected void DrawFilm(DrawingContext drawing, Rect strip, double radius = 10)
    {
        drawing.PushClip(new RectangleGeometry(strip, radius, radius));
        drawing.DrawRectangle(Back, null, strip);
        if (Layer.Film is { Length: > 0 } film)
        {
            var count = Math.Max(1, (int)Math.Round(strip.Width / (strip.Height * 16 / 9))); var tile = strip.Width / count;
            for (var i = 0; i < count; i++)
            {
                var image = film[Math.Clamp(i * film.Length / count, 0, film.Length - 1)]; var height = tile * image.Height / image.Width;
                drawing.PushClip(new RectangleGeometry(new Rect(strip.Left + i * tile, strip.Top, tile + .5, strip.Height)));
                if (height < strip.Height) { var wide = strip.Height * image.Width / image.Height; drawing.DrawImage(image, new Rect(strip.Left + i * tile - (wide - tile) / 2, strip.Top, wide, strip.Height)); }
                else drawing.DrawImage(image, new Rect(strip.Left + i * tile, strip.Top - (height - strip.Height) / 2, tile + .5, height));
                drawing.Pop();
            }
        }
        drawing.Pop();
    }
    private static readonly Brush Back = OnVideoLayer.Fill(Color.FromArgb(225, 18, 19, 21));
    protected void DrawPlayhead(DrawingContext drawing, Rect strip)
    {
        var x = Layer.X(strip, Edits.Position);
        drawing.DrawLine(PlayheadShade, new Point(x, strip.Top - 5), new Point(x, strip.Bottom + 5)); drawing.DrawLine(PlayheadPen, new Point(x, strip.Top - 5), new Point(x, strip.Bottom + 5));
    }
}
