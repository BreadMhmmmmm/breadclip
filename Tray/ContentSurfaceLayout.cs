using System.Drawing.Drawing2D;
namespace InstantReplay.Tray;
internal sealed class ContentSurfaceLayout : GlassLayout
{
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g=e.Graphics;WindowTheme.ClearCanvas(g,WindowTheme.Shell);
        if(Width<1||Height<1)return;
        var r=Math.Min(18*DeviceDpi/96f,Math.Min(Width,Height)/2f);
        using var shape=new GraphicsPath();shape.AddLine(r,0,Width,0);shape.AddLine(Width,0,Width,Height);shape.AddLine(Width,Height,0,Height);shape.AddLine(0,Height,0,r);shape.AddArc(0,0,r*2,r*2,180,90);shape.CloseFigure();
        g.SmoothingMode=SmoothingMode.AntiAlias;using var fill=new SolidBrush(WindowTheme.Background);g.FillPath(fill,shape);
    }
}
