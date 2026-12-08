using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

internal sealed class SystemSpecsCard : GlassPanel
{
    internal const int CardHeight = 296;
    private sealed record SpecRow(string Label, string Icon, RichTextBox Value);
    private sealed record DisplayChip(string Name, string Resolution, string Refresh, bool IsFirst);
    private readonly List<SpecRow> _rows = [];
    private readonly List<DisplayChip> _displayChips = [];
    private Font _heading = UiScale.DensityFont(12f, 1f, FontStyle.Bold, minPt: 8f);
    private Font _caption = UiScale.DensityFont(8f, 1f, minPt: 6.25f);
    private Font _body = UiScale.DensityFont(10.25f, 1f, FontStyle.Bold, minPt: 7.25f);
    private Font _chipLabel = UiScale.DensityFont(7.5f, 1f, FontStyle.Bold, minPt: 6.0f);
    private Font _chipValue = UiScale.DensityFont(9.25f, 1f, FontStyle.Bold, minPt: 6.75f);
    private readonly RoundedButton _copy = new RoundedButton("Copy specifications")
    { AutoSize = false, MinimumSize = Size.Empty, Name = "CopySystemSpecifications", RaisedSurface = true, HoverGrow = true }.WithIcon("\uE8C8", true);
    private readonly UiMotion _copyFeedback = new();
    private double _copyProgress;
    private readonly System.Windows.Forms.Timer _copyReset = new() { Interval = 1300 };
    private SystemSpecs _specs = SystemSpecs.Loading;

