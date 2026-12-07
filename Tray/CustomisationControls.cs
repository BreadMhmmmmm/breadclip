using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

internal sealed class SurfaceFlow : GlassFlow
{
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        WindowTheme.PaintCanvas(e.Graphics, this, WindowTheme.Surface);
    }
}

internal sealed class SegmentedControl : Control
{
    private string[] _labels;
    private readonly List<Rectangle> _rects = [];
    private int _selected;
    private int _hovered = -1;
    private int _segmentWidth;

    internal event Action<int>? SelectionChanged;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int SelectedIndex
    {
        get => _selected;
        set
        {
            var clamped = Math.Clamp(value, 0, Math.Max(0, _labels.Length - 1));
            if (_selected == clamped) return;
            _selected = clamped;
            Invalidate();
        }
    }

    internal SegmentedControl(string[] labels, int segmentWidth = 0)
    {
        _labels = labels;
        _segmentWidth = segmentWidth;
        TabStop = true;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        AccessibleRole = AccessibleRole.Grouping;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        ApplyUiScale();
    }

    internal void SetLabels(string[] labels)
    {
        if (_labels.SequenceEqual(labels)) return;
        _labels = labels;
        _selected = Math.Clamp(_selected, 0, Math.Max(0, _labels.Length - 1));
        _hovered = -1;
        ApplyUiScale();
        Parent?.PerformLayout();
    }

    internal void ApplyUiScale()
    {
        Font = UiScale.Font(8.8f, minPt: 7.25f);
        var h = UiScale.Px(30, 24);
        var totalW = 6;
        using var probe = CreateGraphics();
        foreach (var label in _labels)
        {
            var measured = TextRenderer.MeasureText(probe, label, Font, Size.Empty, TextFormatFlags.NoPadding).Width + UiScale.Px(18, 12);
            var w = _segmentWidth > 0 ? UiScale.Px(_segmentWidth, Math.Max(22, _segmentWidth - 8)) : Math.Max(UiScale.Px(46, 36), measured);
            totalW += w;
        }
        Size = new Size(totalW, h);
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize) => Size;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hit = HitTest(e.Location);
        if (hit == _hovered) return;
        _hovered = hit;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hovered == -1) return;
        _hovered = -1;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        var hit = HitTest(e.Location);
        if (hit < 0 || hit == _selected) return;
        _selected = hit;
        Invalidate();
        SelectionChanged?.Invoke(_selected);
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Left or Keys.Right || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is not (Keys.Left or Keys.Right)) return;
        var next = Math.Clamp(_selected + (e.KeyCode == Keys.Left ? -1 : 1), 0, _labels.Length - 1);
        e.Handled = true;
        if (next == _selected) return;
        _selected = next;
        Invalidate();
        SelectionChanged?.Invoke(_selected);
    }

    private int HitTest(Point point)
    {
        for (var i = 0; i < _rects.Count; i++)
            if (_rects[i].Contains(point)) return i;
        return -1;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var canvas = Parent is InsetBehaviourCard or MascotSpotlightCard or IndicatorPlacementCard
            ? WindowTheme.Surface
            : (Parent?.BackColor ?? WindowTheme.Surface);
        WindowTheme.PaintCanvas(g, this, canvas);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var outer = new Rectangle(0, 0, Math.Max(2, Width - 1), Math.Max(2, Height - 1));
        using var outerPath = WindowTheme.Round(outer, UiScale.Radius(8));
        using var outerFill = new SolidBrush(WindowTheme.Input);
        using var outerPen = new Pen(Focused && ShowFocusCues ? WindowTheme.Accent : WindowTheme.Border, 1f);
        g.FillPath(outerFill, outerPath);
        g.DrawPath(outerPen, outerPath);

        _rects.Clear();
        var pad = 3;
        var innerW = Math.Max(1, Width - pad * 2);
        var count = Math.Max(1, _labels.Length);
        var x = pad;
        for (var i = 0; i < count; i++)
        {
            var remainingW = Width - pad - x;
            var segW = i == count - 1 ? remainingW : innerW / count;
            var rect = new Rectangle(x, pad, Math.Max(1, segW), Math.Max(1, Height - pad * 2));
            _rects.Add(rect);

            if (i == _selected)
            {
                using var pill = WindowTheme.Round(rect, UiScale.Radius(6));
                using var fill = new SolidBrush(WindowTheme.Blend(WindowTheme.Raised, WindowTheme.Accent, 0.14));
                using var edge = new Pen(WindowTheme.BorderHover, 1f);
                g.FillPath(fill, pill);
                g.DrawPath(edge, pill);
            }
            else if (i == _hovered)
            {
                using var pill = WindowTheme.Round(rect, UiScale.Radius(6));
                using var fill = new SolidBrush(Color.FromArgb(24, WindowTheme.Text));
                g.FillPath(fill, pill);
            }

            var color = i == _selected ? WindowTheme.Text : (i == _hovered ? WindowTheme.Text : WindowTheme.Secondary);
            var font = i == _selected ? UiScale.Font(8.8f, FontStyle.Bold, minPt: 7.25f) : Font;
            WindowTheme.DrawText(g, _labels[i], font, rect, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            x += segW;
        }
    }
}

