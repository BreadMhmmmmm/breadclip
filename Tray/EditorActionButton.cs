using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

internal sealed class EditorActionButton : Button
{
    private readonly string _glyph;
    private Color _accent;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color AccentTint {get=>_accent;set{_accent=value;Invalidate();}}
    private readonly Font _detailFont = new(UiFonts.Family, 8.5f);
    private readonly Font _iconFont = new("Segoe Fluent Icons", 16);
    private string _detail = "";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string Detail { get => _detail; set { if (_detail == value) return; _detail = value; AccessibleDescription = value; Invalidate(); } }
    internal EditorActionButton(string title, string glyph, Color accent)
    {
        Text = title; AccessibleName = title; _glyph = glyph; _accent = accent;
        Dock = DockStyle.None; AutoSize = false; Size = new(320, 60); MinimumSize = new(120, 60); Margin = new(0, 4, 0, 6); FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand; UseVisualStyleBackColor = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
    protected override void OnPaintBackground(PaintEventArgs e) => WindowTheme.PaintCanvas(e.Graphics,this,Parent?.BackColor??WindowTheme.Surface);
    protected override void WndProc(ref Message message)
    {
        if (NativeControlPainting.Handle(ref message, ClientRectangle, g => OnPaint(new PaintEventArgs(g, ClientRectangle)))) return;
        base.WndProc(ref message);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; WindowTheme.PaintCanvas(g,this,Parent?.BackColor??WindowTheme.Surface); g.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new Rectangle(1, 1, Math.Max(1, Width-3), Math.Max(1, Height-3));
        using var path = WindowTheme.Round(bounds, 9);
        var hover = ClientRectangle.Contains(PointToClient(MousePosition));
        using var fill = new SolidBrush(hover ? WindowTheme.HoverSurface : WindowTheme.Raised); g.FillPath(fill, path);
        using var edge = new Pen(Focused ? EditorTrackColors.OnSurface(_accent) : WindowTheme.BorderHover); g.DrawPath(edge, path);
        var iconBounds = new Rectangle(10, (Height-28)/2, 26, 28); var iconColor = Enabled ? EditorTrackColors.OnSurface(_accent) : WindowTheme.Muted;
        if(!AppIcons.Draw(g,_glyph,iconBounds,iconColor))WindowTheme.DrawText(g,_glyph,_iconFont,iconBounds,iconColor,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        WindowTheme.DrawText(g, Text, Font, new(44, 9, Math.Max(1, Width-59), 23), Enabled ? WindowTheme.Text : WindowTheme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        WindowTheme.DrawText(g, Detail, _detailFont, new(44, 31, Math.Max(1, Width-59), 18), WindowTheme.Secondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        AppIcons.Draw(g, "\uE76C", new(Width-20, (Height-16)/2, 14, 16), WindowTheme.Secondary);
    }
    protected override void Dispose(bool disposing) { if (disposing) { _detailFont.Dispose(); _iconFont.Dispose(); } base.Dispose(disposing); }
}
