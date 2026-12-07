namespace InstantReplay.Poc.Encoding;

internal enum TextLook { Clean, Outline, Label, Highlight }
// X and Y are the middle of the words in the finished picture. Size is the height of a line as a part of it.
internal sealed record TextSection(double Start, double End, string Text, TextLook Look = TextLook.Clean, uint Colour = 0xFFFFFF,
    double X = .5, double Y = .5, double Size = .08, bool Fade = true)
{
    internal const double SmallestSize = .03, LargestSize = .3;
    internal const int LongestText = 200;
    internal double OpacityAt(double source)
    {
        if (source < Start || source >= End) return 0; if (!Fade) return 1;
        var ramp = Math.Min(.2, (End - Start) / 3); var part = Math.Clamp(Math.Min(source - Start + .004, End - source) / ramp, 0, 1); return part * part * (3 - 2 * part);
    }
}
internal enum BlurLook { Blur, Pixels, Solid }
// The area is a part of the recorded picture, so it stays on what it hides when the picture is cropped or zoomed.
internal sealed record BlurSection(double Start, double End, VideoCrop Area, BlurLook Look = BlurLook.Blur)
{
    internal const double SmallestSide = .01;
    // Half a millisecond of rounding must never uncover a frame.
    internal bool Covers(double source) => source >= Start - .0005 && source < End + .0005;
    // Every cell becomes one colour. They are large enough that letters cannot be read back.
    internal static (int Across, int Down) Cells(double width, double height, double pictureHeight)
    {
        var cell = Math.Max(pictureHeight / 54, Math.Min(width, height) / 7);
        return (Math.Clamp((int)Math.Round(width / cell), 1, 512), Math.Clamp((int)Math.Round(height / cell), 1, 512));
    }
}
// Words drawn once at the size of the finished picture, with colour already multiplied by opacity.
internal sealed record TextPicture(int X, int Y, int Width, int Height, byte[] Bgra);

internal sealed partial record VideoEdit
{
    internal const int MostOverlays = 32;
    internal bool HasOverlays => Texts is { Count: > 0 } || Blurs is { Count: > 0 };
    private void ValidateOverlays(TimeSpan duration)
    {
        if (Texts?.Count > MostOverlays || Blurs?.Count > MostOverlays) throw new ArgumentException($"Use up to {MostOverlays} texts and {MostOverlays} blurs in a clip.");
        void Range(double start, double end)
        {
            if (!double.IsFinite(start) || !double.IsFinite(end) || start < 0 || end > duration.TotalSeconds + .001 || end - start < ShortestEffect - 1e-7)
                throw new ArgumentException("Text and blur must be at least one frame long, inside the video.");
        }
        foreach (var text in Texts ?? [])
        {
            Range(text.Start, text.End);
            if (text.Text is null || text.Text.Length > TextSection.LongestText) throw new ArgumentException($"Keep each text to {TextSection.LongestText} characters.");
            if (!Enum.IsDefined(text.Look) || text.Colour > 0xFFFFFF || !(text.X is >= 0 and <= 1) || !(text.Y is >= 0 and <= 1) || !(text.Size is >= TextSection.SmallestSize and <= TextSection.LargestSize))
                throw new ArgumentException("Keep the text inside the video.");
        }
        foreach (var blur in Blurs ?? [])
        {
            Range(blur.Start, blur.End); var area = blur.Area;
            if (!Enum.IsDefined(blur.Look) || !(area.Left >= 0) || !(area.Top >= 0) || !(area.Right <= 1) || !(area.Bottom <= 1) || !(area.Right - area.Left >= BlurSection.SmallestSide - 1e-9) || !(area.Bottom - area.Top >= BlurSection.SmallestSide - 1e-9))
                throw new ArgumentException("Keep the blur inside the video.");
        }
        if (Texts is { Count: > 0 } && DrawText is null) throw new ArgumentException("Text needs a way to be drawn.");
    }
}