internal sealed class InsetBehaviourCard : GlassPanel
{
    private readonly ModernCheckBox _enablePet;
    private readonly ModernCheckBox _animations;
    private readonly ModernCheckBox _fullscreen;
    private readonly SegmentedControl _sizeControl;
    private readonly RoundedButton _resetPosition;
    private readonly (string Glyph, string Title, string? Subtitle, bool HighlightBadge)[] _rows =
    [
        ("\uE7FC", "Enable Desktop Pet", null, true),
        ("\uE768", "Pet Animations", "Blinks, sprints & football kicks", false),
        ("\uE740", "Hide in Fullscreen", "Pause pet during fullscreen games", false),
        ("\uE80A", "Pet Size", null, false)
    ];

    private int _headerHeight;
    private int[] _rowHeights = [54, 62, 62, 54];

    internal InsetBehaviourCard(
        ModernCheckBox enablePet,
        ModernCheckBox animations,
        ModernCheckBox fullscreen,
        SegmentedControl sizeControl,
        RoundedButton resetPosition)
    {
        _enablePet = enablePet;
        _animations = animations;
        _fullscreen = fullscreen;
        _sizeControl = sizeControl;
        _resetPosition = resetPosition;

        Name = "BehaviourCard";
        Margin = new Padding(0, 0, 0, 16);
        Controls.AddRange([_enablePet, _animations, _fullscreen, _sizeControl, _resetPosition]);
        _enablePet.CheckedChanged += (_, _) => Invalidate();
        MouseDown += OnCardMouseDown;
        ApplyUiScale();
    }

    internal void ApplyUiScale()
    {
        Margin = new Padding(0, 0, 0, UiScale.Px(16, 10));
        _headerHeight = UiScale.Px(26, 20);
        _rowHeights = [UiScale.Px(54, 44), UiScale.Px(60, 48), UiScale.Px(60, 48), UiScale.Px(54, 44)];

        var toggleSize = new Size(UiScale.Px(46, 40), UiScale.Px(28, 24));
        _enablePet.Size = toggleSize;
        _animations.Size = toggleSize;
        _fullscreen.Size = toggleSize;

        _sizeControl.ApplyUiScale();
        _sizeControl.BackColor = WindowTheme.Surface;
        _enablePet.BackColor = _animations.BackColor = _fullscreen.BackColor = WindowTheme.Surface;
        _resetPosition.CanvasColor = WindowTheme.Surface;
        _resetPosition.BackColor = WindowTheme.Surface;
        _resetPosition.Font = UiScale.Font(8.8f, minPt: 7.25f);
        _resetPosition.Size = new Size(UiScale.Px(68, 56), UiScale.Px(30, 24));
        PerformLayout();
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var w = proposedSize.Width > 0 ? proposedSize.Width : Math.Max(320, Width);
        var totalH = _headerHeight + _rowHeights.Sum() + 2;
        return new Size(w, totalH);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Width < 120) return;

