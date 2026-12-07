using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

internal sealed class IndicatorPlacement : Control
{
    private AppearancePreferences _value = new();
    private AppearancePreferences _committed = new();
    private bool _dragging;
    private PointF _grabOffset;
    internal event Action<AppearancePreferences>? Preview, Commit;
    internal event Action? Cancel;
    internal IndicatorPlacement()
    {
        Name = "IndicatorPlacement"; AccessibleName = "Recording indicator position; drag or use arrow keys"; AccessibleRole = AccessibleRole.Slider;
        TabStop = true; DoubleBuffered = true; Cursor = Cursors.SizeAll; SetStyle(ControlStyles.ResizeRedraw, true);
    }
    internal void Set(AppearancePreferences value) { if (_dragging) return; _committed = _value = value; Invalidate(); }
    private Rectangle DisplayArea => new(12, 12, Math.Max(1, Width - 24), Math.Max(1, Height - 24));
    private SizeF MarkerSize => new(Math.Min(110 * _value.IndicatorScale / 100f, DisplayArea.Width / 3f), 28 * _value.IndicatorScale / 100f);
    private RectangleF DragBounds
    {
        get
        {
            using var shape = IndicatorGeometry.Shape(new(PointF.Empty, MarkerSize), _value.IndicatorShape,_value.IndicatorVisual);
            using var transform = PreviewTransform(shape); shape.Transform(transform); return shape.GetBounds();
        }
    }
    private Matrix PreviewTransform(GraphicsPath shape)
    {
        var transform = IndicatorGeometry.AlignedTransform(shape, DisplayArea.Size, _value.IndicatorRotation, _value.IndicatorX, _value.IndicatorY, cropTopEdge: true);
        transform.Translate(DisplayArea.Left, DisplayArea.Top, MatrixOrder.Append); return transform;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); var g = e.Graphics;
        WindowTheme.PaintCanvas(g, this, WindowTheme.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = WindowTheme.Round(DisplayArea, 12); using var fill = new SolidBrush(WindowTheme.Input); using var edge = new Pen(Focused ? WindowTheme.Accent : WindowTheme.BorderHover);
        g.FillPath(fill, path); g.DrawPath(edge, path);
        WindowTheme.DrawText(g, "Your recording display", Font, Rectangle.Inflate(DisplayArea, -12, -40), WindowTheme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        var marker = new RectangleF(PointF.Empty, MarkerSize); var state = g.Save();
        using var shape = IndicatorGeometry.Shape(marker, _value.IndicatorShape,_value.IndicatorVisual);
        using var transform = PreviewTransform(shape); g.SetClip(DisplayArea, CombineMode.Intersect); g.Transform = transform;
        IndicatorPreview.Draw(g,Rectangle.Round(marker),_value);
        g.Restore(state);
        AccessibleValueText();
    }
    private void AccessibleValueText() => AccessibleDescription = $"{_value.IndicatorX:P0} across, {_value.IndicatorY:P0} down. {(_value.IndicatorVisible ? "Visible" : "Invisible; preview remains available")}.";
    private static GraphicsPath Tab(RectangleF box) { var path = new GraphicsPath(); path.AddPolygon(new PointF[] { new(box.Left, box.Top), new(box.Right, box.Top), new(box.Right - 6, box.Bottom), new(box.Left + 6, box.Bottom) }); return path; }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button != MouseButtons.Left) return; Focus(); var marker = DragBounds; _grabOffset = marker.Contains(e.Location) ? new(e.X - marker.Left, e.Y - marker.Top) : new(marker.Width / 2, marker.Height / 2); Capture = _dragging = true; MoveTo(e.Location); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (_dragging) MoveTo(e.Location); }
    private void MoveTo(Point point)
    {
        var area = DisplayArea; var marker = DragBounds;
        _value = _value with { IndicatorX = Math.Clamp((point.X - area.X - _grabOffset.X) / Math.Max(1, area.Width - marker.Width), 0, 1),
            IndicatorY = Math.Clamp((point.Y - area.Y - _grabOffset.Y) / Math.Max(1, area.Height - marker.Height), 0, 1) };
        Invalidate(); Preview?.Invoke(_value);
    }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (!_dragging) return; _dragging = false; Capture = false; _committed = _value; Commit?.Invoke(_value); }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (_dragging && !Capture) { _dragging = false; _value = _committed; Invalidate(); Cancel?.Invoke(); } }
    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); var delta = e.Shift ? .05 : .01;
        if (e.KeyCode == Keys.Escape && _dragging) { Capture = false; e.Handled = true; return; }
        if (e.KeyCode is not (Keys.Left or Keys.Right or Keys.Up or Keys.Down)) return;
        _value = _value with { IndicatorX = Math.Clamp(_value.IndicatorX + (e.KeyCode == Keys.Left ? -delta : e.KeyCode == Keys.Right ? delta : 0), 0, 1),
            IndicatorY = Math.Clamp(_value.IndicatorY + (e.KeyCode == Keys.Up ? -delta : e.KeyCode == Keys.Down ? delta : 0), 0, 1) };
        _committed = _value; e.Handled = true; Invalidate(); Commit?.Invoke(_value);
    }
}

internal static class HomeWidgetDrag
{
    internal const string DragFormat = "BreadClip.HomeWidget";
    internal static HomeWidget? ReadDrag(IDataObject? data)
    {
        try { return data?.GetDataPresent(DragFormat, false) == true && data.GetData(DragFormat, false) is string { Length: <= 32 } name && Enum.TryParse<HomeWidget>(name, out var widget) && Enum.IsDefined(widget) && widget!=HomeWidget.Latest ? widget : null; }
        catch (Exception error) when (error is System.Runtime.InteropServices.COMException or NotSupportedException or System.Runtime.Serialization.SerializationException or ArgumentException) { return null; }
    }
}
