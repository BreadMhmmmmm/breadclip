namespace InstantReplay.Tray;

// Shared buffered backgrounds keep native page layouts flicker-free.
internal class GlassPanel : Panel
{
    internal GlassPanel() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); }
    protected override void OnPaintBackground(PaintEventArgs args) => WindowTheme.PaintCanvas(args.Graphics, this, BackColor);
}
internal class GlassLayout : TableLayoutPanel
{
    internal GlassLayout() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); }
    protected override void OnPaintBackground(PaintEventArgs args) => WindowTheme.PaintCanvas(args.Graphics, this, BackColor);
}
internal class GlassFlow : FlowLayoutPanel
{
    internal GlassFlow() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); }
    protected override void OnPaintBackground(PaintEventArgs args) => WindowTheme.PaintCanvas(args.Graphics, this, BackColor);
}
internal class GlassUserControl : UserControl
{
    internal GlassUserControl() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); }
    protected override void OnPaintBackground(PaintEventArgs args) => WindowTheme.PaintCanvas(args.Graphics, this, BackColor);
}
