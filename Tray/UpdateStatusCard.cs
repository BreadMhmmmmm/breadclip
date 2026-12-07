using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

// Native Apple Liquid Glass status card rendering all 7 Bread Clip update states
// (UpToDate, Checking, Available, Downloading, ReadyToInstall, Installing, Updated, Failed)
// with a custom rounded progress track across Dark, Light, OLED and High Contrast themes.
internal sealed class UpdateStatusCard : Control
{
    private UpdateUiState _state = UpdateUiState.UpToDate;
    private string _headline = "You're up to date";
    private string _detail = "Check for the latest Bread Clip build.";
    private double _progress;
    private string _progressCaption = "";
    private bool _pausedForGame;

    internal UpdateUiState State => _state;

    internal UpdateStatusCard()
    {
        Name = "UpdateStatusCard";
        Dock = DockStyle.Top;
        Height = 104;
        Margin = new Padding(0, 0, 0, 10);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    internal void SetState(UpdateUiState state, string headline, string detail, string badge = "", double progress = 0, string progressCaption = "", bool pausedForGame = false)
    {
        _state = state;
        _headline = headline;
        _detail = detail;
        _progress = Math.Clamp(progress, 0, 1);
        _progressCaption = progressCaption;
        _pausedForGame = pausedForGame;
        FitHeight();
        AccessibleName = $"{headline}. {detail}";
        Invalidate();
    }

    private Color TintFor(UpdateUiState state) => state switch
    {
        UpdateUiState.Failed => WindowTheme.Danger,
        UpdateUiState.UpToDate or UpdateUiState.Updated or UpdateUiState.ReadyToInstall => WindowTheme.RecordingActive,
        _ => _pausedForGame ? WindowTheme.Secondary : WindowTheme.Accent
    };

    private static void DrawStateIcon(Graphics g, UpdateUiState state, bool pausedForGame, Rectangle box, Color tint)
    {
        using var pen = new Pen(tint, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        var cx = box.X + box.Width / 2f;
        var cy = box.Y + box.Height / 2f;
        if (state == UpdateUiState.Downloading && pausedForGame)
        {
            g.DrawLine(pen, cx - 3.5f, cy - 6f, cx - 3.5f, cy + 6f);
            g.DrawLine(pen, cx + 3.5f, cy - 6f, cx + 3.5f, cy + 6f);
            return;
        }
        switch (state)
        {
            case UpdateUiState.UpToDate:
            case UpdateUiState.Updated:
                g.DrawLines(pen, new[] { new PointF(cx - 6.5f, cy + 0.5f), new PointF(cx - 1.5f, cy + 5.5f), new PointF(cx + 7f, cy - 5f) });
                break;
            case UpdateUiState.Available:
            case UpdateUiState.Downloading:
                g.DrawLine(pen, cx, cy - 7f, cx, cy + 3.5f);
                g.DrawLines(pen, new[] { new PointF(cx - 4.5f, cy - 0.5f), new PointF(cx, cy + 4f), new PointF(cx + 4.5f, cy - 0.5f) });
                g.DrawLines(pen, new[] { new PointF(cx - 7f, cy + 4.5f), new PointF(cx - 7f, cy + 7.5f), new PointF(cx + 7f, cy + 7.5f), new PointF(cx + 7f, cy + 4.5f) });
                break;
            case UpdateUiState.ReadyToInstall:
                g.DrawArc(pen, cx - 7.5f, cy - 7.5f, 15f, 15f, 35f, 270f);
                g.DrawLine(pen, cx, cy + 4f, cx, cy - 4.5f);
                g.DrawLines(pen, new[] { new PointF(cx - 3.5f, cy - 1f), new PointF(cx, cy - 4.5f), new PointF(cx + 3.5f, cy - 1f) });
                break;
            case UpdateUiState.Checking:
            case UpdateUiState.Installing:
                g.DrawArc(pen, cx - 7f, cy - 7f, 14f, 14f, -60f, 240f);
                g.DrawLines(pen, new[] { new PointF(cx + 2f, cy - 8.5f), new PointF(cx + 5.5f, cy - 5.5f), new PointF(cx + 1.5f, cy - 4f) });
                break;
            case UpdateUiState.Failed:
                g.DrawLine(pen, cx, cy - 6.5f, cx, cy + 1.5f);
                using (var dot = new SolidBrush(tint)) g.FillEllipse(dot, cx - 1.5f, cy + 4.5f, 3f, 3f);
                break;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        WindowTheme.PaintCanvas(g, this, Parent?.BackColor ?? WindowTheme.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var tint = TintFor(_state);
        var titleFont = UiScale.Font(10f, FontStyle.Bold, minPt: 7.75f); var bodyFont = UiScale.Font(9f, minPt: 7.25f);
        var icon = UiScale.Px(26, 22); var textX = icon + UiScale.Px(10, 8); var width = Math.Max(40, Width - textX);
        var title = titleFont.Height + 2; var top = UiScale.Px(8, 5);
        DrawStateIcon(g, _state, _pausedForGame, new(0, top, icon, icon), tint);
        WindowTheme.DrawText(g, _headline, titleFont, new Rectangle(textX, top, width, title), WindowTheme.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        WindowTheme.DrawText(g, _detail, bodyFont, new Rectangle(textX, top + title, width, bodyFont.Height * 2 + 2), WindowTheme.Secondary,
            TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (_state != UpdateUiState.Downloading) return;
        var bar = new RectangleF(textX, top + title + bodyFont.Height * 2 + 8, width - 2, 6);
        using (var track = WindowTheme.Round(bar, 3)) using (var fill = new SolidBrush(WindowTheme.ProgressTrack)) g.FillPath(fill, track);
        if (_progress > .005)
        { using var done = WindowTheme.Round(bar with { Width = Math.Max(6, bar.Width * (float)_progress) }, 3); using var fill = new SolidBrush(tint); g.FillPath(fill, done); }
        WindowTheme.DrawText(g, _progressCaption, bodyFont, new Rectangle(textX, (int)bar.Bottom + 4, width, bodyFont.Height + 2), WindowTheme.Secondary, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void FitHeight()
    {
        var body = UiScale.Font(9f, minPt: 7.25f).Height;
        Height = UiScale.Px(8, 5) + UiScale.Font(10f, FontStyle.Bold, minPt: 7.75f).Height + 2 + body * 2 + 6 + (_state == UpdateUiState.Downloading ? body + 18 : 0);
    }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); FitHeight(); }
}
