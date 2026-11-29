using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

internal static partial class WindowTheme
{
    internal static void DrawVideoGlassFrame(Graphics graphics, Rectangle bounds, float radius)
        => DrawVideoGlassFrame(graphics, (RectangleF)bounds, radius, 0);

    internal static void DrawVideoGlassFrame(Graphics graphics, RectangleF bounds, float radius, float hover = 0)
    {
        if (bounds.Width < 8 || bounds.Height < 8) return;
        var state = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var rim = Round(RectangleF.Inflate(bounds, -.5f, -.5f), radius);
        using var edge = new Pen(Blend(Border, Blend(BorderHover, Secondary, .35), .65), .85f);
        graphics.DrawPath(edge, rim);
        if (hover > 0)
        {
            using var accent = new Pen(Color.FromArgb((int)Math.Round(255 * Math.Clamp(hover, 0, 1)), AccentHover), 1f);
            graphics.DrawPath(accent, rim);
        }
        graphics.Restore(state);
    }

    internal static void DrawFadingDivider(Graphics graphics,float x,float top,float bottom,int dpi)
    {
        var height=bottom-top;if(height<=1)return;
        var fade=Math.Min(.3f,32*dpi/96f/height);
        using var brush=new LinearGradientBrush(new RectangleF(x-.5f,top,1,height),Color.Transparent,Color.Transparent,90f)
        {InterpolationColors=new ColorBlend{Colors=[Color.FromArgb(0,Border),Border,Border,Color.FromArgb(0,Border)],Positions=[0,fade,1-fade,1]}};
        using var pen=new Pen(brush,1){StartCap=LineCap.Round,EndCap=LineCap.Round};
        graphics.DrawLine(pen,x,top+.5f,x,bottom-.5f);
    }
}
