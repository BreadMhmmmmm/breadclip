using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using InstantReplay.Poc;

namespace InstantReplay.Tray;

internal sealed record TelemetrySnapshot(
    double AppCpu,
    long AppRam,
    long PrivateRam,
    long EstimatedClipBytes,
    bool IsRecording,
    int FrameRate,
    string QualityLabel,
    int BitrateMbps,
    string EncoderName,
    bool IncludeMic,
    int ReplaySeconds,
    string TargetSummary,
    string Shortcut,
    string ClipsDirectory,
    string CpuModel,
    string GpuModel,
    string ActiveGame,
    bool GamingModeActive = false,
    long CaptureBacklogDrops = 0);

// Uses the host's existing 1-second metrics sampler; zero extra timers or capture overhead.
internal sealed class RecorderStatsWindow : Form
{
    private readonly GlassPanel _bento = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly RecordingSwitch _onTop = new(compact: true) { Name = "PinLiveStatsOnTop", Checked = true };
    private readonly RoundedButton _openFolder = new("Open folder  \u2192")
    {
        Name = "TelemetryOpenClipsFolder", Borderless = true, HoverGrow = true,
        AutoSize = false, MinimumSize = Size.Empty, Cursor = Cursors.Hand
    };

    private readonly Font _titleFont = new(UiFonts.Family, 14f, FontStyle.Bold);
    private readonly Font _pinFont = new(UiFonts.Family, 8.5f, FontStyle.Bold);
    private readonly Font _microFont = new(UiFonts.Family, 7.5f, FontStyle.Bold);
    private readonly Font _bigFont = new(UiFonts.Family, 15.5f, FontStyle.Bold);
    private readonly Font _medFont = new(UiFonts.Family, 11.5f, FontStyle.Bold);
    private readonly Font _bodyFont = new(UiFonts.Family, 8.5f);
    private readonly Font _bodyBold = new(UiFonts.Family, 8.5f, FontStyle.Bold);
    private readonly Font _badgeFont = new(UiFonts.Family, 7.75f, FontStyle.Bold);
    private readonly Icon _brand = AppBrand.CreateWindowIcon();

    private readonly DateTime _openedAt = DateTime.UtcNow;
    private readonly double[] _appCpuHistory = new double[60];
    private readonly double[] _pcCpuHistory = new double[60];
    private int _historyCount;
    private double _peakAppCpu;
    private double _pcCpu;
    private ulong _lastSysIdle, _lastSysKernel, _lastSysUser;
    private bool _hasSysSample;
    private long _pcRamTotal, _pcRamUsed;

    private TelemetrySnapshot _telemetry = new(
        0, 0, 0, 64_000_000, false, 60, "1080p", 8, "Hardware encoder", false, 60,
        "1 display", "Alt+S", "", "Processor", "Graphics", "");
    private StorageSnapshot? _storage;
    private Rectangle _storageCardRect;

