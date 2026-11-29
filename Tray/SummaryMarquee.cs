using System.Diagnostics;

namespace InstantReplay.Tray;

internal sealed class SummaryMarquee : Label
{
    private const int Gap = 38;
    private readonly System.Windows.Forms.Timer _clock = new() { Interval = 32 };
    private readonly Stopwatch _time = new();
    private int _textWidth;
    internal SummaryMarquee()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        _clock.Tick += (_, _) => Invalidate();
    }

    private void ResetMarquee()
    {
        if (_clock is null) return;
        var font = UiFonts.Present(Font) ?? Font;
        _textWidth = TextRenderer.MeasureText(Text, font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
        _clock.Enabled = Visible && UiMotion.Enabled && _textWidth > ClientSize.Width && Width > 0;
        _time.Restart();
        Invalidate();
    }

    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); ResetMarquee(); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); ResetMarquee(); }
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); ResetMarquee(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); ResetMarquee(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
            TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping;
        if (!_clock.Enabled)
        {
            WindowTheme.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, flags | TextFormatFlags.EndEllipsis);
            return;
        }
        var loop = _textWidth + Gap;
        var offset = (int)(Math.Max(0, _time.Elapsed.TotalSeconds - .55) * 35 % loop);
        WindowTheme.DrawText(e.Graphics, Text, Font, new Rectangle(-offset, 0, _textWidth + 2, Height), ForeColor, flags);
        WindowTheme.DrawText(e.Graphics, Text, Font, new Rectangle(loop - offset, 0, _textWidth + 2, Height), ForeColor, flags);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _clock.Dispose();
        base.Dispose(disposing);
    }
}
