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
    private string _badge = "";
    private double _progress;
    private string _progressCaption = "";
    private bool _pausedForGame;
    private readonly Font _badgeFont = new(UiFonts.Family, 8f, FontStyle.Bold);
    private readonly Font _titleFont = new(UiFonts.Family, 12.5f, FontStyle.Bold);
    private readonly Font _bodyFont = new(UiFonts.Family, 9.25f, FontStyle.Regular);
    private readonly Font _progressFont = new(UiFonts.Family, 8.5f, FontStyle.Bold);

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
        _badge = badge;
        _progress = Math.Clamp(progress, 0, 1);
        _progressCaption = progressCaption;
        _pausedForGame = pausedForGame;
        Height = state == UpdateUiState.Downloading ? 124 : 96;
        AccessibleName = $"{headline}. {detail}";
        Invalidate();
    }

    private (Color Tint, string PillText) VisualFor(UpdateUiState state) => state switch
    {
        UpdateUiState.UpToDate => (WindowTheme.RecordingActive, "UP TO DATE"),
        UpdateUiState.Checking => (WindowTheme.Accent, "CHECKING"),
        UpdateUiState.Available => (WindowTheme.Accent, "AVAILABLE"),
        UpdateUiState.Downloading => (_pausedForGame ? Color.FromArgb(245, 178, 66) : WindowTheme.Accent,
            _pausedForGame ? "PAUSED" : "DOWNLOADING"),
        UpdateUiState.ReadyToInstall => (WindowTheme.RecordingActive, "READY"),
        UpdateUiState.Installing => (WindowTheme.Accent, "INSTALLING"),
        UpdateUiState.Updated => (WindowTheme.RecordingActive, "UPDATED"),
        UpdateUiState.Failed => (Color.FromArgb(235, 92, 92), "FAILED"),
        _ => (WindowTheme.Accent, "UPDATES")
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

        var rect = new RectangleF(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
        using var cardPath = WindowTheme.Round(rect, 16);
        if (SystemInformation.HighContrast)
        {
            using var fill = new SolidBrush(WindowTheme.Surface);
            using var edge = new Pen(WindowTheme.Border);
            g.FillPath(fill, cardPath);
            g.DrawPath(edge, cardPath);
        }
        else
        {
            RecordingControlSurface.PaintDeck(g, cardPath, rect);
        }

        var (tint, pillText) = VisualFor(_state);
        // Left rounded-square status badge
        var iconBox = new Rectangle(16, 18, 40, 40);
        using (var iconPath = WindowTheme.Round(iconBox, 12))
        {
            using var iconBg = new SolidBrush(Color.FromArgb(WindowTheme.Light ? 28 : 40, tint));
            using var iconEdge = new Pen(Color.FromArgb(WindowTheme.Light ? 70 : 95, tint), 1f);
            g.FillPath(iconBg, iconPath);
            g.DrawPath(iconEdge, iconPath);
        }
        DrawStateIcon(g, _state, _pausedForGame, iconBox, tint);

        // Status pill top-right (deduplicate if badge repeats state label)
        var showBadge = !string.IsNullOrWhiteSpace(_badge) &&
            !pillText.Contains(_badge, StringComparison.OrdinalIgnoreCase) &&
            !_badge.Contains(pillText, StringComparison.OrdinalIgnoreCase);
        var pillLabel = showBadge ? $"{pillText} · {_badge}" : pillText;
        var pillW = Math.Min(Math.Max(78, TextRenderer.MeasureText(pillLabel, _badgeFont).Width + 18), Math.Max(78, Width - 220));
        var pillRect = new Rectangle(Width - pillW - 16, 18, pillW, 22);
        using (var pillPath = WindowTheme.Round(pillRect, 11))
        {
            using var pillBg = new SolidBrush(Color.FromArgb(WindowTheme.Light ? 24 : 36, tint));
            using var pillEdge = new Pen(Color.FromArgb(WindowTheme.Light ? 75 : 95, tint), 1f);
            g.FillPath(pillBg, pillPath);
            g.DrawPath(pillEdge, pillPath);
        }
        WindowTheme.DrawText(g, pillLabel, _badgeFont, pillRect, tint,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis, transparentSurface: true);

        // Headline & detail text
        var textX = 68;
        var titleW = Math.Max(40, pillRect.Left - textX - 12);
        WindowTheme.DrawText(g, _headline, _titleFont, new Rectangle(textX, 16, titleW, 26), WindowTheme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        WindowTheme.DrawText(g, _detail, _bodyFont, new Rectangle(textX, 44, Math.Max(40, Width - textX - 16), 34), WindowTheme.Secondary,
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);

        // Custom Apple rounded progress bar during Downloading
        if (_state == UpdateUiState.Downloading)
        {
            var barY = Height - 32;
            var barW = Math.Max(40, Width - textX - 16);
            var barRect = new RectangleF(textX, barY, barW, 8);
            using (var trackPath = WindowTheme.Round(barRect, 4))
            using (var trackBrush = new SolidBrush(WindowTheme.ProgressTrack))
                g.FillPath(trackBrush, trackPath);

            var fillW = (float)Math.Max(barRect.Height, barRect.Width * _progress);
            if (_progress > 0.005)
            {
                var fillRect = new RectangleF(barRect.X, barRect.Y, Math.Min(barRect.Width, fillW), barRect.Height);
                using var fillPath = WindowTheme.Round(fillRect, 4);
                using var fillBrush = new LinearGradientBrush(fillRect, tint, WindowTheme.Blend(tint, Color.White, .25), 0f);
                g.FillPath(fillBrush, fillPath);
            }
            if (!string.IsNullOrWhiteSpace(_progressCaption))
            {
                WindowTheme.DrawText(g, _progressCaption, _progressFont,
                    new Rectangle(textX, barY + 11, barW, 16), WindowTheme.Secondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _badgeFont.Dispose(); _titleFont.Dispose(); _bodyFont.Dispose(); _progressFont.Dispose(); }
        base.Dispose(disposing);
    }
}