    internal RecorderStatsWindow()
    {
        Name = "RecorderStatsWindow"; Text = "Bread Clip — Live Telemetry"; Icon = _brand;
        StartPosition = FormStartPosition.CenterScreen; AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(760, 580); MinimumSize = new Size(640, 510); TopMost = true;
        Padding = new Padding(16, 12, 16, 16);

        // Clean unboxed Apple header bar with live accent dot, status pill, and concentric Pin on top toggle.
        var header = new GlassPanel { Dock = DockStyle.Top, Height = 42, Margin = Padding.Empty };
        _onTop.SetBounds(0, 8, 50, 26);
        header.Resize += (_, _) => _onTop.SetBounds(Math.Max(0, header.Width - 54), 8, 50, 26);
        header.Paint += (_, args) => PaintHeader(args.Graphics, header.ClientRectangle);
        header.Controls.Add(_onTop);

        _openFolder.Font = _bodyBold;
        _openFolder.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_telemetry.ClipsDirectory) || !Directory.Exists(_telemetry.ClipsDirectory)) return;
            try { Process.Start(new ProcessStartInfo("explorer.exe", _telemetry.ClipsDirectory) { UseShellExecute = true }); }
            catch { }
        };

        _bento.Paint += (_, args) => PaintBento(args.Graphics, _bento.ClientRectangle);
        _bento.Resize += (_, _) => { PositionOverlayButtons(); _bento.Invalidate(); };
        _bento.Controls.Add(_openFolder);

        Controls.Add(_bento);
        Controls.Add(header);
        _bento.BringToFront();

        _onTop.CheckedChanged += (_, _) => TopMost = _onTop.Checked;
        SampleSystemCounters();
        WindowTheme.Apply(this);
        _openFolder.CanvasColor = WindowTheme.DeckTop;
        PositionOverlayButtons();
    }

    internal void UpdateUsage(double cpu, long ram, string profile)
    {
        SampleSystemCounters();
        PushCpu(cpu, _pcCpu);
        _telemetry = _telemetry with { AppCpu = cpu, AppRam = ram };
        _bento.Invalidate();
    }

    internal void UpdateTelemetry(TelemetrySnapshot snapshot)
    {
        SampleSystemCounters();
        PushCpu(snapshot.AppCpu, _pcCpu);
        _telemetry = snapshot;
        Invalidate(true);
    }

    internal void UpdateStorage(StorageSnapshot storage)
    {
        _storage = storage;
        _bento.Invalidate();
    }

    private void PushCpu(double appCpu, double pcCpu)
    {
        if (appCpu > _peakAppCpu) _peakAppCpu = appCpu;
        if (_historyCount < _appCpuHistory.Length)
        {
            _appCpuHistory[_historyCount] = appCpu;
            _pcCpuHistory[_historyCount] = pcCpu;
            _historyCount++;
        }
        else
        {
            Array.Copy(_appCpuHistory, 1, _appCpuHistory, 0, _appCpuHistory.Length - 1);
            Array.Copy(_pcCpuHistory, 1, _pcCpuHistory, 0, _pcCpuHistory.Length - 1);
            _appCpuHistory[^1] = appCpu;
            _pcCpuHistory[^1] = pcCpu;
        }
    }

    private void PositionOverlayButtons()
    {
        if (_bento.Width < 100 || _bento.Height < 100) return;
        const int gap = 12;
        var colW = (_bento.Width - gap) / 2;
        var rowH = (_bento.Height - gap * 2) / 3;
        _storageCardRect = new Rectangle(colW + gap, rowH + gap, _bento.Width - colW - gap, rowH);
        const int btnW = 104;
        _openFolder.SetBounds(_storageCardRect.Right - btnW - 10, _storageCardRect.Top + 8, btnW, 24);
    }

    private void PaintHeader(Graphics g, Rectangle bounds)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using (var dot = new SolidBrush(WindowTheme.Accent))
            g.FillEllipse(dot, 2, 16, 9, 9);
        var titleText = "Live Telemetry";
        var titleW = TextRenderer.MeasureText(g, titleText, _titleFont, Size.Empty, TextFormatFlags.NoPadding).Width;
        WindowTheme.DrawText(g, titleText, _titleFont, new Rectangle(18, 0, titleW + 8, bounds.Height),
            WindowTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        var statusText = _telemetry.IsRecording ? $"Recording · {_telemetry.FrameRate} FPS" : "Standby";
        var pillW = TextRenderer.MeasureText(g, statusText, _badgeFont, Size.Empty, TextFormatFlags.NoPadding).Width + 18;
        var pillRect = new RectangleF(18 + titleW + 12, (bounds.Height - 22) / 2f, pillW, 22);
        var pillAccent = _telemetry.IsRecording ? WindowTheme.RecordingActive : WindowTheme.Secondary;
        using (var pPath = WindowTheme.Round(pillRect, 11))
        using (var pFill = new SolidBrush(Color.FromArgb(36, pillAccent)))
        using (var pPen = new Pen(Color.FromArgb(95, pillAccent), 1f))
        {
            g.FillPath(pFill, pPath);
            g.DrawPath(pPen, pPath);
        }
        WindowTheme.DrawText(g, statusText, _badgeFont, Rectangle.Round(pillRect), pillAccent,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding, transparentSurface: true);

        WindowTheme.DrawText(g, "Pin on top", _pinFont, new Rectangle(Math.Max(0, bounds.Width - 134), 0, 76, bounds.Height),
            WindowTheme.Secondary, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    private void PaintBento(Graphics g, Rectangle bounds)
    {
        if (bounds.Width < 100 || bounds.Height < 100) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using (var bg = new SolidBrush(WindowTheme.Background)) g.FillRectangle(bg, bounds);

        const int gap = 12;
        var colW = (bounds.Width - gap) / 2;
        var rightW = bounds.Width - colW - gap;
        var rowH = (bounds.Height - gap * 2) / 3;
        var lastH = bounds.Height - rowH * 2 - gap * 2;

        var c1 = new Rectangle(0, 0, colW, rowH);
        var c2 = new Rectangle(colW + gap, 0, rightW, rowH);
        var c3 = new Rectangle(0, rowH + gap, colW, rowH);
        var c4 = new Rectangle(colW + gap, rowH + gap, rightW, rowH);
        var c5 = new Rectangle(0, (rowH + gap) * 2, colW, lastH);
        var c6 = new Rectangle(colW + gap, (rowH + gap) * 2, rightW, lastH);

        PaintCpuCard(g, c1);
        PaintGpuCard(g, c2);
        PaintMemoryCard(g, c3);
        PaintStorageCard(g, c4);
        PaintPacingCard(g, c5);
        PaintSessionCard(g, c6);
    }

    private static void DrawCardDeck(Graphics g, Rectangle rect)
    {
        var r = new RectangleF(rect.X + 1f, rect.Y + 1f, Math.Max(1f, rect.Width - 2f), Math.Max(1f, rect.Height - 2f));
        using var path = WindowTheme.Round(r, 16);
        if (SystemInformation.HighContrast)
        {
            using var fill = new SolidBrush(WindowTheme.Surface);
            using var edge = new Pen(WindowTheme.Border);
            g.FillPath(fill, path); g.DrawPath(edge, path);
        }
        else RecordingControlSurface.PaintDeck(g, path, r);
    }

    private static void DrawLiftedPill(Graphics g, RectangleF rect)
    {
        using var path = WindowTheme.Round(rect, 11);
        if (SystemInformation.HighContrast)
        {
            using var fill = new SolidBrush(WindowTheme.Surface);
            using var edge = new Pen(WindowTheme.Border);
            g.FillPath(fill, path); g.DrawPath(edge, path);
        }
        else RecordingControlSurface.PaintLiftedGlass(g, path, rect);
    }

    private void PaintCpuCard(Graphics g, Rectangle card)
    {
        DrawCardDeck(g, card);
        var pad = 14;
        var innerW = card.Width - pad * 2;
        WindowTheme.DrawText(g, "CPU LOAD", _microFont, new Rectangle(card.X + pad, card.Y + 12, 90, 14),
            WindowTheme.Secondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter, transparentSurface: true);
        var cpuSub = $"{ShortHardware(_telemetry.CpuModel, 22)} · {Environment.ProcessorCount} threads";
        WindowTheme.DrawText(g, cpuSub, _bodyFont, new Rectangle(card.X + pad + 78, card.Y + 11, Math.Max(1, innerW - 78), 16),
            WindowTheme.Secondary, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis, transparentSurface: true);

        var pillY = card.Y + 32;
        var pillH = Math.Clamp((card.Height - 94), 52, 68);
        var halfW = (innerW - 8) / 2f;
        var leftPill = new RectangleF(card.X + pad, pillY, halfW, pillH);
        var rightPill = new RectangleF(card.X + pad + halfW + 8, pillY, innerW - halfW - 8, pillH);
        DrawLiftedPill(g, leftPill);
        DrawLiftedPill(g, rightPill);

        WindowTheme.DrawText(g, "BREAD CLIP", _microFont, new Rectangle((int)leftPill.X + 10, (int)leftPill.Y + 5, (int)leftPill.Width - 20, 14),
            WindowTheme.Accent, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoClipping, transparentSurface: true);
        WindowTheme.DrawText(g, $"{_telemetry.AppCpu:F1}%", _bigFont, new Rectangle((int)leftPill.X + 10, (int)leftPill.Y + 17, (int)leftPill.Width - 20, 32),
            WindowTheme.Accent, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoClipping, transparentSurface: true);
        WindowTheme.DrawText(g, $"Peak {_peakAppCpu:F1}%", _bodyFont, new Rectangle((int)leftPill.X + 10, (int)leftPill.Bottom - 17, (int)leftPill.Width - 20, 15),
            WindowTheme.Secondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoClipping, transparentSurface: true);

        WindowTheme.DrawText(g, "TOTAL PC", _microFont, new Rectangle((int)rightPill.X + 10, (int)rightPill.Y + 5, (int)rightPill.Width - 20, 14),
            WindowTheme.Secondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoClipping, transparentSurface: true);
        WindowTheme.DrawText(g, $"{_pcCpu:F1}%", _bigFont, new Rectangle((int)rightPill.X + 10, (int)rightPill.Y + 17, (int)rightPill.Width - 20, 32),
            WindowTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoClipping, transparentSurface: true);
        WindowTheme.DrawText(g, "All processes", _bodyFont, new Rectangle((int)rightPill.X + 10, (int)rightPill.Bottom - 17, (int)rightPill.Width - 20, 15),
            WindowTheme.Secondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoClipping, transparentSurface: true);

        // Dual 60-second sparkline (Total PC grey + Bread Clip accent)
        var sparkY = pillY + pillH + 10;
        var sparkH = Math.Max(26, card.Bottom - sparkY - 12);
        var sparkRect = new RectangleF(card.X + pad, sparkY, innerW, sparkH);
        using (var spPath = WindowTheme.Round(sparkRect, 9))
        using (var spBg = new SolidBrush(Color.FromArgb(WindowTheme.Light ? 20 : 62, Color.Black)))
        using (var spEdge = new Pen(Color.FromArgb(24, WindowTheme.Text), 1f))
        {
            g.FillPath(spBg, spPath);
            g.DrawPath(spEdge, spPath);
            var st = g.Save();
            g.SetClip(spPath, CombineMode.Intersect);
            DrawSparkline(g, sparkRect, _pcCpuHistory, _historyCount, Color.FromArgb(110, WindowTheme.Secondary), fill: true);
            DrawSparkline(g, sparkRect, _appCpuHistory, _historyCount, WindowTheme.Accent, fill: false);
            g.Restore(st);
        }
    }

    private static void DrawSparkline(Graphics g, RectangleF rect, double[] values, int count, Color color, bool fill)
    {
        if (count < 2) return;
        var pts = new PointF[count];
        for (var i = 0; i < count; i++)
        {
            var x = rect.X + (rect.Width * i / Math.Max(1, count - 1));
            var norm = Math.Clamp(values[i] / 100d, 0, 1);
            var y = rect.Bottom - 3f - (float)(norm * (rect.Height - 8f));
            pts[i] = new PointF(x, y);
        }
        if (fill)
        {
            var poly = new PointF[count + 2];
            Array.Copy(pts, poly, count);
            poly[count] = new PointF(pts[^1].X, rect.Bottom);
            poly[count + 1] = new PointF(pts[0].X, rect.Bottom);
            using var brush = new SolidBrush(Color.FromArgb(28, color));
            g.FillPolygon(brush, poly);
        }
        using var pen = new Pen(color, fill ? 1.5f : 2f) { LineJoin = LineJoin.Round };
        g.DrawLines(pen, pts);
    }

    private void PaintGpuCard(Graphics g, Rectangle card)
    {
        DrawCardDeck(g, card);
        var pad = 14;
        var innerW = card.Width - pad * 2;
        WindowTheme.DrawText(g, "GPU & ENCODER", _microFont, new Rectangle(card.X + pad, card.Y + 12, 120, 14),
            WindowTheme.Secondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter, transparentSurface: true);

        var badgeText = _telemetry.EncoderName.Contains("NVENC", StringComparison.OrdinalIgnoreCase) ? "NVENC H.264" : "Hardware H.264";
        var badgeW = TextRenderer.MeasureText(g, badgeText, _badgeFont, Size.Empty, TextFormatFlags.NoPadding).Width + 14;
        var badgeRect = new RectangleF(card.Right - pad - badgeW, card.Y + 9, badgeW, 20);
        using (var bp = WindowTheme.Round(badgeRect, 10))
        using (var bf = new SolidBrush(Color.FromArgb(42, WindowTheme.Accent)))
        using (var be = new Pen(Color.FromArgb(100, WindowTheme.Accent), 1f))
        {
            g.FillPath(bf, bp); g.DrawPath(be, bp);
        }
        WindowTheme.DrawText(g, badgeText, _badgeFont, Rectangle.Round(badgeRect), WindowTheme.Accent,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding, transparentSurface: true);

        WindowTheme.DrawText(g, ShortHardware(_telemetry.GpuModel, 38), _bodyBold, new Rectangle(card.X + pad, card.Y + 32, innerW, 18),
            WindowTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis, transparentSurface: true);

        var pillY = card.Y + 54;
        var pillH = Math.Clamp(card.Height - 108, 44, 58);
        var col3W = (innerW - 16) / 3f;
        var items = new (string Label, string Val, Color Tone)[]
        {
            ("RATE", $"{_telemetry.FrameRate} FPS", WindowTheme.Text),
            ("BITRATE", $"{_telemetry.BitrateMbps} Mb/s", WindowTheme.Text),
            ("STATE", _telemetry.IsRecording ? "Active" : "Idle", _telemetry.IsRecording ? WindowTheme.RecordingActive : WindowTheme.Secondary)
        };
        for (var i = 0; i < 3; i++)
        {
            var r = new RectangleF(card.X + pad + i * (col3W + 8), pillY, col3W, pillH);
            DrawLiftedPill(g, r);
            WindowTheme.DrawText(g, items[i].Label, _microFont, new Rectangle((int)r.X + 9, (int)r.Y + 7, (int)r.Width - 16, 12),
                WindowTheme.Secondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter, transparentSurface: true);
            WindowTheme.DrawText(g, items[i].Val, _medFont, new Rectangle((int)r.X + 9, (int)r.Y + 21, (int)r.Width - 16, 22),
                items[i].Tone, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis, transparentSurface: true);
        }

        var footY = pillY + pillH + 10;
        var footRect = new RectangleF(card.X + pad, footY, innerW, Math.Max(26, card.Bottom - footY - 12));
        DrawLiftedPill(g, footRect);
        DrawKvRow(g, Rectangle.Round(footRect), "Output profile", $"{_telemetry.QualityLabel} · {_telemetry.FrameRate} FPS · {_telemetry.BitrateMbps} Mb/s");
    }

    private void PaintMemoryCard(Graphics g, Rectangle card)
    {
        DrawCardDeck(g, card);
        var pad = 14;
        var innerW = card.Width - pad * 2;
        WindowTheme.DrawText(g, "MEMORY & BUFFER", _microFont, new Rectangle(card.X + pad, card.Y + 12, 130, 14),
            WindowTheme.Secondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter, transparentSurface: true);

        var pcPct = _pcRamTotal > 0 ? (int)Math.Round(_pcRamUsed * 100d / _pcRamTotal) : 0;
        var ramSummary = _pcRamTotal > 0
            ? $"{_pcRamUsed / 1_073_741_824.0:F1} / {_pcRamTotal / 1_073_741_824.0:F1} GB ({pcPct}%)"
            : "System RAM";
        WindowTheme.DrawText(g, ramSummary, _bodyFont, new Rectangle(card.X + pad + 120, card.Y + 11, Math.Max(1, innerW - 120), 16),
            WindowTheme.Secondary, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis, transparentSurface: true);

        var pillY = card.Y + 34;
        var pillH = Math.Clamp(card.Height - 92, 48, 64);
        var col3W = (innerW - 16) / 3f;
        var cols = new (string Label, string Val)[]
        {
            ("APP RAM", DashboardView.SizeLabel(_telemetry.AppRam)),
            ("PRIVATE", DashboardView.SizeLabel(_telemetry.PrivateRam)),
            ("BUFFER", DashboardView.SizeLabel(_telemetry.EstimatedClipBytes))
        };
        for (var i = 0; i < 3; i++)
        {
            var r = new RectangleF(card.X + pad + i * (col3W + 8), pillY, col3W, pillH);
            DrawLiftedPill(g, r);
            WindowTheme.DrawText(g, cols[i].Label, _microFont, new Rectangle((int)r.X + 9, (int)r.Y + 8, (int)r.Width - 16, 12),
                i == 0 ? WindowTheme.Accent : WindowTheme.Secondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter, transparentSurface: true);
            WindowTheme.DrawText(g, cols[i].Val, _medFont, new Rectangle((int)r.X + 9, (int)r.Y + 24, (int)r.Width - 16, 24),
                WindowTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis, transparentSurface: true);
        }

        var barY = pillY + pillH + 14;
        var appFrac = _pcRamTotal > 0 ? Math.Clamp(_telemetry.AppRam / (double)_pcRamTotal, 0.015, 1) : 0.02;
        var otherFrac = _pcRamTotal > 0 ? Math.Clamp((_pcRamUsed - _telemetry.AppRam) / (double)_pcRamTotal, 0, 1 - appFrac) : 0.4;
        DrawSegmentedBar(g, new RectangleF(card.X + pad, barY, innerW, 8), appFrac, otherFrac);

        var freeGb = _pcRamTotal > 0 ? (_pcRamTotal - _pcRamUsed) / 1_073_741_824.0 : 0;
        WindowTheme.DrawText(g, "Accent = Bread Clip · Grey = Other apps", _bodyFont, new Rectangle(card.X + pad, barY + 14, innerW - 90, 16),
            WindowTheme.Secondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis, transparentSurface: true);
        WindowTheme.DrawText(g, $"{freeGb:F1} GB free", _bodyFont, new Rectangle(card.Right - pad - 90, barY + 14, 90, 16),
            WindowTheme.Secondary, TextFormatFlags.Right | TextFormatFlags.VerticalCenter, transparentSurface: true);
    }

    private void PaintStorageCard(Graphics g, Rectangle card)
    {
        DrawCardDeck(g, card);
        var pad = 14;
        var innerW = card.Width - pad * 2;
        var drive = !string.IsNullOrWhiteSpace(_telemetry.ClipsDirectory) && _telemetry.ClipsDirectory.Length >= 2
            ? _telemetry.ClipsDirectory[..2].ToUpperInvariant() : "C:";
        WindowTheme.DrawText(g, $"CLIPS STORAGE · {drive}", _microFont, new Rectangle(card.X + pad, card.Y + 12, 160, 14),
            WindowTheme.Secondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter, transparentSurface: true);

        var clipBytes = _storage?.ClipBytes ?? 0;
        var freeBytes = _storage?.FreeBytes ?? 0;
        var totalBytes = _storage?.TotalBytes ?? 1;
        var files = _storage?.Files ?? 0;
        var usedPct = totalBytes > 0 ? (int)Math.Round((totalBytes - freeBytes) * 100d / totalBytes) : 0;
        var estPerClip = Math.Max(1_000_000L, _telemetry.EstimatedClipBytes);
        var remainingClips = freeBytes / estPerClip;

        var topY = card.Y + 34;
        WindowTheme.DrawText(g, DashboardView.SizeLabel(clipBytes), _bigFont, new Rectangle(card.X + pad, topY, innerW / 2, 32),
            WindowTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoClipping, transparentSurface: true);
        WindowTheme.DrawText(g, $"{files} saved {(files == 1 ? "clip" : "clips")}", _bodyFont, new Rectangle(card.X + pad, topY + 32, innerW / 2, 16),
            WindowTheme.Secondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter, transparentSurface: true);

        WindowTheme.DrawText(g, DashboardView.SizeLabel(freeBytes), _bigFont, new Rectangle(card.X + pad + innerW / 2, topY, innerW / 2, 32),
            WindowTheme.RecordingActive, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoClipping, transparentSurface: true);
        WindowTheme.DrawText(g, "Free on drive", _bodyFont, new Rectangle(card.X + pad + innerW / 2, topY + 32, innerW / 2, 16),
            WindowTheme.Secondary, TextFormatFlags.Right | TextFormatFlags.VerticalCenter, transparentSurface: true);

        var barY = topY + 58;
        var clipsFrac = totalBytes > 0 ? Math.Clamp(clipBytes / (double)totalBytes, clipBytes > 0 ? 0.02 : 0, 1) : 0;
        var otherFrac = totalBytes > 0 ? Math.Clamp((totalBytes - freeBytes - clipBytes) / (double)totalBytes, 0, 1 - clipsFrac) : 0;
        DrawSegmentedBar(g, new RectangleF(card.X + pad, barY, innerW, 8), clipsFrac, otherFrac);

        WindowTheme.DrawText(g, $"{usedPct}% disk used", _bodyFont, new Rectangle(card.X + pad, barY + 14, innerW / 2, 16),
            WindowTheme.Secondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter, transparentSurface: true);
        WindowTheme.DrawText(g, $"~{remainingClips:N0} clips remaining", _bodyFont, new Rectangle(card.X + pad + innerW / 2, barY + 14, innerW / 2, 16),
            WindowTheme.Secondary, TextFormatFlags.Right | TextFormatFlags.VerticalCenter, transparentSurface: true);
    }

    private void PaintPacingCard(Graphics g, Rectangle card)
    {
        DrawCardDeck(g, card);
        var pad = 14;
        var innerW = card.Width - pad * 2;
        WindowTheme.DrawText(g, "CAPTURE & AUDIO HEALTH", _microFont, new Rectangle(card.X + pad, card.Y + 12, 170, 14),
            WindowTheme.Secondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter, transparentSurface: true);
        if (_telemetry.GamingModeActive)
            WindowTheme.DrawText(g, "Gaming Mode active", _microFont, new Rectangle(card.X + pad, card.Y + 12, innerW, 14),
                WindowTheme.Secondary, TextFormatFlags.Right | TextFormatFlags.VerticalCenter, transparentSurface: true);

        var box = new RectangleF(card.X + pad, card.Y + 34, innerW, Math.Max(40, card.Height - 48));
        DrawLiftedPill(g, box);
        var rowH = (int)(box.Height / 3f);
        DrawKvRow(g, new Rectangle((int)box.X, (int)box.Y, (int)box.Width, rowH),
            "Frame pacing", _telemetry.IsRecording ? $"Target {_telemetry.FrameRate} FPS · {_telemetry.CaptureBacklogDrops:N0} backlog drops" : "Paused (idle 0% capture)");
        DrawKvRow(g, new Rectangle((int)box.X, (int)box.Y + rowH, (int)box.Width, rowH),
            "Audio capture", _telemetry.IncludeMic ? "48 kHz WASAPI · Loopback + Mic" : "48 kHz WASAPI · Loopback");
        DrawKvRow(g, new Rectangle((int)box.X, (int)box.Y + rowH * 2, (int)box.Width, (int)box.Height - rowH * 2),
            "Rolling history", $"{ReplayDuration.Clock(TimeSpan.FromSeconds(_telemetry.ReplaySeconds))} buffer");
    }

    private void PaintSessionCard(Graphics g, Rectangle card)
    {
        DrawCardDeck(g, card);
        var pad = 14;
        var innerW = card.Width - pad * 2;
        WindowTheme.DrawText(g, "ACTIVE GAME & SESSION", _microFont, new Rectangle(card.X + pad, card.Y + 12, 160, 14),
            WindowTheme.Secondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter, transparentSurface: true);

        var uptime = DateTime.UtcNow - _openedAt;
        var upText = uptime.TotalHours >= 1 ? $"Open {(int)uptime.TotalHours}h {uptime.Minutes}m" : $"Open {Math.Max(1, (int)uptime.TotalMinutes)}m";
        WindowTheme.DrawText(g, upText, _bodyFont, new Rectangle(card.Right - pad - 90, card.Y + 11, 90, 16),
            WindowTheme.Secondary, TextFormatFlags.Right | TextFormatFlags.VerticalCenter, transparentSurface: true);

        var box = new RectangleF(card.X + pad, card.Y + 34, innerW, Math.Max(40, card.Height - 48));
        DrawLiftedPill(g, box);
        var rowH = (int)(box.Height / 3f);
        DrawKvRow(g, new Rectangle((int)box.X, (int)box.Y, (int)box.Width, rowH),
            "Detected game", string.IsNullOrWhiteSpace(_telemetry.ActiveGame) ? "No game detected" : _telemetry.ActiveGame);
        DrawKvRow(g, new Rectangle((int)box.X, (int)box.Y + rowH, (int)box.Width, rowH),
            "Capture target", _telemetry.TargetSummary);
        DrawKvRow(g, new Rectangle((int)box.X, (int)box.Y + rowH * 2, (int)box.Width, (int)box.Height - rowH * 2),
            "Save shortcut", _telemetry.Shortcut);
    }

    private void DrawKvRow(Graphics g, Rectangle row, string key, string value)
    {
        var padX = 11;
        var keyW = 104;
        WindowTheme.DrawText(g, key, _bodyFont, new Rectangle(row.X + padX, row.Y, keyW, row.Height),
            WindowTheme.Secondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis, transparentSurface: true);
        WindowTheme.DrawText(g, value, _bodyBold, new Rectangle(row.X + padX + keyW, row.Y, Math.Max(1, row.Width - padX * 2 - keyW), row.Height),
            WindowTheme.Text, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis, transparentSurface: true);
    }

    private static void DrawSegmentedBar(Graphics g, RectangleF bar, double accentFrac, double otherFrac)
    {
        using var trackPath = WindowTheme.Round(bar, bar.Height / 2f);
        using (var trackBrush = new SolidBrush(Color.FromArgb(WindowTheme.Light ? 24 : 30, WindowTheme.Text)))
            g.FillPath(trackBrush, trackPath);

        var state = g.Save();
        g.SetClip(trackPath, CombineMode.Intersect);
        var appW = (float)(bar.Width * Math.Clamp(accentFrac, 0, 1));
        var otherW = (float)(bar.Width * Math.Clamp(otherFrac, 0, 1 - accentFrac));
        if (otherW > 0.5f)
        {
            using var otherBrush = new SolidBrush(Color.FromArgb(WindowTheme.Light ? 56 : 68, WindowTheme.Text));
            g.FillRectangle(otherBrush, bar.X + appW, bar.Y, otherW, bar.Height);
        }
        if (appW > 0.5f)
        {
            using var appBrush = new SolidBrush(WindowTheme.Accent);
            g.FillRectangle(appBrush, bar.X, bar.Y, appW, bar.Height);
        }
        g.Restore(state);
    }

    private static string ShortHardware(string text, int max)
    {
        if (string.IsNullOrWhiteSpace(text)) return "Detecting…";
        var cleaned = text.Replace("(R)", "").Replace("(TM)", "").Replace("  ", " ").Trim();
        return cleaned.Length <= max ? cleaned : cleaned[..(max - 1)] + "…";
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatusEx
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    private void SampleSystemCounters()
    {
        if (GetSystemTimes(out var idle, out var kernel, out var user))
        {
            if (_hasSysSample)
            {
                var dIdle = idle - _lastSysIdle;
                var dKernel = kernel - _lastSysKernel;
                var dUser = user - _lastSysUser;
                var total = dKernel + dUser;
                if (total > 0)
                    _pcCpu = Math.Clamp((total - dIdle) * 100d / total, 0, 100);
            }
            _lastSysIdle = idle; _lastSysKernel = kernel; _lastSysUser = user;
            _hasSysSample = true;
        }
        var mem = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (GlobalMemoryStatusEx(ref mem) && mem.TotalPhys > 0)
        {
            _pcRamTotal = (long)mem.TotalPhys;
            _pcRamUsed = (long)(mem.TotalPhys - mem.AvailPhys);
        }
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); WindowTheme.DarkTitleBar(this); }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _brand.Dispose(); _titleFont.Dispose(); _pinFont.Dispose(); _microFont.Dispose();
            _bigFont.Dispose(); _medFont.Dispose(); _bodyFont.Dispose(); _bodyBold.Dispose(); _badgeFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