    private float _density=1;
    private string _fontFamily = UiFonts.StyleFamily;
    private int _measurementWidth;
    private readonly Dictionary<(int Width, int DensityKey, int MeasureWidth, string Family, bool Machined), int> _heightCache = [];
    internal void SetMeasurementWidth(int width){if(_measurementWidth==width)return;_measurementWidth=width;PerformLayout();}
    private int P(int value)=>(int)Math.Round(value*_density);
    private int DisplayPillHeight(int capH, int valH)
    {
        var chipRows = (_displayChips.Count + 1) / 2;
        var chipsTop = P(8) + capH + P(3);
        var chipH = Math.Max(P(40), capH + valH + P(4));
        return chipsTop + chipRows * chipH + Math.Max(0, chipRows - 1) * P(6) + P(14);
    }
    private bool _machinedTypography;
    internal void RefreshMaterialTypography() => SetDensity(_density);
    private static Font ResolveFont(Func<Font> create, Func<Font> fallback)
    {
        try
        {
            var font = create();
            if (UiScale.IsFontRenderable(font)) return font;
        }
        catch (ArgumentException) { }
        return fallback();
    }
    internal void SetDensity(float density)
    {
        var machined = DashboardWidgetSurface.Toaster;
        if (Math.Abs(_density - density) < 0.004f && _fontFamily == UiFonts.StyleFamily && _machinedTypography == machined &&
            UiScale.IsFontRenderable(_body)) return;
        _density = density;
        _fontFamily = UiFonts.StyleFamily;
        _machinedTypography = machined;
        _heading = ResolveFont(() => UiScale.DensityFont(12f, density, FontStyle.Bold, minPt: 8f), () => UiScale.DensityFont(12f, density, FontStyle.Bold, minPt: 8f, familyOverride: "Segoe UI"));
        _caption = ResolveFont(() => UiScale.DensityFont(8f, density, minPt: 6.25f), () => UiScale.DensityFont(8f, density, minPt: 6.25f, familyOverride: "Segoe UI"));
        _body = ResolveBodyFont(density, machined);
        _chipLabel = ResolveFont(() => UiScale.DensityFont(7.5f, density, FontStyle.Bold, minPt: 6.0f), () => UiScale.DensityFont(7.5f, density, FontStyle.Bold, minPt: 6.0f, familyOverride: "Segoe UI"));
        _chipValue = ResolveFont(() => UiScale.DensityFont(9.25f, density, FontStyle.Bold, minPt: 6.75f), () => UiScale.DensityFont(9.25f, density, FontStyle.Bold, minPt: 6.75f, familyOverride: "Segoe UI"));
        SuspendLayout();
        try { foreach (var row in _rows) row.Value.Font = _body; }
        finally { ResumeLayout(false); }
        PerformLayout(); Invalidate();
    }
    private Font ResolveBodyFont(float density, bool machined)
    {
        var body = ResolveFont(() => UiScale.DensityFont(10.25f, density, FontStyle.Bold, minPt: 7.25f), () => UiScale.DensityFont(10.25f, density, FontStyle.Bold, minPt: 7.25f, familyOverride: "Segoe UI"));
        if (!machined) return body;
        var reducedPixels = body.Size * .75f;
        var readableFloor = UiFonts.PixelsAt100Percent(7.25f);
        return ResolveFont(() => UiScale.PixelFont(Math.Max(reducedPixels, readableFloor), FontStyle.Bold), () => UiScale.PixelFont(Math.Max(reducedPixels, readableFloor), FontStyle.Bold, "Segoe UI"));
    }
    internal SystemSpecsCard()
    {
        Name = "DashboardSpecifications";
        _copy.MinimumSize = Size.Empty;
        _copy.CornerRadius = 6;
        _copy.SurfaceOwner = this;
        _copy.IconPainter = PaintCopyIcon;
        Controls.Add(_copy);
        _copy.AccessibleDescription = "Copy all specifications. Individual values can also be selected and copied.";
        _copy.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(_specs.Description);
                ShowCopyConfirmation();
            }
            catch (System.Runtime.InteropServices.ExternalException) { RestoreCopyIcon(); _rows.FirstOrDefault()?.Value.Focus(); }
        };
        _copyReset.Tick += (_, _) =>
        {
            _copyReset.Stop();
            AnimateCopyIcon(0);
        };
        UpdateSpecs(_specs);
    }

    internal void ShowCopyConfirmation()
    {
        _copyReset.Stop(); _copy.UpdateIcon("\uE73E"); _copy.Text = "Copied";
        AnimateCopyIcon(1);
        _copyReset.Start();
    }

    private void RestoreCopyIcon()
    {
        _copyReset.Stop(); _copyFeedback.Stop(); _copy.UpdateIcon("\uE8C8");
        _copyProgress = 0;
        _copy.AccentTint = null; _copy.Text = "Copy specifications";
    }

    private void AnimateCopyIcon(double target)
    {
        var from = _copyProgress;
        _copyFeedback.Start(260, t =>
        {
            _copyProgress = from + (target - from) * t;
            _copy.AccentTint = WindowTheme.Blend(WindowTheme.Secondary, WindowTheme.Success, _copyProgress);
            _copy.Invalidate();
        }, target == 0 ? RestoreCopyIcon : null);
    }

    private void PaintCopyIcon(Graphics graphics, Rectangle bounds, Color color)
    {
        var state = graphics.Save();
        var size = Math.Min(bounds.Width, bounds.Height) * .68f;
        graphics.TranslateTransform(bounds.Left + (bounds.Width - size) / 2, bounds.Top + (bounds.Height - size) / 2);
        graphics.ScaleTransform(size / 24, size / 24);
        using var pen = new Pen(color, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        PointF[] copy = [new(7, 6), new(20, 6), new(20, 21), new(7, 21), new(7, 6)];
        PointF[] tick = [new(20, 7), new(20, 7), new(10, 17), new(5, 12), new(5, 12)];
        var points = new PointF[copy.Length];
        for (var index = 0; index < points.Length; index++)
            points[index] = new((float)(copy[index].X + (tick[index].X - copy[index].X) * _copyProgress),
                (float)(copy[index].Y + (tick[index].Y - copy[index].Y) * _copyProgress));
        using var rear = new Pen(Color.FromArgb((int)(255 * (1 - _copyProgress)), color), 1.7f)
            { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        graphics.DrawLines(rear, [new PointF(4, 17), new(3, 17), new(3, 2), new(16, 2), new(16, 3)]);
        graphics.DrawLines(pen, points);
        graphics.Restore(state);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        if (!Visible && _copyReset is not null) RestoreCopyIcon();
        base.OnVisibleChanged(e);
    }

    private static string SimplifySpec(string label, string raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.StartsWith("Detecting", StringComparison.OrdinalIgnoreCase)) return raw;
        var s = raw.Replace("(R)", "").Replace("(TM)", "").Replace("(C)", "").Trim();
        switch (label)
        {
            case "CPU":
                s = System.Text.RegularExpressions.Regex.Replace(s, @"\b\d+-Core\b", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                s = System.Text.RegularExpressions.Regex.Replace(s, @"\b(AMD|Intel|Core|Processor|CPU|with Radeon Graphics)\b", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                var at = s.IndexOf('@');
                if (at > 0) s = s[..at];
                break;
            case "GPU":
                // Keep primary discrete GPU cleanly if integrated graphics are appended with " + ".
                var plus = s.IndexOf(" + ", StringComparison.Ordinal);
                if (plus > 0) s = s[..plus];
                s = System.Text.RegularExpressions.Regex.Replace(s, @"\b(NVIDIA|GeForce|AMD|Radeon|Intel|Graphics)\b", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                break;
            case "Displays":
            {
                // Format each display distinctly inside the full-width Displays pill (e.g. "#1 1080p 240Hz  |  #2 1440p 240Hz").
                var matches = System.Text.RegularExpressions.Regex.Matches(s,
                    @"DISPLAY(\d+)\s*[·•-]?\s*([0-9]+\s*[×x]\s*[0-9]+)\s*[·•@]?\s*([0-9]+\s*Hz)?",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (matches.Count > 0)
                {
                    var parts = new List<string>(matches.Count);
                    foreach (System.Text.RegularExpressions.Match m in matches)
                    {
                        var num = m.Groups[1].Value;
                        var res = m.Groups[2].Value.Replace(" ", "").Replace("×", "x");
                        res = res switch
                        {
                            "3840x2160" or "2160x3840" => "4K",
                            "2560x1440" or "1440x2560" => "1440p",
                            "1920x1080" or "1080x1920" => "1080p",
                            "3440x1440" => "UWQHD",
                            _ => res
                        };
                        var hz = m.Groups[3].Value.Replace(" ", "");
                        parts.Add(hz.Length > 0 ? $"#{num} {res} {hz}" : $"#{num} {res}");
                    }
                    s = string.Join("   |   ", parts);
                }
                else
                {
                    s = s.Replace("3840 × 2160", "4K").Replace("3840x2160", "4K")
                         .Replace("2560 × 1440", "1440p").Replace("2560x1440", "1440p")
                         .Replace("1920 × 1080", "1080p").Replace("1920x1080", "1080p")
                         .Replace("1080 × 1920", "1080p").Replace("1080x1920", "1080p")
                         .Replace(" @ ", " ").Replace(" Hz", "Hz");
                }
                break;
            }
            case "Motherboard":
                s = s.Replace("Micro-Star International Co., Ltd.", "MSI")
                     .Replace("ASUSTeK COMPUTER INC.", "ASUS")
                     .Replace("Gigabyte Technology Co., Ltd.", "Gigabyte");
                s = System.Text.RegularExpressions.Regex.Replace(s, @"\s*\([^)]*\)", "");
                break;
        }
        return System.Text.RegularExpressions.Regex.Replace(s, @"\s{2,}", " ").Trim(' ', '-', '+', '·');
    }

    private static List<DisplayChip> ParseDisplayChips(string raw)
    {
        var chips = new List<DisplayChip>();
        if (string.IsNullOrWhiteSpace(raw) || raw.StartsWith("Detecting", StringComparison.OrdinalIgnoreCase) || raw.StartsWith("Not reported", StringComparison.OrdinalIgnoreCase))
            return chips;
        var matches = System.Text.RegularExpressions.Regex.Matches(raw,
            @"DISPLAY(\d+)\s*[·•-]?\s*([0-9]+)\s*[×x]\s*([0-9]+)\s*[·•@]?\s*([0-9]+\s*Hz)?",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        for (var i = 0; i < matches.Count; i++)
        {
            var m = matches[i];
            var num = m.Groups[1].Value;
            var res = $"{m.Groups[2].Value} × {m.Groups[3].Value}";
            var hz = m.Groups[4].Value.Replace(" ", "");
            chips.Add(new($"#{num}", res, hz, i == 0));
        }
        return chips;
    }

    internal void UpdateSpecs(SystemSpecs specs)
    {
        _specs = specs;
        _displayChips.Clear();
        _displayChips.AddRange(ParseDisplayChips(specs.Monitors));
        SuspendLayout();
        foreach (var row in _rows) { Controls.Remove(row.Value); row.Value.Dispose(); }
        _rows.Clear();
        var entries = new List<(string Label, string Icon, string Value)>
        {
            ("CPU", "\uE9D9", specs.Cpu), ("GPU", "\uE950", specs.Gpu),
            ("RAM", "\uEBD4", specs.Ram), ("Motherboard", "\uE964", specs.Motherboard),
            ("Displays", "\uE7F4", specs.Monitors)
        };
        if (specs.PowerSupply.Length > 0) entries.Add(("Power supply", "\uE945", specs.PowerSupply));
        foreach (var entry in entries)
        {
            var display = SimplifySpec(entry.Label, entry.Value);
            var text = new RichTextBox
            {
                Name = "Spec" + entry.Label.Replace(" ", ""), Text = display, Font = _body,
                ReadOnly = true, BorderStyle = BorderStyle.None, DetectUrls = false, WordWrap = true,
                ScrollBars = RichTextBoxScrollBars.None, BackColor = WindowTheme.Surface, ForeColor = WindowTheme.Text,
                AccessibleName = entry.Label + ". Select text and press Control C to copy.",
                Visible = !(entry.Label == "Displays" && _displayChips.Count > 0)
            };
            text.AccessibleDescription = entry.Value;
            _rows.Add(new(entry.Label, entry.Icon, text));
            Controls.Add(text);
        }
        ResumeLayout(true);
        Invalidate();
    }

    private readonly List<Rectangle> _pillBounds = [];

    private static int ScalePx(int value, float density) => (int)Math.Round(value * density);
    private int DisplayPillHeightAt(int capH, int valH, float density)
    {
        var chipRows = (_displayChips.Count + 1) / 2;
        var chipsTop = ScalePx(8, density) + capH + ScalePx(3, density);
        var chipH = Math.Max(ScalePx(40, density), capH + valH + ScalePx(4, density));
        return chipsTop + chipRows * chipH + Math.Max(0, chipRows - 1) * ScalePx(6, density) + ScalePx(14, density);
    }
    private List<(int First, int Second, Rectangle RectA, Rectangle RectB)> ComputePillGrid(int totalWidth)
        => ComputePillGridAt(totalWidth, _density, _caption, _body);
    private List<(int First, int Second, Rectangle RectA, Rectangle RectB)> ComputePillGridAt(int totalWidth, float density, Font captionFont, Font bodyFont)
    {
        var result = new List<(int, int, Rectangle, Rectangle)>();
        var pad = ScalePx(13, density);
        var gap = ScalePx(10, density);
        var innerW = Math.Max(ScalePx(60, density), totalWidth - pad * 2);
        var colW = Math.Max(ScalePx(40, density), (innerW - gap) / 2);
        var capH = Math.Max(ScalePx(14, density), captionFont.Height + 1);
        var valH = Math.Max(ScalePx(20, density), bodyFont.Height + 2);
        var headerH = Math.Max(ScalePx(23, density), capH + ScalePx(7, density));
        var vPad = ScalePx(9, density);
        var iconReserve = ScalePx(26, density);
        var top = ScalePx(56, density) + pad;
        for (var i = 0; i < _rows.Count; i += 2)
        {
            var hasPair = i + 1 < _rows.Count;
            if (hasPair)
            {
                var h1 = _rows[i].Label == "Displays" && _displayChips.Count > 0
                    ? DisplayPillHeightAt(capH, Math.Max(ScalePx(20, density), bodyFont.Height + 2), density)
                    : headerH + ValueHeightAt(_rows[i], Math.Max(ScalePx(20, density), colW - iconReserve), bodyFont, density) + vPad;
                var h2 = headerH + ValueHeightAt(_rows[i + 1], Math.Max(ScalePx(20, density), innerW - gap - colW - iconReserve), bodyFont, density) + vPad;
                var rowH = Math.Max(ScalePx(56, density), Math.Max(h1, h2));
                var rA = new Rectangle(pad, top, colW, rowH);
                var rB = new Rectangle(pad + colW + gap, top, innerW - gap - colW, rowH);
                result.Add((i, i + 1, rA, rB));
                top += rowH + gap;
            }
            else
            {
                int rowH;
                if (_rows[i].Label == "Displays" && _displayChips.Count > 0)
                    rowH = DisplayPillHeightAt(capH, valH, density);
                else
                    rowH = Math.Max(ScalePx(54, density), headerH + ValueHeightAt(_rows[i], Math.Max(ScalePx(20, density), innerW - iconReserve), bodyFont, density) + vPad);
                var rA = new Rectangle(pad, top, innerW, rowH);
                result.Add((i, -1, rA, Rectangle.Empty));
                top += rowH + gap;
            }
        }
        return result;
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_copy is null) return;
        _pillBounds.Clear();
        for (var k = 0; k < _rows.Count; k++) _pillBounds.Add(Rectangle.Empty);
        var capH = Math.Max(P(14), _caption.Height + 1);
        var headerOff = Math.Max(P(23), capH + P(7));
        var grid = ComputePillGrid(Width);
        foreach (var (first, second, rA, rB) in grid)
        {
            _pillBounds[first] = rA;
            _rows[first].Value.SetBounds(rA.X + P(14), rA.Y + headerOff, Math.Max(P(10), rA.Width - P(26)), Math.Max(P(16), rA.Height - headerOff - P(6)));
            if (second >= 0)
            {
                _pillBounds[second] = rB;
                _rows[second].Value.SetBounds(rB.X + P(14), rB.Y + headerOff, Math.Max(P(10), rB.Width - P(26)), Math.Max(P(16), rB.Height - headerOff - P(6)));
            }
        }
        var copyS = Math.Max(24, P(30));
        _copy.SetBounds(Width - copyS - P(8), P(16), copyS, copyS);
    }

    private int ValueHeightAt(SpecRow row, int width, Font bodyFont, float density) => Math.Max(ScalePx(16, density),
        TextRenderer.MeasureText(row.Value.Text, bodyFont, new Size(_measurementWidth > 0 ? Math.Min(width, _measurementWidth) : width, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height + ScalePx(3, density));

    internal int HeightForWidth(int width) => HeightForWidth(width, _density);
    internal int HeightForWidth(int width, float density)
    {
        var machined = DashboardWidgetSurface.Toaster;
        var key = (width, (int)Math.Round(density * 1000f), _measurementWidth, UiFonts.StyleFamily, machined);
        if (_heightCache.TryGetValue(key, out var cached)) return cached;
        var capFont = Math.Abs(_density - density) < 0.004f ? _caption : ResolveFont(() => UiScale.DensityFont(8f, density, minPt: 6.25f), () => UiScale.DensityFont(8f, density, minPt: 6.25f, familyOverride: "Segoe UI"));
        var bodyFont = Math.Abs(_density - density) < 0.004f ? _body : ResolveBodyFont(density, machined);
        var grid = ComputePillGridAt(width, density, capFont, bodyFont);
        var height = grid.Count == 0
            ? ScalePx(80, density)
            : Math.Max(ScalePx(CardHeight, density), Math.Max(grid[^1].RectA.Bottom, grid[^1].RectB.Bottom) + ScalePx(16, density));
        if (_heightCache.Count >= 64) _heightCache.Clear();
        _heightCache[key] = height;
        return height;
    }

    protected override void OnPaintBackground(PaintEventArgs e) => WindowTheme.ClearCanvas(e.Graphics, WindowTheme.Background);
    internal void PaintSurface(Graphics g) => DashboardWidgetSurface.PaintShell(g, Width, Height, _density);
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        PaintSurface(g);

        TextRenderer.DrawText(g, DashboardWidgetSurface.Toaster ? "SPECS" : "Specs", _heading, new Rectangle(P(16), P(14), Math.Max(P(1), Width - P(60)), P(33)), DashboardWidgetSurface.ChassisInk,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        DashboardWidgetSurface.PaintWell(g, new Rectangle(P(12), P(57), Math.Max(1, Width - P(24)), Math.Max(1, Height - P(69))), P(12), _density);
        var pillFace = DashboardWidgetSurface.WellColor;
        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            if (row.Value.BackColor != pillFace) row.Value.BackColor = pillFace;
            if (row.Value.ForeColor != WindowTheme.Text) row.Value.ForeColor = WindowTheme.Text;
            if (i >= _pillBounds.Count || _pillBounds[i].IsEmpty) continue;
            var pill = _pillBounds[i];
            if (row.Label == "Displays") DashboardWidgetSurface.PaintWidgetRule(g, P(24), Width - P(24), pill.Top);
            var tint = row.Label switch
            {
                "CPU" => DashboardWidgetSurface.CpuAccent,
                "GPU" => DashboardWidgetSurface.GpuAccent,
                "RAM" => DashboardWidgetSurface.MemoryAccent,
                "Motherboard" => DashboardWidgetSurface.BoardAccent,
                _ => DashboardWidgetSurface.DataAccent
            };
            var capH = Math.Max(P(14), _caption.Height + 1);
            var valH = Math.Max(P(20), _body.Height + 2);
            var iconSize = Math.Min(P(17), capH);
            AppIcons.Draw(g, row.Icon, new Rectangle(pill.X + P(14),
                pill.Y + P(7) + (capH - iconSize) / 2, iconSize, iconSize), tint);
            TextRenderer.DrawText(g, row.Label.ToUpperInvariant(), _caption,
                new Rectangle(pill.X + P(36), pill.Y + P(7), Math.Max(P(10), pill.Width - P(46)), capH),
                WindowTheme.Secondary, TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            if (row.Label == "Displays" && _displayChips.Count > 0)
            {
                TextRenderer.DrawText(g, $"{_displayChips.Count} CONNECTED", _caption,
                    new Rectangle(pill.X + pill.Width / 2, pill.Y + P(7), Math.Max(1, pill.Width / 2 - P(12)), capH),
                    WindowTheme.Secondary, TextFormatFlags.NoPadding | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                var cols = Math.Min(2, _displayChips.Count);
                var chipGap = P(10);
                var areaX = pill.X + P(12);
                var areaY = pill.Y + P(8) + capH + P(3);
                var areaW = Math.Max(P(40), pill.Width - P(24));
                var chipW = cols == 1 ? areaW : Math.Max(P(40), (areaW - chipGap) / 2);
                var chipH = Math.Max(P(40), capH + valH + P(4));
                using var divider = new Pen(SystemInformation.HighContrast ? WindowTheme.Border
                    : WindowTheme.Blend(DashboardWidgetSurface.WellColor, WindowTheme.Secondary, .35));
                for (var c = 0; c < _displayChips.Count; c++)
                {
                    var chip = _displayChips[c];
                    var col = c % 2;
                    var rIdx = c / 2;
                    var isSingleLast = cols == 2 && c == _displayChips.Count - 1 && col == 0;
                    var w = isSingleLast ? areaW : (col == 1 ? areaW - chipW - chipGap : chipW);
                    var cx = areaX + col * (chipW + chipGap);
                    var cy = areaY + rIdx * (chipH + P(6));
                    if (col == 1)
                        g.DrawLine(divider, cx - chipGap / 2, cy + P(2), cx - chipGap / 2, cy + chipH - P(4));
                    if (col == 0 && rIdx > 0)
                        g.DrawLine(divider, areaX + P(6), cy - P(5), areaX + areaW - P(6), cy - P(5));
                    var badgeWidth = chip.Refresh.Length == 0 ? 0
                        : Math.Min(w / 2, TextRenderer.MeasureText(chip.Refresh, _caption).Width + P(6));
                    TextRenderer.DrawText(g, chip.Name, _caption,
                        new Rectangle(cx + P(6), cy, Math.Max(1, w - badgeWidth - P(16)), capH),
                        WindowTheme.Secondary, TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    if (chip.Refresh.Length > 0)
                    {
                        var badge = new Rectangle(cx + w - badgeWidth - P(6), cy, badgeWidth, capH);
                        DashboardWidgetSurface.PaintBadge(g, badge, P(4), DashboardWidgetSurface.DataAccent);
                        TextRenderer.DrawText(g, chip.Refresh, _caption, badge,
                            DashboardWidgetSurface.DataAccent, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
                    }
                    TextRenderer.DrawText(g, chip.Resolution, _body,
                        new Rectangle(cx + P(6), cy + capH + P(1), Math.Max(P(10), w - P(12)), valH),
                        WindowTheme.Text, TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                }
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { _copyReset.Dispose(); _copyFeedback.Dispose(); }
    }
}
