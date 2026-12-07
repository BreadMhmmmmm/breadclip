namespace InstantReplay.Tray;

// Shared buffered backgrounds keep native page layouts flicker-free.
internal class GlassPanel : Panel
{
    internal GlassPanel() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); LayoutBatch.Join(this); }
    protected override void OnPaintBackground(PaintEventArgs args) => WindowTheme.PaintCanvas(args.Graphics, this, BackColor);
}
internal class GlassLayout : TableLayoutPanel
{
    internal GlassLayout() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); LayoutBatch.Join(this); }
    protected override void OnPaintBackground(PaintEventArgs args) => WindowTheme.PaintCanvas(args.Graphics, this, BackColor);
}
internal class GlassFlow : FlowLayoutPanel
{
    internal GlassFlow() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); LayoutBatch.Join(this); }
    protected override void OnPaintBackground(PaintEventArgs args) => WindowTheme.PaintCanvas(args.Graphics, this, BackColor);
}
internal class GlassUserControl : UserControl
{
    internal GlassUserControl() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); LayoutBatch.Join(this); }
    protected override void OnPaintBackground(PaintEventArgs args) => WindowTheme.PaintCanvas(args.Graphics, this, BackColor);
}

// Building the editor adds hundreds of nested controls, and each addition would
// lay out every container above it again. Containers created inside a batch wait,
// then are laid out once each: those sized by their parent first, so their contents
// get the real width, and those sized by their contents last. Work can stop between steps so
// the window keeps responding. UI thread only.
internal sealed class LayoutBatch
{
    private static HashSet<Control>? _joining;
    private readonly HashSet<Control> _waiting = [];
    internal static void Join(Control container) { if (_joining?.Add(container) == true) container.SuspendLayout(); }
    internal T Collect<T>(Func<T> build)
    {
        var outer = _joining; _joining = _waiting;
        try { return build(); }
        finally { _joining = outer; }
    }
    internal IEnumerable<bool> Release()
    {
        while (_waiting.Count > 0)
        {
            var top = _waiting.First(); while (top.Parent is { } parent) top = parent;
            foreach (var _ in Release(top)) yield return true;
        }
    }
    private IEnumerable<bool> Release(Control control)
    {
        if (control.Dock != DockStyle.None && !control.AutoSize && _waiting.Remove(control) && !control.IsDisposed)
        {
            control.ResumeLayout(false); control.PerformLayout();
            yield return true;
        }
        foreach (Control child in control.Controls.Cast<Control>().ToArray())
            foreach (var _ in Release(child)) yield return true;
        if (!_waiting.Remove(control) || control.IsDisposed) yield break;
        control.ResumeLayout(false); control.PerformLayout();
        yield return true;
    }
}
