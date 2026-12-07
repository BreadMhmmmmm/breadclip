using System.Windows;
using System.Windows.Media;
using InstantReplay.Poc.Encoding;
using Point = System.Windows.Point;

namespace InstantReplay.Tray;

// One normalized source rectangle drives both preview framing and export crop.
internal static class VideoFraming
{
    internal static bool Valid(VideoCrop crop) => double.IsFinite(crop.Left) && double.IsFinite(crop.Top) &&
        double.IsFinite(crop.Right) && double.IsFinite(crop.Bottom) && crop.Left >= 0 && crop.Top >= 0 &&
        crop.Right <= 1 && crop.Bottom <= 1 && crop.Right > crop.Left && crop.Bottom > crop.Top;

    internal static double Zoom(VideoCrop crop) => Valid(crop) ? 1 / Math.Max(crop.Right - crop.Left, crop.Bottom - crop.Top) : 1;

    internal static VideoCrop Aspect(VideoCrop crop, double ratio, int width, int height)
    {
        if (!Valid(crop) || !double.IsFinite(ratio) || ratio <= 0 || width < 16 || height < 16)
            throw new ArgumentException("Choose a valid aspect ratio and video size.");
        var normalized = ratio * height / width;
        var w = crop.Right - crop.Left; var h = crop.Bottom - crop.Top;
        if (w / h > normalized) w = h * normalized; else h = w / normalized;
        if (w * width < 16 || h * height < 16) throw new ArgumentException("The crop must be at least 16 × 16 pixels.");
        var x = Math.Clamp((crop.Left + crop.Right - w) / 2, 0, 1 - w);
        var y = Math.Clamp((crop.Top + crop.Bottom - h) / 2, 0, 1 - h);
        return new VideoCrop(x, y, x + w, y + h);
    }

    // The largest frame of a shape in the whole picture. It keeps the old centre where it fits,
    // so choosing shapes one after another never shrinks the result.
    internal static VideoCrop Largest(VideoCrop current, double ratio, int width, int height)
    {
        var frame = Aspect(new VideoCrop(), ratio, width, height);
        return Valid(current) ? Center(frame, (current.Left + current.Right) / 2, (current.Top + current.Bottom) / 2) : frame;
    }

    internal static VideoCrop Center(VideoCrop crop, double x, double y)
    {
        if (!Valid(crop) || !double.IsFinite(x) || !double.IsFinite(y)) throw new ArgumentException("Choose a valid crop centre.");
        return Pan(crop, Math.Clamp(x, 0, 1) - (crop.Left + crop.Right) / 2, Math.Clamp(y, 0, 1) - (crop.Top + crop.Bottom) / 2);
    }

    internal static VideoCrop Magnify(VideoCrop crop, double zoom)
    {
        var centerX = Valid(crop) ? (crop.Left + crop.Right) / 2 : .5;
        var centerY = Valid(crop) ? (crop.Top + crop.Bottom) / 2 : .5;
        return MagnifyAt(zoom, new Point(centerX, centerY), new Point(.5, .5));
    }

    // Source is normalized within the original; destination within the new visible frame.
    internal static VideoCrop MagnifyAt(double zoom, Point source, Point destination)
    {
        if (!double.IsFinite(zoom) || zoom < 1 || zoom > 4) throw new ArgumentOutOfRangeException(nameof(zoom), "Choose magnification from 100% to 400%.");
        if (new[] { source.X, source.Y, destination.X, destination.Y }.Any(value => !double.IsFinite(value) || value < 0 || value > 1))
            throw new ArgumentException("Choose a zoom point inside the video.");
        var width = 1 / zoom;
        var left = Math.Clamp(source.X - width * destination.X, 0, 1 - width);
        var top = Math.Clamp(source.Y - width * destination.Y, 0, 1 - width);
        return new VideoCrop(left, top, left + width, top + width);
    }

    internal static VideoCrop Pan(VideoCrop crop, double x, double y)
    {
        if (!Valid(crop) || !double.IsFinite(x) || !double.IsFinite(y)) throw new ArgumentException("Choose a valid video framing and pan offset.");
        var width = crop.Right - crop.Left; var height = crop.Bottom - crop.Top;
        var left = Math.Clamp(crop.Left + x, 0, 1 - width); var top = Math.Clamp(crop.Top + y, 0, 1 - height);
        return new VideoCrop(left, top, left + width, top + height);
    }

    internal static Rect Fit(double viewportWidth, double viewportHeight, double videoWidth, double videoHeight)
    {
        if (viewportWidth <= 0 || viewportHeight <= 0 || videoWidth <= 0 || videoHeight <= 0) return Rect.Empty;
        var scale = Math.Min(viewportWidth / videoWidth, viewportHeight / videoHeight);
        var width = videoWidth * scale; var height = videoHeight * scale;
        return new Rect((viewportWidth - width) / 2, (viewportHeight - height) / 2, width, height);
    }

    internal static Rect SourceBounds(Rect video, VideoCrop crop) => new(video.X + video.Width * crop.Left,
        video.Y + video.Height * crop.Top, video.Width * (crop.Right - crop.Left), video.Height * (crop.Bottom - crop.Top));

    internal static Matrix Transform(Rect source, double viewportWidth, double viewportHeight)
    {
        var scale = Math.Min(viewportWidth / source.Width, viewportHeight / source.Height);
        return new Matrix(scale, 0, 0, scale, (viewportWidth - source.Width * scale) / 2 - source.X * scale,
            (viewportHeight - source.Height * scale) / 2 - source.Y * scale);
    }
}
