using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

// What a track movement is made of. The graphics card draws it; GDI does when there is none.
internal interface ITimelineCanvas
{
    void Piece(bool after, Rectangle to, Rectangle from, float opacity = 1);
    void Empty(Rectangle to);
    void Fill(Rectangle area, Color color);
    void Clip(Rectangle area);
    void Unclip();
    void Video(Rectangle area, Color surround, RectangleF to, Rectangle from);
    void Cursor(CursorGeometry cursor, Rectangle area);
}

internal static class TimelineScene
{
    private static double Between(double a, double b, double at) => a + (b - a) * at;
    private static Rectangle Between(Rectangle a, Rectangle b, double at) => new((int)Math.Round(Between(a.X, b.X, at)), (int)Math.Round(Between(a.Y, b.Y, at)), (int)Math.Round(Between(a.Width, b.Width, at)), (int)Math.Round(Between(a.Height, b.Height, at)));
    // Rows stand on each other in every frame: one that grows pushes the rest, and no gap or overlap can open.
    internal static IEnumerable<(ToolDisclosureItem Item, Rectangle Bounds)> Rows(IReadOnlyList<ToolDisclosureItem> rows, double at)
    {
        var y = rows.Count > 0 ? Between(rows[0].Before.Y, rows[0].After.Y, at) : 0;
        foreach (var row in rows)
        {
            var bottom = y + Between(row.Before.Height, row.After.Height, at); var top = (int)Math.Round(y);
            yield return (row, new(row.After.X, top, row.After.Width, (int)Math.Round(bottom) - top)); y = bottom;
        }
    }
    // `at` runs from 0 to 1 for the tracks, `page` for a settings page that changes with them.
    internal static void Draw(ITimelineCanvas canvas, PanelSlide slide, Size size, double at, double page, CursorGeometry? cursor)
    {
        var split = (int)Math.Round(Between(slide.From, slide.To, at)); var grip = slide.Preview?.Grip.Height ?? 0;
        // The pane and the video's frame keep their size at both ends and only their plain middle gives way.
        var height = Math.Max(1, split - grip); var last = Math.Max(1, slide.To - grip); const int foot = 26; var head = Math.Min(height, last) - foot;
        if (head > 0)
        {
            canvas.Piece(true, new(0, 0, size.Width, head), new(0, 0, size.Width, head));
            if (height > last) canvas.Piece(true, new(0, head, size.Width, height - last), new(0, head - 1, size.Width, 1));
            canvas.Piece(true, new(0, height - foot, size.Width, foot), new(0, last - foot, size.Width, foot));
        }
        else canvas.Piece(true, new(0, 0, size.Width, height), new(0, 0, size.Width, last));
        if (slide.Page is { } turn)
        {
            // The old settings leave as the new ones arrive, at the pace of any other change of tool.
            var area = Between(turn.Before, turn.After, at); var moved = (int)Math.Round(turn.After.Width * page); canvas.Clip(area);
            canvas.Piece(false, new(area.X - turn.Direction * moved, area.Y, turn.Before.Width, turn.Before.Height), turn.Before);
            canvas.Piece(true, new(area.X + turn.Direction * (turn.After.Width - moved), area.Y, turn.After.Width, turn.After.Height), turn.After); canvas.Unclip();
        }
        if (slide.Preview is { } preview)
        {
            var video = Between(preview.BeforeVideo, preview.AfterVideo, at); var controls = Between(preview.BeforeControls, preview.AfterControls, at); var surround = preview.Canvas ?? WindowTheme.Surface;
            canvas.Fill(Rectangle.Union(video, controls), surround);
            var scale = Math.Min(video.Width / (double)Math.Max(1, preview.Picture.Width), video.Height / (double)Math.Max(1, preview.Picture.Height)); var width = preview.Picture.Width * scale; var tall = preview.Picture.Height * scale;
            canvas.Video(video, WindowTheme.Surface, new((float)(video.X + (video.Width - width) / 2), (float)(video.Y + (video.Height - tall) / 2), (float)width, (float)tall), preview.Picture);
            canvas.Clip(controls);
            if (preview.Transport is { Count: > 0 } parts) foreach (var part in parts) canvas.Piece(false, new(Between(part.Before, part.After, at).Location, part.Before.Size), part.Before);
            else if (preview.Transport is null) canvas.Piece(false, controls, preview.BeforeControls);
            canvas.Unclip(); canvas.Piece(false, new(0, height, size.Width, grip), preview.Grip);
        }
        canvas.Piece(true, new(0, split, size.Width, size.Height - slide.To), new(0, slide.To, size.Width, size.Height - slide.To));
        if (slide.Tracks is not { Count: > 0 } rows || slide.TrackViewport is not { } viewport) return;
        var shown = viewport; shown.Y += split - slide.To; shown.Height -= split - slide.To; canvas.Clip(shown);
        // The same empty canvas and time lines as at rest lie under the rows from the first frame to the last.
        canvas.Empty(new(rows[0].After.X, shown.Y, rows[0].After.Width, shown.Height));
        foreach (var (item, bounds) in Rows(rows, at))
        {
            if (bounds.Height <= 0 || bounds.Bottom <= shown.Top || bounds.Top >= shown.Bottom) continue;
            // A row opens and closes around its middle and is as solid as it is tall. Its content never changes size.
            var after = item.After.Height >= item.Before.Height; var source = after ? item.After : item.Before; var full = Math.Max(item.Before.Height, item.After.Height);
            var visible = Rectangle.Intersect(source, after ? viewport : new(viewport.X, viewport.Y + slide.From - slide.To, viewport.Width, viewport.Height - slide.From + slide.To)); if (visible.Width <= 0 || visible.Height <= 0) continue;
            var changing = item.Before.Height != item.After.Height;
            var opacity = changing ? Math.Clamp((float)Math.Min(1, bounds.Height / (double)full), 0f, 1f) : 1f;
            if (changing && visible.Bottom == source.Bottom && visible.Height > 1)
            {
                if (bounds.Height > 1)
                {
                    canvas.Clip(Rectangle.Intersect(new(bounds.X, bounds.Y, bounds.Width, bounds.Height - 1), shown));
                    canvas.Piece(after, new(bounds.X + visible.X - source.X, bounds.Y + (bounds.Height - source.Height) / 2 + visible.Y - source.Y, visible.Width, visible.Height - 1), new(visible.X, visible.Y, visible.Width, visible.Height - 1), opacity);
                    canvas.Unclip();
                }
                canvas.Clip(Rectangle.Intersect(bounds, shown));
                canvas.Piece(after, new(bounds.X + visible.X - source.X, bounds.Bottom - 1, visible.Width, 1), new(visible.X, source.Bottom - 1, visible.Width, 1), opacity);
                canvas.Unclip();
            }
            else
            {
                canvas.Clip(Rectangle.Intersect(bounds, shown));
                canvas.Piece(after, new(bounds.X + visible.X - source.X, bounds.Y + (bounds.Height - source.Height) / 2 + visible.Y - source.Y, visible.Width, visible.Height), visible, opacity);
                canvas.Unclip();
            }
        }
        if (cursor is { } line) canvas.Cursor(line with { Bottom = Math.Min(line.Bottom, shown.Bottom - 2) }, new(line.Left, shown.Top, Math.Max(1, line.Right - line.Left), shown.Height));
        canvas.Unclip();
    }
}

