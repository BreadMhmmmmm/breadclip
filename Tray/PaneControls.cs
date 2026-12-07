using System.ComponentModel;
using System.Drawing.Drawing2D;
using InstantReplay.Poc.Audio;

namespace InstantReplay.Tray;

// A large value with its name underneath, for facts the tool changes itself.
internal sealed class PaneValueTile : GlassPanel
{
    private readonly string _caption;
    private readonly Font _valueFont = new(UiFonts.Family, 15f, FontStyle.Bold);
    private string _value = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string Value { get => _value; set { if (_value == value) return; _value = value; AccessibleName = $"{_caption} {value}"; Invalidate(); } }
    internal PaneValueTile(string caption) { _caption = caption; Dock = DockStyle.Fill; Margin = Padding.Empty; AccessibleRole = AccessibleRole.StaticText; }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Paint(e.Graphics, ClientRectangle, _value, _valueFont, _caption, Font, 4, DeviceDpi / 96f);
    }
    internal static void Paint(Graphics graphics, Rectangle bounds, string? value, Font valueFont, string caption, Font font, int left, float scale)
    {
        var captionHeight = font.Height + 2; var stack = valueFont.Height + captionHeight; var top = Math.Max(0, (bounds.Height - stack) / 2); var inset = (int)(left * scale);
        if (value is not null) WindowTheme.DrawText(graphics, value, valueFont, new(inset, top, Math.Max(1, bounds.Width - inset), valueFont.Height), WindowTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        WindowTheme.DrawText(graphics, caption, font, new(inset, top + valueFont.Height, Math.Max(1, bounds.Width - inset), captionHeight), WindowTheme.Secondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
    protected override void Dispose(bool disposing) { if (disposing) _valueFont.Dispose(); base.Dispose(disposing); }
}

// One sound: press to hear it, then carry it to the video or the timeline.
internal sealed class SoundPad : Button
{
    private const int Bars = 25;
    private readonly float[] _peaks;
    private readonly PointerSpeed _speed = new();
    private readonly UiSpring _press;
    private Point? _origin; private bool _carried, _selected;
    internal SoundEffectAsset Asset { get; }
    internal event Action<SoundPad>? Pressed;
    internal event Action<SoundPad, Point>? Lifted, Carried;
    internal event Action<SoundPad, Point, (double X, double Y)>? Dropped;
    internal event Action<SoundPad>? CarryCancelled;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Selected { get => _selected; set { if (_selected == value) return; _selected = value; AccessibleDescription = value ? "Selected sound" : "Press to hear this sound"; Invalidate(); } }

    internal SoundPad(SoundEffectAsset asset)
    {
        Asset = asset; Text = AccessibleName = asset.Name; Name = "SoundPad" + asset.Name; AccessibleDescription = "Press to hear this sound"; Cursor = Cursors.Hand;
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; UseVisualStyleBackColor = false; _peaks = Peaks(asset.Pcm);
        _press = new(0, _ => Invalidate(), rest: .01);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    internal static float[] Peaks(byte[] pcm)
    {
        var samples = pcm.Length / 2; var peaks = new float[Bars]; var loudest = .02f;
        for (var bar = 0; bar < Bars; bar++)
        {
            var first = (long)samples * bar / Bars; var last = (long)samples * (bar + 1) / Bars; var step = Math.Max(1, (last - first) / 400);
            for (var i = first; i < last; i += step) peaks[bar] = Math.Max(peaks[bar], Math.Abs(BitConverter.ToInt16(pcm, (int)i * 2) / 32768f));
            loudest = Math.Max(loudest, peaks[bar]);
        }
        for (var bar = 0; bar < Bars; bar++) peaks[bar] /= loudest;
        return peaks;
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); if (e.Button != MouseButtons.Left) return;
        var at = PointToScreen(e.Location); _origin = at; _carried = false; _speed.Begin(at.X, at.Y); _press.To(1, response: .16); Pressed?.Invoke(this);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e); if (_origin is not { } origin || e.Button != MouseButtons.Left) return;
        var at = PointToScreen(e.Location); _speed.Add(at.X, at.Y);
        if (!_carried)
        {
            if (Math.Abs(at.X - origin.X) < SystemInformation.DragSize.Width && Math.Abs(at.Y - origin.Y) < SystemInformation.DragSize.Height) return;
            _carried = true; Lifted?.Invoke(this, PointToClient(origin)); Invalidate();
        }
        Carried?.Invoke(this, at);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        var carried = _carried; _origin = null; _carried = false; _press.To(0, response: .3, damping: .7);
        if (carried) Dropped?.Invoke(this, PointToScreen(e.Location), _speed.Read());
        base.OnMouseUp(e); Invalidate();
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e); if (Capture || _origin is null) return;
        var carried = _carried; _origin = null; _carried = false; _press.To(0, response: .3); if (carried) CarryCancelled?.Invoke(this); Invalidate();
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_carried && e.KeyCode == Keys.Escape) { Capture = false; e.Handled = true; return; }
        if (e.KeyCode is Keys.Space or Keys.Enter && !_carried) Pressed?.Invoke(this);
        base.OnKeyDown(e);
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
    internal Bitmap Picture()
    {
        var image = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(image); graphics.Clear(Color.Transparent); Paint(graphics, true); return image;
    }
    protected override void OnPaintBackground(PaintEventArgs e) => WindowTheme.PaintCanvas(e.Graphics, this, Parent?.BackColor ?? WindowTheme.Surface);
    protected override void OnPaint(PaintEventArgs e)
    {
        WindowTheme.PaintCanvas(e.Graphics, this, Parent?.BackColor ?? WindowTheme.Surface);
        var scale = 1 - (float)_press.Value * .04f;
        if (Math.Abs(scale - 1) > .0005f) { e.Graphics.TranslateTransform(Width / 2f, Height / 2f); e.Graphics.ScaleTransform(scale, scale); e.Graphics.TranslateTransform(-Width / 2f, -Height / 2f); }
        Paint(e.Graphics, false);
    }
    private void Paint(Graphics g, bool ghost)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias; var dpi = DeviceDpi / 96f; var tint = EditorTrackColors.OnSurface(EditorToolRail.Tint(EditorTool.Sounds));
        using var shape = WindowTheme.Round(new RectangleF(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3)), 14 * dpi);
        var hover = !ghost && Enabled && ClientRectangle.Contains(PointToClient(MousePosition));
        using (var fill = new SolidBrush(hover ? WindowTheme.BorderHover : WindowTheme.Blend(WindowTheme.Raised, WindowTheme.BorderHover, .4))) g.FillPath(fill, shape);
        var label = Font.Height + (int)(16 * dpi); var middle = (Height - label) / 2f + 5 * dpi; var reach = Math.Max(4, (Height - label) / 2f - 8 * dpi);
        var inset = 14 * dpi; var step = (Width - inset * 2) / (Bars - 1);
        using (var bar = new Pen(Enabled ? tint : WindowTheme.Muted, Math.Max(2, step * .46f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            for (var i = 0; i < Bars; i++) { var height = Math.Max(1, _peaks[i] * reach); g.DrawLine(bar, inset + i * step, middle - height, inset + i * step, middle + height); }
        WindowTheme.DrawText(g, Asset.Name, Font, new((int)inset, Height - label, Math.Max(1, Width - (int)inset * 2), label - (int)(4 * dpi)), Enabled ? WindowTheme.Text : WindowTheme.Muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis, transparentSurface: ghost);
        if (Selected || ghost || Focused && ShowFocusCues) { using var edge = new Pen(Focused && ShowFocusCues ? WindowTheme.Text : tint, 2 * dpi); g.DrawPath(edge, shape); }
    }
    protected override void Dispose(bool disposing) { if (disposing) _press.Dispose(); base.Dispose(disposing); }
}

internal sealed class SoundPadGrid : GlassPanel
{
    internal IEnumerable<SoundPad> Pads => Controls.OfType<SoundPad>();
    internal SoundPadGrid() { Name = "SoundPads"; AccessibleName = "Sounds"; AccessibleRole = AccessibleRole.Grouping; Width = 340; Height = 112; }
    internal void Arrange()
    {
        var scale = DeviceDpi / 96f; var gap = (int)(10 * scale); var columns = Width < 300 * scale ? 2 : 3; var width = Math.Max(1, (Width - gap * (columns - 1)) / columns); var height = (int)(112 * scale); var index = 0;
        foreach (var pad in Pads) { pad.SetBounds(index % columns * (width + gap), index / columns * (height + gap), width, height); index++; }
        var rows = Math.Max(1, (index + columns - 1) / columns); Height = rows * height + (rows - 1) * gap;
    }
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Arrange(); }
    protected override void OnControlAdded(ControlEventArgs e) { base.OnControlAdded(e); Arrange(); }
}
