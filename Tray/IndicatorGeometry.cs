using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

internal static class IndicatorGeometry
{
    // Anchor the visible silhouette, not the transparent space reserved for expansion.
    internal static Matrix AlignedTransform(GraphicsPath silhouette, SizeF area, int degrees, double x, double y, bool cropTopEdge = false)
    {
        var transform = new Matrix(); transform.Rotate(degrees);
        using var rotated = (GraphicsPath)silhouette.Clone(); rotated.Transform(transform);
        var bounds = rotated.GetBounds();
        transform.Translate((float)((area.Width - bounds.Width) * x) - bounds.Left,
            (float)((area.Height - bounds.Height) * y) - bounds.Top - (cropTopEdge && y == 0 ? 2 : 0), MatrixOrder.Append);
        return transform;
    }
    internal static SizeF RotatedSize(float width, float height, int degrees)
    {
        var angle = degrees * Math.PI / 180; var cosine = Math.Abs(Math.Cos(angle)); var sine = Math.Abs(Math.Sin(angle));
        return new((float)(width * cosine + height * sine), (float)(width * sine + height * cosine));
    }
    internal static GraphicsPath Shape(RectangleF bounds, IndicatorShape shape, IndicatorVisual visual = IndicatorVisual.Classic)
    {
        if(visual==IndicatorVisual.Pixel)
        {
            var step=Math.Max(2,(float)Math.Round(bounds.Height/7));var pixelPath=new GraphicsPath();
            pixelPath.AddPolygon(new PointF[]{new(bounds.Left+step,bounds.Top),new(bounds.Right-step,bounds.Top),new(bounds.Right-step,bounds.Top+step),new(bounds.Right,bounds.Top+step),new(bounds.Right,bounds.Bottom-step),new(bounds.Right-step,bounds.Bottom-step),new(bounds.Right-step,bounds.Bottom),new(bounds.Left+step,bounds.Bottom),new(bounds.Left+step,bounds.Bottom-step),new(bounds.Left,bounds.Bottom-step),new(bounds.Left,bounds.Top+step),new(bounds.Left+step,bounds.Top+step)});return pixelPath;
        }
        if (shape == IndicatorShape.Pill) return WindowTheme.Round(bounds, bounds.Height / 2);
        var width = bounds.Width; var height = bounds.Height; var corner = height * (6f / 28.8f); var sideY = height - corner;
        const float slope = .18f; var sideX = slope * sideY; var path = new GraphicsPath();
        path.AddLine(0, 0, width, 0); path.AddLine(width, 0, width - sideX, sideY);
        path.AddBezier(width - sideX, sideY, width - sideX - slope * corner / 2, sideY + corner / 2, width - sideX - corner / 2, height, width - sideX - corner, height);
        path.AddLine(width - sideX - corner, height, sideX + corner, height);
        path.AddBezier(sideX + corner, height, sideX + corner / 2, height, sideX + slope * corner / 2, sideY + corner / 2, sideX, sideY); path.CloseFigure();
        using var transform = new Matrix(); transform.Translate(bounds.Left, bounds.Top); path.Transform(transform); return path;
    }

    /// <summary>
    /// Returns the border trace path used for the saving progress pulse:
    /// full closed perimeter for Pill, and strictly the 3 exposed sides (left, bottom, right — omitting top edge) for EdgeTab.
    /// </summary>
    internal static (GraphicsPath Path, bool Closed) BorderTracePath(RectangleF bounds, IndicatorShape shape, IndicatorVisual visual = IndicatorVisual.Classic)
    {
        if (shape == IndicatorShape.Pill)
            return (Shape(bounds, shape, visual), true);

        if (visual == IndicatorVisual.Pixel)
        {
            var step = Math.Max(2, (float)Math.Round(bounds.Height / 7));
            var pixelPath = new GraphicsPath();
            pixelPath.AddLines(
            [
                new PointF(bounds.Left + step, bounds.Top),
                new PointF(bounds.Left + step, bounds.Top + step),
                new PointF(bounds.Left, bounds.Top + step),
                new PointF(bounds.Left, bounds.Bottom - step),
                new PointF(bounds.Left + step, bounds.Bottom - step),
                new PointF(bounds.Left + step, bounds.Bottom),
                new PointF(bounds.Right - step, bounds.Bottom),
                new PointF(bounds.Right - step, bounds.Bottom - step),
                new PointF(bounds.Right, bounds.Bottom - step),
                new PointF(bounds.Right, bounds.Top + step),
                new PointF(bounds.Right - step, bounds.Top + step),
                new PointF(bounds.Right - step, bounds.Top)
            ]);
            return (pixelPath, false);
        }

        // Slanted EdgeTab: left slanted side -> bottom-left curve -> bottom -> bottom-right curve -> right slanted side (no top edge!)
        var width = bounds.Width;
        var height = bounds.Height;
        var corner = height * (6f / 28.8f);
        var sideY = height - corner;
        const float slope = .18f;
        var sideX = slope * sideY;
        var path = new GraphicsPath();
        path.AddLine(0, 0, sideX, sideY);
        path.AddBezier(sideX, sideY, sideX + slope * corner / 2, sideY + corner / 2, sideX + corner / 2, height, sideX + corner, height);
        path.AddLine(sideX + corner, height, width - sideX - corner, height);
        path.AddBezier(width - sideX - corner, height, width - sideX - corner / 2, height, width - sideX - slope * corner / 2, sideY + corner / 2, width - sideX, sideY);
        path.AddLine(width - sideX, sideY, width, 0);
        using var transform = new Matrix();
        transform.Translate(bounds.Left, bounds.Top);
        path.Transform(transform);
        return (path, false);
    }
}
