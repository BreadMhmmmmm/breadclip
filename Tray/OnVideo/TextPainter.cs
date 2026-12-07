using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using InstantReplay.Poc.Encoding;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace InstantReplay.Tray;

// The preview and the saved video draw words with the same shapes. Lines break on a picture
// of one fixed height, so they never break differently at another size.
internal static class TextPainter
{
    private const double Height = 1000;
    private static readonly System.Windows.Media.FontFamily Family = new("Inter, Segoe UI");
    private static readonly Typeface Plain = new(Family, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface Heavy = new(new System.Windows.Media.FontFamily("Segoe UI Black, Inter, Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal);
    private readonly record struct Layout(FormattedText Words, Point Origin, Rect Box, double Em, double Scale);

    private static Layout Arrange(TextSection text, Rect frame)
    {
        // Words that would run off the picture become small enough to fit.
        var at = Arrange(text, frame, 1); for (var fit = 1d; at.Box.Height > Height * .98 && fit > .1;) { fit *= Math.Clamp(Math.Sqrt(Height * .97 / at.Box.Height), .5, .97); at = Arrange(text, frame, fit); }
        return at;
    }
    private static Layout Arrange(TextSection text, Rect frame, double fit)
    {
        var scale = frame.Height / Height; var width = frame.Width / scale; var em = text.Size * fit * Height / 1.21;
        var boxed = text.Look is TextLook.Label or TextLook.Highlight; double padX = em * (boxed ? .42 : .12), padY = em * (boxed ? .16 : .06);
        var words = new FormattedText(text.Text.Length == 0 ? " " : text.Text, CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight, text.Look == TextLook.Outline ? Heavy : Plain, em, System.Windows.Media.Brushes.White, 1)
        { TextAlignment = TextAlignment.Center, MaxTextWidth = Math.Max(em, width * .94 - padX * 2), LineHeight = em * 1.21 };
        double w = Math.Max(em * .6, words.Width) + padX * 2, h = words.Height + padY * 2;
        double x = w >= width ? width / 2 : Math.Clamp(text.X * width, w / 2, width - w / 2), y = h >= Height ? Height / 2 : Math.Clamp(text.Y * Height, h / 2, Height - h / 2);
        return new(words, new(x - words.MaxTextWidth / 2, y - words.Height / 2), new(x - w / 2, y - h / 2, w, h), em, scale);
    }
    // Where the words are, in the same units as the frame.
    internal static Rect Bounds(TextSection text, Rect frame)
    { if (frame.IsEmpty || frame.Height <= 0) return Rect.Empty; var at = Arrange(text, frame); return new(frame.X + at.Box.X * at.Scale, frame.Y + at.Box.Y * at.Scale, at.Box.Width * at.Scale, at.Box.Height * at.Scale); }
    // The place between two letters, for the typing line.
    internal static Rect Caret(TextSection text, Rect frame, int index)
    {
        if (frame.IsEmpty || frame.Height <= 0) return Rect.Empty; var at = Arrange(text, frame); index = Math.Clamp(index, 0, text.Text.Length); var after = index == 0 || text.Text[index - 1] == '\n';
        Rect letter; double x;
        if (text.Text.Length == 0) { letter = new(at.Box.X, at.Origin.Y, at.Box.Width, at.Em * 1.21); x = at.Box.X + at.Box.Width / 2; }
        else if (after && (index == text.Text.Length || text.Text[index] == '\n'))
        { var line = text.Text[..index].Count(letter => letter == '\n'); letter = new(0, at.Origin.Y + line * at.Em * 1.21, 0, at.Em * 1.21); x = at.Box.X + at.Box.Width / 2; }
        else { letter = at.Words.BuildHighlightGeometry(at.Origin, after ? index : index - 1, 1)?.Bounds ?? new(at.Box.X + at.Box.Width / 2, at.Origin.Y, 0, at.Em * 1.21); x = after ? letter.Left : letter.Right; }
        return new(frame.X + x * at.Scale, frame.Y + (letter.Y + letter.Height * .08) * at.Scale, 0, letter.Height * .84 * at.Scale);
    }
    private static Brush Fill(Color colour) { var brush = new SolidColorBrush(colour); brush.Freeze(); return brush; }
    private static Pen Line(byte alpha, double width) { var pen = new Pen(Fill(Color.FromArgb(alpha, 0, 0, 0)), width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; pen.Freeze(); return pen; }
    internal static void Draw(DrawingContext drawing, TextSection text, Rect frame, double opacity)
    {
        if (opacity <= 0 || string.IsNullOrWhiteSpace(text.Text) || frame.IsEmpty || frame.Height <= 0) return;
        var at = Arrange(text, frame); var colour = Color.FromRgb((byte)(text.Colour >> 16), (byte)(text.Colour >> 8), (byte)text.Colour);
        drawing.PushOpacity(opacity); drawing.PushTransform(new MatrixTransform(at.Scale, 0, 0, at.Scale, frame.X, frame.Y));
        var shape = at.Words.BuildGeometry(at.Origin); shape.Freeze(); var ink = colour;
        switch (text.Look)
        {
            case TextLook.Clean:
                drawing.PushTransform(new TranslateTransform(0, at.Em * .035)); foreach (var (alpha, width) in new (byte, double)[] { (16, .26), (24, .17), (38, .09), (60, .03) }) drawing.DrawGeometry(null, Line(alpha, at.Em * width), shape); drawing.Pop(); break;
            case TextLook.Outline: drawing.DrawGeometry(null, Line(255, at.Em * .17), shape); break;
            case TextLook.Label: drawing.DrawRoundedRectangle(Fill(Color.FromArgb(205, 12, 13, 16)), null, at.Box, at.Em * .28, at.Em * .28); break;
            case TextLook.Highlight:
                drawing.DrawRoundedRectangle(Fill(colour), null, at.Box, at.Em * .2, at.Em * .2); ink = .2126 * colour.R + .7152 * colour.G + .0722 * colour.B > 125 ? Color.FromRgb(16, 17, 20) : Colors.White; break;
        }
        drawing.DrawGeometry(Fill(ink), null, shape); drawing.Pop(); drawing.Pop();
    }
    // For the export, which runs away from the window. Null when there is nothing to draw.
    internal static TextPicture? Picture(TextSection text, int width, int height)
    {
        if (string.IsNullOrWhiteSpace(text.Text)) return null;
        TextPicture? result = null; Exception? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                var frame = new Rect(0, 0, width, height); var area = Bounds(text, frame); var spare = text.Size * height * .2 + 2; area.Inflate(spare, spare); area.Intersect(frame); if (area.IsEmpty) return;
                int left = (int)area.Left & ~1, top = (int)area.Top & ~1, across = Math.Min(width - left, (int)Math.Ceiling(area.Right) - left), down = Math.Min(height - top, (int)Math.Ceiling(area.Bottom) - top); if (across < 1 || down < 1) return;
                var visual = new DrawingVisual();
                using (var drawing = visual.RenderOpen()) { drawing.PushTransform(new TranslateTransform(-left, -top)); Draw(drawing, text, frame, 1); }
                var bitmap = new RenderTargetBitmap(across, down, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual);
                var pixels = new byte[checked(across * down * 4)]; bitmap.CopyPixels(pixels, across * 4, 0); result = new(left, top, across, down, pixels);
            }
            catch (Exception error) { failed = error; }
            finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }) { IsBackground = true, Name = "Text for export" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failed is not null) throw new InvalidOperationException("The text could not be drawn.", failed);
        return result;
    }
}
