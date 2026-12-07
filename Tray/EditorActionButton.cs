using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

internal sealed class EditorActionButton : Button
{
    private Color _accent;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color AccentTint {get=>_accent;set{_accent=value;Invalidate();}}
    private bool _quiet;
    // Present, but not the main thing to press.
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Quiet {get=>_quiet;set{if(_quiet==value)return;_quiet=value;Invalidate();}}
    private string _detail = "";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string Detail { get => _detail; set { if (_detail == value) return; _detail = value; AccessibleDescription = value; Invalidate(); } }
    internal EditorActionButton(string title, string glyph, Color accent)
    {
        Text = title; AccessibleName = title; _accent = accent;
        Dock = DockStyle.None; AutoSize = false; Size = new(340, 46); MinimumSize = new(120, 42); Margin = new(0, 4, 0, 6); FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand; UseVisualStyleBackColor = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Invalidate(); }
    protected override void OnPaintBackground(PaintEventArgs e) => WindowTheme.PaintCanvas(e.Graphics,this,Parent?.BackColor??WindowTheme.Surface);
    protected override void WndProc(ref Message message)
    {
        if (NativeControlPainting.Handle(ref message, ClientRectangle, g => OnPaint(new PaintEventArgs(g, ClientRectangle)))) return;
        base.WndProc(ref message);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; WindowTheme.PaintCanvas(g,this,Parent?.BackColor??WindowTheme.Surface); g.SmoothingMode = SmoothingMode.AntiAlias;
        var scale = DeviceDpi / 96f; var tint = _quiet ? WindowTheme.Blend(WindowTheme.Raised, WindowTheme.Text, .12) : EditorTrackColors.OnSurface(_accent); var ink = WindowTheme.Readable(tint);
        using var path = WindowTheme.Round(new RectangleF(.5f, 1.5f, Math.Max(1, Width - 1.5f), Math.Max(1, Height - 3.5f)), Math.Min(Height / 2f - 2, 21 * scale));
        var hover = ClientRectangle.Contains(PointToClient(MousePosition)); var pressed = hover && MouseButtons == MouseButtons.Left && Capture;
        using (var fill = new SolidBrush(!Enabled ? WindowTheme.Raised : WindowTheme.Blend(tint, ink, pressed ? .14 : hover ? .06 : 0))) g.FillPath(fill, path);
        WindowTheme.DrawText(g, Text, Font, Rectangle.Inflate(ClientRectangle, -(int)(10 * scale), 0), Enabled ? ink : WindowTheme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (Focused && ShowFocusCues) { using var focus = new Pen(WindowTheme.Text, 2 * scale); g.DrawPath(focus, path); }
    }
}
