using System.Drawing.Drawing2D;
using PathGeometry = System.Windows.Media.PathGeometry;
using PolyLineSegment = System.Windows.Media.PolyLineSegment;
using LineSegment = System.Windows.Media.LineSegment;
using ToleranceType = System.Windows.Media.ToleranceType;
using System.Xml.Linq;

namespace InstantReplay.Tray;

internal static class DiscordBrand
{
    internal static readonly Color Blurple=Color.FromArgb(88,101,242);
    private static readonly Lazy<Bitmap> NitroBadge = new(() =>
    {
        using var stream = typeof(DiscordBrand).Assembly.GetManifestResourceStream("InstantReplay.Tray.Assets.discord-nitro.png")!;
        using var image = new Bitmap(stream);
        return new Bitmap(image);
    });

    internal static void DrawNitroBadge(Graphics graphics, Rectangle bounds, Color color)
    {
        var image=NitroBadge.Value;
        var scale=Math.Min(bounds.Width/(float)image.Width,bounds.Height/(float)image.Height);
        var width=image.Width*scale;var height=image.Height*scale;
        using var attributes=new System.Drawing.Imaging.ImageAttributes();
        // Keep the white boost symbol and transparent pixels; use Nitro's pink badge.
        attributes.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix(new[]
        {
            new[]{.043f,.502f,0,0,0},new[]{0f,0,0,0,0},new[]{0f,0,0,0,0},
            new[]{0f,0,0,1,0},new[]{.957f,.498f,1,0,1}
        }));
        var target=Rectangle.Round(new RectangleF(bounds.X+(bounds.Width-width)/2,bounds.Y+(bounds.Height-height)/2,width,height));
        graphics.DrawImage(image,target,0,0,image.Width,image.Height,GraphicsUnit.Pixel,attributes);
    }

    private static readonly PathGeometry Symbol = LoadSymbol();

    private static PathGeometry LoadSymbol()
    {
        using var stream = typeof(DiscordBrand).Assembly.GetManifestResourceStream("InstantReplay.Tray.Assets.discord-symbol.svg")
            ?? throw new InvalidOperationException("Missing Discord symbol resource.");
        var document = XDocument.Load(stream);
        var data = document.Descendants().Single(element => element.Name.LocalName == "path").Attribute("d")!.Value;
        var geometry = System.Windows.Media.Geometry.Parse(data).GetFlattenedPathGeometry(.05, ToleranceType.Absolute);
        geometry.Freeze();
        return geometry;
    }

    internal static void DrawTrackIcon(Graphics graphics,Rectangle bounds)
    {
        if(WindowTheme.Light)
        {
            var side=Math.Min(bounds.Width,bounds.Height);
            var badge=new Rectangle(bounds.X+(bounds.Width-side)/2,bounds.Y+(bounds.Height-side)/2,side,side);
            using var shape=WindowTheme.Round(badge,5);
            using var fill=new SolidBrush(Blurple);graphics.FillPath(fill,shape);
        }
        var inset=Math.Max(2,(int)Math.Round(Math.Min(bounds.Width,bounds.Height)*.15));
        var symbol=Rectangle.Inflate(bounds,-inset,-inset);
        Draw(graphics,symbol,Color.White);
    }

    internal static void Draw(Graphics graphics, RectangleF bounds, Color foreground)
    {
        using var path = new GraphicsPath(System.Drawing.Drawing2D.FillMode.Alternate);
        foreach (var figure in Symbol.Figures)
        {
            var points = new List<PointF> { new((float)figure.StartPoint.X, (float)figure.StartPoint.Y) };
            foreach (var segment in figure.Segments)
            {
                if (segment is PolyLineSegment lines)
                    points.AddRange(lines.Points.Select(point => new PointF((float)point.X, (float)point.Y)));
                else if (segment is LineSegment line)
                    points.Add(new((float)line.Point.X, (float)line.Point.Y));
            }
            path.AddPolygon(points.ToArray());
        }
        var scale=Math.Min(bounds.Width/64,bounds.Height/48);
        using var transform = new Matrix(scale, 0, 0, scale, bounds.X+(bounds.Width-64*scale)/2, bounds.Y+(bounds.Height-48*scale)/2);
        path.Transform(transform);
        var whiteForeground = foreground.R > 220 && foreground.G > 220 && foreground.B > 220;
        var ink = WindowTheme.Light && !whiteForeground || foreground.GetBrightness() < .3f ? Color.Black : Color.White;
        using var fill = new SolidBrush(Color.FromArgb(foreground.A, ink));
        graphics.FillPath(fill, path);
    }
}