internal sealed class GdiTimelineCanvas(Graphics graphics, TransitionSurface before, TransitionSurface after, TransitionSurface? empty) : ITimelineCanvas
{
    private readonly Stack<GraphicsState> _states = [];
    public void Piece(bool last, Rectangle to, Rectangle from, float opacity = 1) { if (to.Width > 0 && to.Height > 0 && from.Width > 0 && from.Height > 0 && opacity > 0) (last ? after : before).Draw(graphics, to, from, opacity); }
    public void Empty(Rectangle to) => empty?.Draw(graphics, to, new(0, 0, empty.Width, 1), 1);
    public void Fill(Rectangle area, Color color) { using var fill = new SolidBrush(color); graphics.FillRectangle(fill, area); }
    public void Clip(Rectangle area) { _states.Push(graphics.Save()); graphics.SetClip(area, CombineMode.Intersect); }
    public void Unclip() => graphics.Restore(_states.Pop());
    public void Video(Rectangle area, Color surround, RectangleF to, Rectangle from)
    { var state = graphics.Save(); using var shape = WindowTheme.Round(area, 12); graphics.SetClip(shape, CombineMode.Intersect); Fill(area, surround); Piece(false, Rectangle.Round(to), from); graphics.Restore(state); }
    public void Cursor(CursorGeometry cursor, Rectangle area) { Clip(area); WaveformTimeline.PaintCursor(graphics, cursor); Unclip(); }
}
