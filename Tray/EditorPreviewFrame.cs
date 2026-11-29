namespace InstantReplay.Tray;

// A single rounded surface encloses both the native video HWND and transport.
internal sealed class EditorPreviewFrame : GlassPanel
{
    internal EditorPreviewFrame(){Name="EditorPreviewFrame";Dock=DockStyle.Fill;Padding=new(6);Margin=Padding.Empty;}
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var paintCanvas = Parent is LatestClipView { DeckSurface: true };
        if (paintCanvas) WindowTheme.PaintCanvas(e.Graphics, this, WindowTheme.Surface, Parent);
        PaintSurface(e.Graphics, ClientRectangle, paintCanvas ? (Color?)null : Parent?.BackColor ?? WindowTheme.Background, Controls.OfType<ClipPreview>().FirstOrDefault()?.BackColor);
    }
    internal static void PaintSurface(Graphics graphics, Rectangle bounds, Color? background, Color? contentCanvas = null)
    {
        var state = graphics.Save();
        try
        {
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            if (background is { } bg) { using var canvas = new SolidBrush(bg); graphics.FillRectangle(canvas, bounds); }
            var surface=new RectangleF(bounds.X+.75f,bounds.Y+.75f,Math.Max(1,bounds.Width-1.5f),Math.Max(1,bounds.Height-1.5f));
            using var shape=WindowTheme.Round(surface,WindowTheme.PanelRadius);
            using var fill=new System.Drawing.Drawing2D.LinearGradientBrush(surface,WindowTheme.SurfaceLight,WindowTheme.Surface,105f);
            using var edge=new Pen(WindowTheme.BorderHover,1f);
            graphics.FillPath(fill,shape);
            graphics.DrawPath(edge,shape);
            // The live ClipPreview fills the six-pixel inset with its flat canvas.
            using var content=new SolidBrush(contentCanvas??WindowTheme.Surface);
            using var inner = WindowTheme.Round(new Rectangle(bounds.X+6,bounds.Y+6,Math.Max(1,bounds.Width-12),Math.Max(1,bounds.Height-12)),Math.Max(1,WindowTheme.PanelRadius-6));
            graphics.FillPath(content,inner);
        }
        finally{graphics.Restore(state);}
    }
}