        var padRight = UiScale.Px(16, 12);
        var y = _headerHeight + 1;
        PlaceTrailing(_enablePet, y, _rowHeights[0], padRight);
        y += _rowHeights[0];
        PlaceTrailing(_animations, y, _rowHeights[1], padRight);
        y += _rowHeights[1];
        PlaceTrailing(_fullscreen, y, _rowHeights[2], padRight);
        y += _rowHeights[2];

        var gap = UiScale.Px(8, 6);
        var rightX = Width - padRight;
        _resetPosition.Location = new Point(rightX - _resetPosition.Width, y + (_rowHeights[3] - _resetPosition.Height) / 2);
        _sizeControl.Location = new Point(_resetPosition.Left - gap - _sizeControl.Width, y + (_rowHeights[3] - _sizeControl.Height) / 2);
    }

    private static void PlaceTrailing(Control control, int rowTop, int rowHeight, int padRight)
    {
        var owner = control.Parent;
        if (owner is null) return;
        control.Location = new Point(owner.Width - padRight - control.Width, rowTop + (rowHeight - control.Height) / 2);
    }

    private void OnCardMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        var y = _headerHeight + 1;
        if (e.Y >= y && e.Y < y + _rowHeights[0]) { _enablePet.Checked = !_enablePet.Checked; return; }
        y += _rowHeights[0];
        if (e.Y >= y && e.Y < y + _rowHeights[1]) { _animations.Checked = !_animations.Checked; return; }
        y += _rowHeights[1];
        if (e.Y >= y && e.Y < y + _rowHeights[2]) { _fullscreen.Checked = !_fullscreen.Checked; }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        WindowTheme.PaintCanvas(e.Graphics, this, Parent?.BackColor ?? WindowTheme.Background);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var headerFont = UiScale.Font(8.4f, FontStyle.Bold, minPt: 7.2f);
        WindowTheme.DrawText(g, "BEHAVIOUR", headerFont, new Rectangle(2, 0, Math.Max(40, Width - 4), _headerHeight - 4),
            WindowTheme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        var cardRect = new Rectangle(0, _headerHeight, Math.Max(4, Width - 1), Math.Max(4, Height - _headerHeight - 1));
        using var cardPath = WindowTheme.Round(cardRect, UiScale.Radius(12));
        using var cardFill = new SolidBrush(WindowTheme.Surface);
        using var cardEdge = new Pen(WindowTheme.Border, 1f);
        g.FillPath(cardFill, cardPath);
        g.DrawPath(cardEdge, cardPath);

        var padLeft = UiScale.Px(16, 12);
        var badgeSide = UiScale.Px(32, 26);
        var titleFont = UiScale.Font(9.8f, FontStyle.Regular, minPt: 7.75f);
        var subFont = UiScale.Font(8.4f, FontStyle.Regular, minPt: 7f);
        using var dividerPen = new Pen(WindowTheme.Border, 1f);

        var y = _headerHeight + 1;
        for (var i = 0; i < _rows.Length; i++)
        {
            var rowH = _rowHeights[i];
            if (i > 0)
                g.DrawLine(dividerPen, cardRect.Left + padLeft, y, cardRect.Right - padLeft, y);

            var row = _rows[i];
            var badgeRect = new Rectangle(padLeft, y + (rowH - badgeSide) / 2, badgeSide, badgeSide);
            var activeTint = row.HighlightBadge && _enablePet.Checked;
            using (var badgePath = WindowTheme.Round(badgeRect, UiScale.Radius(8)))
            using (var badgeFill = new SolidBrush(activeTint
                ? WindowTheme.Blend(WindowTheme.Raised, WindowTheme.Accent, 0.25)
                : WindowTheme.Blend(WindowTheme.Raised, WindowTheme.Text, 0.04)))
            {
                g.FillPath(badgeFill, badgePath);
            }

            var glyphRect = Rectangle.Inflate(badgeRect, -UiScale.Px(7, 5), -UiScale.Px(7, 5));
            AppIcons.Draw(g, row.Glyph, glyphRect, activeTint ? WindowTheme.Accent : WindowTheme.Secondary);

            var textX = badgeRect.Right + UiScale.Px(12, 9);
            var textRight = i == 3 ? _sizeControl.Left - 10 : _enablePet.Left - 10;
            var textW = Math.Max(40, textRight - textX);
            if (!string.IsNullOrEmpty(row.Subtitle))
            {
                var topPad = UiScale.Px(9, 6);
                var titleH = UiScale.Px(20, 15);
                WindowTheme.DrawText(g, row.Title, titleFont, new Rectangle(textX, y + topPad, textW, titleH),
                    WindowTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                WindowTheme.DrawText(g, row.Subtitle, subFont, new Rectangle(textX, y + topPad + titleH, textW, Math.Max(14, rowH - topPad * 2 - titleH)),
                    WindowTheme.Secondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
            else
            {
                WindowTheme.DrawText(g, row.Title, titleFont, new Rectangle(textX, y, textW, rowH),
                    WindowTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }

            y += rowH;
        }
    }
}

internal sealed class PetRosterCard : GlassPanel
{
    private readonly SegmentedControl _filter;
    private readonly GlassFlow _grid;
    private int _headerHeight;

    internal SegmentedControl Filter => _filter;
    internal GlassFlow Grid => _grid;

    internal PetRosterCard(SegmentedControl filter, GlassFlow grid)
    {
        _filter = filter;
        _grid = grid;
        Name = "PetRosterCard";
        Margin = new Padding(0, 0, 0, 16);
        _grid.WrapContents = true;
        _grid.AutoSize = false;
        Controls.AddRange([_filter, _grid]);
        ApplyUiScale();
    }

    internal void ApplyUiScale()
    {
        Margin = new Padding(0, 0, 0, UiScale.Px(16, 10));
        _headerHeight = UiScale.Px(36, 28);
        _filter.ApplyUiScale();
        var cardSize = new Size(UiScale.Px(134, 108), UiScale.Px(98, 82));
        var cardMargin = new Padding(0, 0, UiScale.Px(10, 7), UiScale.Px(10, 7));
        foreach (Control c in _grid.Controls)
        {
            c.Size = cardSize;
            c.Margin = cardMargin;
        }
        PerformLayout();
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var w = proposedSize.Width > 0 ? proposedSize.Width : Math.Max(320, Width);
        var cardPad = UiScale.Px(14, 10);
        var gridW = Math.Max(160, w - cardPad * 2);
        var visibleCount = 0;
        var cardW = 144;
        var cardH = 108;
        foreach (Control c in _grid.Controls)
        {
            if (!c.Visible) continue;
            visibleCount++;
            cardW = c.Width + c.Margin.Horizontal;
            cardH = c.Height + c.Margin.Vertical;
        }
        var cols = Math.Max(1, (gridW + UiScale.Px(10, 7)) / Math.Max(60, cardW));
        var rows = Math.Max(1, (visibleCount + cols - 1) / cols);
        var gridH = rows * cardH - UiScale.Px(10, 7);
        return new Size(w, _headerHeight + cardPad + Math.Max(90, gridH) + cardPad + 2);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Width < 120) return;
        _filter.Location = new Point(Width - _filter.Width - 1, Math.Max(0, (_headerHeight - 6 - _filter.Height) / 2));
        var pad = UiScale.Px(14, 10);
        _grid.Bounds = new Rectangle(pad, _headerHeight + pad, Math.Max(80, Width - pad * 2 - 1), Math.Max(40, Height - _headerHeight - pad * 2 - 1));
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        WindowTheme.PaintCanvas(e.Graphics, this, Parent?.BackColor ?? WindowTheme.Background);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var headerFont = UiScale.Font(8.4f, FontStyle.Bold, minPt: 7.2f);
        var titleW = Math.Max(60, _filter.Left - 12);
        WindowTheme.DrawText(g, "PREMIER LEAGUE & THEME PETS", headerFont, new Rectangle(2, 0, titleW, _headerHeight - 4),
            WindowTheme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        var cardRect = new Rectangle(0, _headerHeight, Math.Max(4, Width - 1), Math.Max(4, Height - _headerHeight - 1));
        using var cardPath = WindowTheme.Round(cardRect, UiScale.Radius(12));
        using var cardFill = new SolidBrush(WindowTheme.Surface);
        using var cardEdge = new Pen(WindowTheme.Border, 1f);
        g.FillPath(cardFill, cardPath);
        g.DrawPath(cardEdge, cardPath);
    }
}

internal sealed class MascotSpotlightCard : GlassPanel
{
    private readonly SegmentedControl _previewMode = new(["Idle", "Run"], segmentWidth: 56)
    {
        AccessibleName = "Spotlight animation mode"
    };
    private readonly System.Windows.Forms.Timer _animTimer = new() { Interval = 33 };
    private string _petId = DesktopPetCatalog.FollowThemeId;
    private AppearancePreferences _appearance = new();
    private Bitmap[]? _runFrames;
    private string? _runFramesKey;
    private long _animStartTicks;
    private int _activeMode; // 0 = Idle, 1 = Run, 2 = Kick
    private Rectangle _stageRect;
    private Rectangle _titleRect;
    private Rectangle _subRect;

    internal MascotSpotlightCard()
    {
        Name = "MascotSpotlightCard";
        Dock = DockStyle.None;
        Controls.Add(_previewMode);
        _previewMode.SelectionChanged += mode =>
        {
            _activeMode = mode;
            if (mode == 0)
            {
                _animTimer.Stop();
                Invalidate(_stageRect);
            }
            else
            {
                _animStartTicks = Environment.TickCount64;
                _animTimer.Start();
            }
        };
        _animTimer.Tick += (_, _) =>
        {
            var elapsed = Environment.TickCount64 - _animStartTicks;
            var duration = _activeMode == 1 ? 1800L : 1150L;
            if (elapsed >= duration || !Visible)
            {
                _activeMode = 0;
                _animTimer.Stop();
                _previewMode.SelectedIndex = 0;
            }
            Invalidate(_stageRect);
        };
        ApplyUiScale();
    }

    internal void SetState(string petId, AppearancePreferences appearance)
    {
        _petId = petId;
        _appearance = appearance;
        var isFootball = DesktopPetCatalog.IsFootballPet(petId);
        if (!isFootball && _activeMode == 2)
        {
            _activeMode = 0;
            _animTimer.Stop();
            _previewMode.SelectedIndex = 0;
        }
        _previewMode.SetLabels(isFootball ? ["Idle", "Run", "Kick"] : ["Idle", "Run"]);
        Invalidate();
    }

    internal void ApplyUiScale()
    {
        Height = UiScale.Px(430, 310);
        _previewMode.ApplyUiScale();
        PerformLayout();
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Width < 80) return;
        var pad = UiScale.Px(16, 12);
        var headerH = UiScale.Px(26, 20);
        var bottomPad = UiScale.Px(16, 12);
        _previewMode.Location = new Point((Width - _previewMode.Width) / 2, Math.Max(0, Height - bottomPad - _previewMode.Height));
        var subH = UiScale.Px(20, 16);
        var titleH = UiScale.Px(26, 20);
        _subRect = new Rectangle(pad, _previewMode.Top - UiScale.Px(8, 6) - subH, Math.Max(40, Width - pad * 2), subH);
        _titleRect = new Rectangle(pad, _subRect.Top - titleH, Math.Max(40, Width - pad * 2), titleH);
        var stageTop = pad + headerH;
        _stageRect = new Rectangle(pad, stageTop, Math.Max(40, Width - pad * 2), Math.Max(60, _titleRect.Top - stageTop - 4));
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible)
        {
            if (_animTimer.Enabled)
            {
                _activeMode = 0;
                _animTimer.Stop();
                _previewMode.SelectedIndex = 0;
            }
            ClearRunFrames();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animTimer.Stop();
            _animTimer.Dispose();
            ClearRunFrames();
        }
        base.Dispose(disposing);
    }

    private void ClearRunFrames()
    {
        if (_runFrames is not null)
        {
            foreach (var bmp in _runFrames) bmp?.Dispose();
            _runFrames = null;
        }
        _runFramesKey = null;
    }

    private Bitmap[]? EnsureRunFrames()
    {
        var resolved = DesktopPetCatalog.Resolve(_petId, _appearance);
        if (_runFrames is not null && string.Equals(_runFramesKey, resolved.Id, StringComparison.OrdinalIgnoreCase))
            return _runFrames;
        ClearRunFrames();
        try
        {
            if (AppBrand.GetThemePetSprite(resolved.Id) is { } customSource)
            {
                _runFrames = PetSpritesheetBuilder.BuildRow(customSource, resolved, row: 1, length: 8);
            }
            else
            {
                var assembly = typeof(MascotSpotlightCard).Assembly;
                using var stream = assembly.GetManifestResourceStream(
                    assembly.GetManifestResourceNames().Single(name => name.EndsWith(".codex-pet-spritesheet-source.png", StringComparison.Ordinal)))!;
                using var sheet = new Bitmap(stream);
                var frames = new Bitmap[8];
                for (var col = 0; col < 8; col++)
                {
                    var cell = sheet.Clone(new Rectangle(col * 192, 208, 192, 208), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    DesktopPetCatalog.RemapSprite(cell, resolved);
                    frames[col] = cell;
                }
                _runFrames = frames;
            }
            _runFramesKey = resolved.Id;
        }
        catch
        {
            ClearRunFrames();
        }
        return _runFrames;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        WindowTheme.PaintCanvas(e.Graphics, this, Parent?.BackColor ?? WindowTheme.Background);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new Rectangle(0, 0, Math.Max(4, Width - 1), Math.Max(4, Height - 1));
        using var cardPath = WindowTheme.Round(rect, UiScale.Radius(12));
        using var cardFill = new SolidBrush(WindowTheme.Surface);
        using var cardEdge = new Pen(WindowTheme.Border, 1f);
        g.FillPath(cardFill, cardPath);
        g.DrawPath(cardEdge, cardPath);

        var pad = UiScale.Px(16, 12);
        var headerFont = UiScale.Font(8.4f, FontStyle.Bold, minPt: 7.2f);
        WindowTheme.DrawText(g, "SELECTED MASCOT SPOTLIGHT", headerFont, new Rectangle(pad, UiScale.Px(12, 8), Math.Max(40, Width - pad * 2), UiScale.Px(22, 18)),
            WindowTheme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        // Draw subtle metallic/glass pedestal and mascot sprite in _stageRect.
        if (_stageRect.Width > 40 && _stageRect.Height > 40)
        {
            var mascotSide = Math.Min(_stageRect.Width - 28, Math.Min(UiScale.Px(168, 116), _stageRect.Height - 20));
            var pedestalW = Math.Max(mascotSide + UiScale.Px(48, 32), 140);
            var pedestalH = UiScale.Px(30, 22);
            var centerX = _stageRect.Left + _stageRect.Width / 2;
            var pedestalTop = _stageRect.Bottom - pedestalH - UiScale.Px(10, 6);
            var pedestalRect = new Rectangle(centerX - pedestalW / 2, pedestalTop, pedestalW, pedestalH);

            // Soft drop shadow + extruded rim + brushed disc top.
            using (var shadow = new SolidBrush(Color.FromArgb(85, 0, 0, 0)))
                g.FillEllipse(shadow, pedestalRect.X - 6, pedestalRect.Y + 5, pedestalRect.Width + 12, pedestalRect.Height);
            var rimRect = new Rectangle(pedestalRect.X, pedestalRect.Y + 4, pedestalRect.Width, pedestalRect.Height);
            using (var rimBrush = new SolidBrush(Color.FromArgb(255, 36, 41, 50)))
                g.FillEllipse(rimBrush, rimRect);
            using (var topGrad = new LinearGradientBrush(pedestalRect, Color.FromArgb(255, 118, 126, 140), Color.FromArgb(255, 58, 64, 76), LinearGradientMode.Vertical))
                g.FillEllipse(topGrad, pedestalRect);
            using (var rimPen = new Pen(Color.FromArgb(140, 220, 230, 244), 1f))
                g.DrawEllipse(rimPen, pedestalRect);

            var spriteX = centerX - mascotSide / 2f;
            var spriteY = pedestalRect.Top + pedestalH * 0.38f - mascotSide;
            var tiltDeg = 0f;
            var offsetX = 0f;
            var offsetY = 0f;

            var elapsed = Environment.TickCount64 - _animStartTicks;
            Bitmap? runFrame = null;
            if (_activeMode == 1)
            {
                var frames = EnsureRunFrames();
                if (frames is { Length: > 0 })
                {
                    var frameIdx = (int)((elapsed / 80L) % frames.Length);
                    runFrame = frames[frameIdx];
                }
                else
                {
                    var t = Math.Clamp(elapsed / 1800f, 0f, 1f);
                    var phase = t * (float)Math.PI * 10f;
                    offsetY = -Math.Abs((float)Math.Sin(phase)) * UiScale.Px(12, 8);
                    offsetX = (float)Math.Sin(t * (float)Math.PI * 2f) * UiScale.Px(14, 9);
                    tiltDeg = (float)Math.Cos(phase) * 7f;
                }
            }
            else if (_activeMode == 2 && DesktopPetCatalog.IsFootballPet(_petId))
            {
                var t = Math.Clamp(elapsed / 1150f, 0f, 1f);
                var strike = t < 0.25f ? MathF.Sin(t / 0.25f * MathF.PI) : 0f;
                tiltDeg = strike * -10f;
                offsetY = -strike * UiScale.Px(8, 5);

                if (t > 0.14f)
                {
                    var bt = (t - 0.14f) / 0.86f;
                    var ballX = centerX + mascotSide * 0.28f + bt * (_stageRect.Width * 0.40f);
                    var arcY = MathF.Sin(bt * MathF.PI) * UiScale.Px(46, 30);
                    var ballY = (pedestalRect.Top + pedestalH * 0.25f) - UiScale.Px(14, 10) - arcY;
                    var alpha = bt > 0.72f ? (int)(255 * (1f - (bt - 0.72f) / 0.28f)) : 255;
                    PetSpritesheetBuilder.DrawPixelSoccerBall(g, ballX, ballY, UiScale.Px(13, 9), bt * 520f, alpha);
                }
            }

            if (runFrame is not null)
            {
                var frameW = (int)Math.Round(mascotSide * 1.15f);
                var frameH = (int)Math.Round(frameW * (runFrame.Height / (float)Math.Max(1, runFrame.Width)));
                var runX = centerX - frameW / 2f;
                var runY = pedestalRect.Top + pedestalH * 0.44f - frameH;
                var prevInterp = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.DrawImage(runFrame, new RectangleF(runX, runY, frameW, frameH));
                g.InterpolationMode = prevInterp;
            }
            else
            {
                var state = g.Save();
                g.TranslateTransform(centerX + offsetX, spriteY + mascotSide * 0.55f + offsetY);
                g.RotateTransform(tiltDeg);
                var drawBox = new Rectangle((int)(-mascotSide / 2f), (int)(-mascotSide * 0.55f), mascotSide, mascotSide);
                var previewName = DesktopPetCatalog.MascotPreviewName(_petId, _appearance);
                AppBrand.DrawQualityBread(g, drawBox, InstantReplay.Poc.Encoding.RecordingQuality.Qhd, previewName);
                g.Restore(state);
            }
        }

        var style = DesktopPetCatalog.All.FirstOrDefault(p => string.Equals(p.Id, _petId, StringComparison.OrdinalIgnoreCase)) ?? DesktopPetCatalog.Original;
        var titleFont = UiScale.Font(11.5f, FontStyle.Bold, minPt: 9f);
        WindowTheme.DrawText(g, style.Name, titleFont, _titleRect, WindowTheme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        var subFont = UiScale.Font(8.8f, FontStyle.Regular, minPt: 7.25f);
        WindowTheme.DrawText(g, GetSubtitle(_petId, _appearance), subFont, _subRect, WindowTheme.Secondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private static string GetSubtitle(string petId, AppearancePreferences appearance)
    {
        if (string.Equals(petId, DesktopPetCatalog.FollowThemeId, StringComparison.OrdinalIgnoreCase))
        {
            var theme = DesktopPetCatalog.MascotPreviewName(petId, appearance) ?? "Golden Bread";
            return $"Follows active theme · {theme}";
        }
        return petId switch
        {
            "Liverpool" => "Scouse Loaf · Football reactions",
            "ManCity" => "Sky Brioche · Football reactions",
            "Chelsea" => "Stamford Boule · Football reactions",
            "ManUnited" => "Red Rye Loaf · Dramatic reactions",
            "Spurs" => "Golden Pretzel · Football reactions",
            "Arsenal" => "Cannon Croissant · Football reactions",
            "Toaster" => "Chrome Toaster · Interactive toast",
            _ => "Pixel Bread · Desktop companion"
        };
    }
}

internal sealed class IndicatorPlacementCard : GlassPanel
{
    private readonly IndicatorPlacement _placement;
    private readonly RoundedButton _recenter;
    private readonly ModernCheckBox _showIndicator;
    private Rectangle _labelRect;

    internal IndicatorPlacementCard(IndicatorPlacement placement, RoundedButton recenter, ModernCheckBox showIndicator)
    {
        _placement = placement;
        _recenter = recenter;
        _showIndicator = showIndicator;

        Name = "IndicatorPlacementCard";
        Dock = DockStyle.None;
        Controls.AddRange([_placement, _recenter, _showIndicator]);
        ApplyUiScale();
    }

    internal void ApplyUiScale()
    {
        Height = UiScale.Px(340, 240);
        _recenter.CanvasColor = WindowTheme.Surface;
        _recenter.BackColor = WindowTheme.Surface;
        _showIndicator.BackColor = WindowTheme.Surface;
        _recenter.Font = UiScale.Font(8.8f, minPt: 7.25f);
        _recenter.Size = new Size(UiScale.Px(96, 78), UiScale.Px(30, 24));
        _showIndicator.Size = new Size(UiScale.Px(46, 40), UiScale.Px(28, 24));
        PerformLayout();
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Width < 120) return;
        var pad = UiScale.Px(14, 10);
        var headerH = UiScale.Px(32, 24);
        var footerH = UiScale.Px(36, 30);
        var placementTop = headerH;
        var placementH = Math.Max(80, Height - placementTop - footerH - pad);
        _placement.Bounds = new Rectangle(pad - 6, placementTop, Math.Max(80, Width - (pad - 6) * 2), placementH);

        var footerY = Height - pad - footerH + (footerH - _recenter.Height) / 2;
        _recenter.Location = new Point(pad, footerY);
        _showIndicator.Location = new Point(Width - pad - _showIndicator.Width, Height - pad - footerH + (footerH - _showIndicator.Height) / 2);
        _labelRect = new Rectangle(_recenter.Right + 8, Height - pad - footerH, Math.Max(40, _showIndicator.Left - _recenter.Right - 14), footerH);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        WindowTheme.PaintCanvas(e.Graphics, this, Parent?.BackColor ?? WindowTheme.Background);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new Rectangle(0, 0, Math.Max(4, Width - 1), Math.Max(4, Height - 1));
        using var cardPath = WindowTheme.Round(rect, UiScale.Radius(12));
        using var cardFill = new SolidBrush(WindowTheme.Surface);
        using var cardEdge = new Pen(WindowTheme.Border, 1f);
        g.FillPath(cardFill, cardPath);
        g.DrawPath(cardEdge, cardPath);

        var pad = UiScale.Px(14, 10);
        var headerFont = UiScale.Font(8.4f, FontStyle.Bold, minPt: 7.2f);
        WindowTheme.DrawText(g, "INDICATOR PLACEMENT", headerFont, new Rectangle(pad, UiScale.Px(10, 7), Math.Max(40, Width - pad * 2), UiScale.Px(22, 18)),
            WindowTheme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        var labelFont = UiScale.Font(8.8f, FontStyle.Regular, minPt: 7.25f);
        WindowTheme.DrawText(g, "Show indicator", labelFont, _labelRect, WindowTheme.Secondary, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}
