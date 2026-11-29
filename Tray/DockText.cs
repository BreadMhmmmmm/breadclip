namespace InstantReplay.Tray;

internal static class DockText
{
    internal static Font? SmallerFont(Graphics graphics,string text,Font font,int width)
    {
        font = UiFonts.Present(font) ?? font;
        var flags=TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix;
        var measured=TextRenderer.MeasureText(graphics,text,font,Size.Empty,flags).Width;
        if(measured+3<=width||measured==0)return null;
        return new Font(font.FontFamily,Math.Max(1,font.Size*(width-3f)/measured*.96f),font.Style,font.Unit);
    }

    internal static void Draw(Graphics graphics,string text,Font font,Rectangle area,Color color,TextFormatFlags flags,bool transparentSurface=false)
    {
        using var fitted=SmallerFont(graphics,text,font,area.Width);
        WindowTheme.DrawText(graphics,text,fitted??font,area,color,flags & ~TextFormatFlags.EndEllipsis,transparentSurface:transparentSurface);
    }
}
