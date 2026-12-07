using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

/// <summary>
/// Concept A2 tactile option tile rendered entirely with Bread Clip's live WindowTheme
/// palette and vector AppIcons so every light and dark theme stays cohesive.
/// </summary>
internal sealed class TactileOptionTile : Control
{
    private readonly string _glyph;
    private readonly string _title;
    private readonly string _subtitle;
    private bool _selected;
    private bool _hovered;
    private bool _pressed;

    internal object? OptionValue { get; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            AccessibleDefaultActionDescription = value ? "Selected" : "Select";
            Invalidate();
        }
    }

    internal TactileOptionTile(object? value, string title, string subtitle, string glyph, string accessibleName)
    {
        OptionValue = value;
        _title = title;
        _subtitle = subtitle;
        _glyph = glyph;
        Name = accessibleName.Replace(" ", "");
        Text = title;
        AccessibleName = accessibleName;
        AccessibleDescription = subtitle;
        AccessibleRole = AccessibleRole.RadioButton;
        TabStop = true;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (!_hovered) { _hovered = true; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hovered || _pressed) { _hovered = false; _pressed = false; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Enabled) return;
        Focus();
        _pressed = true;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        var wasPressed = _pressed;
        _pressed = false;
        if (wasPressed) Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); _pressed = false; Invalidate(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled) return;
        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            e.Handled = true;
            OnClick(EventArgs.Empty);
        }
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var canvas = Parent?.BackColor ?? WindowTheme.Surface;
        WindowTheme.ClearCanvas(e.Graphics, canvas);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var box = new RectangleF(1f, 1f, Math.Max(4f, Width - 3f), Math.Max(4f, Height - 3f));
        if (_pressed && UiMotion.Enabled) box.Offset(0f, 1f);
        var radius = UiScale.Px(10, 7);

        Color fill;
        Color border;
        if (!Enabled)
        {
            fill = WindowTheme.Input;
            border = WindowTheme.Border;
        }
        else if (_selected)
        {
            fill = _hovered ? Blend(WindowTheme.AccentSurface, WindowTheme.Raised, 0.25f) : WindowTheme.AccentSurface;
            border = WindowTheme.Accent;
        }
        else if (_hovered)
        {
            fill = WindowTheme.HoverSurface;
            border = WindowTheme.BorderHover;
        }
        else
        {
            fill = WindowTheme.Input;
            border = WindowTheme.Border;
        }

        using (var path = WindowTheme.Round(box, radius))
        using (var bgBrush = new SolidBrush(fill))
        {
            g.FillPath(bgBrush, path);

            if (Enabled && _selected)
            {
                using var ringPen = new Pen(WindowTheme.AccentBorder, 2f);
                g.DrawPath(ringPen, path);
            }

            using var borderPen = new Pen(Focused ? WindowTheme.Accent : border, _selected || Focused ? 1.5f : 1f);
            g.DrawPath(borderPen, path);
        }

        var pad = UiScale.Px(10, 7);
        var badgeSize = Math.Min(UiScale.Px(28, 22), Math.Max(18, Height - pad * 2));
        var badgeRect = new RectangleF(box.Left + pad, box.Top + (box.Height - badgeSize) / 2f, badgeSize, badgeSize);
        var badgeFill = _selected
            ? Blend(WindowTheme.Surface, WindowTheme.Accent, WindowTheme.Light ? 0.16f : 0.22f)
            : WindowTheme.Raised;
        var badgeBorder = _selected ? WindowTheme.AccentBorder : WindowTheme.Border;

        using (var badgePath = WindowTheme.Round(badgeRect, UiScale.Px(7, 5)))
        using (var badgeBrush = new SolidBrush(badgeFill))
        using (var badgePen = new Pen(badgeBorder, 1f))
        {
            g.FillPath(badgeBrush, badgePath);
            g.DrawPath(badgePen, badgePath);
        }

        var iconColor = !Enabled ? WindowTheme.Muted
            : _selected ? WindowTheme.Accent
            : WindowTheme.Secondary;
        AppIcons.Draw(g, _glyph, Rectangle.Round(badgeRect), iconColor);

        // Selected corner dot indicator on top-right
        if (_selected)
        {
            var dot = UiScale.Px(7, 5);
            using var dotBrush = new SolidBrush(Enabled ? WindowTheme.Accent : WindowTheme.Muted);
            g.FillEllipse(dotBrush, box.Right - pad - dot, box.Top + pad - 1, dot, dot);
        }

        var textX = (int)Math.Round(badgeRect.Right + UiScale.Px(9, 6));
        var textRight = (int)Math.Round(box.Right - pad - (_selected ? UiScale.Px(10, 8) : 0));
        var textWidth = Math.Max(12, textRight - textX);

        var titleFont = UiScale.Font(9.75f, FontStyle.Bold, minPt: 7.5f);
        var subFont = UiScale.Font(8.25f, minPt: 6.75f);

        var titleColor = !Enabled ? WindowTheme.Muted : WindowTheme.Text;
        var subColor = !Enabled ? WindowTheme.Muted : (_selected ? WindowTheme.Secondary : WindowTheme.Muted);

        if (string.IsNullOrEmpty(_subtitle))
        {
            WindowTheme.DrawText(g, _title, titleFont, new Rectangle(textX, 0, textWidth, Height), titleColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        else
        {
            var topY = (int)Math.Round(box.Top + UiScale.Px(6, 4));
            var midY = (int)Math.Round(box.Top + box.Height * 0.50f);
            WindowTheme.DrawText(g, _title, titleFont, new Rectangle(textX, topY, textWidth, Math.Max(14, midY - topY + 2)), titleColor,
                TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            WindowTheme.DrawText(g, _subtitle, subFont, new Rectangle(textX, midY, textWidth, Math.Max(14, (int)box.Bottom - midY - UiScale.Px(4, 3))), subColor,
                TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    private static Color Blend(Color a, Color b, float amount)
    {
        var t = Math.Clamp(amount, 0f, 1f);
        return Color.FromArgb(
            (int)Math.Round(a.A + (b.A - a.A) * t),
            (int)Math.Round(a.R + (b.R - a.R) * t),
            (int)Math.Round(a.G + (b.G - a.G) * t),
            (int)Math.Round(a.B + (b.B - a.B) * t));
    }
}

/// <summary>
/// Responsive tile grid backed by an existing ComboBox so selection changes, availability,
/// and RecorderWindow validation logic continue working with a single source of truth.
/// </summary>
internal sealed class TactileTileGroup : GlassPanel
{
    private readonly List<TactileOptionTile> _tiles = [];
    private ComboBox? _source;
    private Func<object, (string Title, string Subtitle, string Glyph)>? _describe;
    private int _preferredMaxColumns = 4;
    private int _tileHeight = 52;
    private bool _arranging;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int PreferredMaxColumns
    {
        get => _preferredMaxColumns;
        set { _preferredMaxColumns = Math.Max(1, value); PerformLayout(); }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int TileHeight
    {
        get => _tileHeight;
        set { _tileHeight = Math.Max(36, value); PerformLayout(); }
    }

    internal TactileTileGroup(string name, string accessibleName)
    {
        Name = name;
        AccessibleName = accessibleName;
        AccessibleRole = AccessibleRole.Grouping;
        Margin = Padding.Empty;
        Dock = DockStyle.None;
        Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
    }

    internal void BindToComboBox(ComboBox source, Func<object, (string Title, string Subtitle, string Glyph)> describe)
    {
        _source = source;
        _describe = describe;
        source.SelectedIndexChanged += (_, _) => SyncSelectionOnly();
        source.EnabledChanged += (_, _) => SyncEnabledOnly();
        RefreshFromSource();
    }

    internal void RefreshFromSource()
    {
        if (_source is null || _describe is null || IsDisposed) return;

        var items = _source.Items.Cast<object>().ToArray();
        var matchesExisting = items.Length == _tiles.Count &&
            items.Select((it, idx) => Equals(it, _tiles[idx].OptionValue)).All(x => x);

        if (!matchesExisting)
        {
            SuspendLayout();
            try
            {
                foreach (var old in _tiles)
                {
                    Controls.Remove(old);
                    old.Dispose();
                }
                _tiles.Clear();

                for (var i = 0; i < items.Length; i++)
                {
                    var item = items[i];
                    var (title, subtitle, glyph) = _describe(item);
                    var tile = new TactileOptionTile(item, title, subtitle, glyph, $"{AccessibleName} {title}")
                    {
                        Enabled = _source.Enabled,
                        Selected = Equals(item, _source.SelectedItem)
                    };
                    tile.Click += (_, _) =>
                    {
                        if (_source is { Enabled: true })
                            _source.SelectedItem = tile.OptionValue;
                    };
                    _tiles.Add(tile);
                    Controls.Add(tile);
                }
            }
            finally { ResumeLayout(true); }
            Parent?.PerformLayout();
        }
        else
        {
            SyncSelectionOnly();
            SyncEnabledOnly();
        }
    }

    private void SyncSelectionOnly()
    {
        if (_source is null) return;
        foreach (var tile in _tiles)
            tile.Selected = Equals(tile.OptionValue, _source.SelectedItem);
    }

    private void SyncEnabledOnly()
    {
        if (_source is null) return;
        foreach (var tile in _tiles)
            tile.Enabled = _source.Enabled;
    }

    internal void ApplyUiScale()
    {
        foreach (var tile in _tiles) tile.Invalidate();
        PerformLayout();
    }

    private int ColumnsForWidth(int width)
    {
        if (_tiles.Count <= 1) return 1;
        var minTileWidth = UiScale.Px(116, 92);
        var gap = UiScale.Px(8, 6);
        var fit = Math.Max(1, (width + gap) / (minTileWidth + gap));
        return Math.Clamp(Math.Min(fit, _tiles.Count), 1, _preferredMaxColumns);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var width = Math.Max(180, proposedSize.Width > 0 ? proposedSize.Width : Width);
        var cols = ColumnsForWidth(width);
        var rows = Math.Max(1, (_tiles.Count + cols - 1) / cols);
        var gap = UiScale.Px(8, 6);
        var rowHeight = UiScale.Px(_tileHeight, Math.Max(38, _tileHeight - 10));
        var totalHeight = rows * rowHeight + Math.Max(0, rows - 1) * gap + 2;
        return new Size(width, totalHeight);
    }

    protected override void OnPaintBackground(PaintEventArgs e) =>
        WindowTheme.PaintCanvas(e.Graphics, this, WindowTheme.Surface);

    protected override void OnLayout(LayoutEventArgs e)
    {
        if (_arranging) return;
        _arranging = true;
        try
        {
            var width = Math.Max(120, Width);
            var cols = ColumnsForWidth(width);
            var gap = UiScale.Px(8, 6);
            var rowHeight = UiScale.Px(_tileHeight, Math.Max(38, _tileHeight - 10));
            var tileW = Math.Max(60, (width - gap * (cols - 1)) / cols);

            for (var i = 0; i < _tiles.Count; i++)
            {
                var r = i / cols;
                var c = i % cols;
                var x = c * (tileW + gap);
                var y = r * (rowHeight + gap);
                var w = c == cols - 1 ? Math.Max(tileW, width - x) : tileW;
                var next = new Rectangle(x, y, w, rowHeight);
                if (_tiles[i].Bounds != next) _tiles[i].Bounds = next;
            }
            var rows = Math.Max(1, (_tiles.Count + cols - 1) / cols);
            var targetHeight = rows * rowHeight + Math.Max(0, rows - 1) * gap + 2;
            if (Height != targetHeight) Height = targetHeight;
        }
        finally { _arranging = false; }
        base.OnLayout(e);
    }
}

/// <summary>
/// Responsive two-section row: places two FormSections side-by-side with equalised height
/// on wide desktop viewports, and stacks them cleanly vertically on condensed viewports.
/// </summary>
internal sealed class SectionPair : GlassPanel
{
    private bool _arranging;
    internal FormSection First { get; }
    internal FormSection Second { get; }

    internal SectionPair(string name, FormSection first, FormSection second)
    {
        Name = name;
        First = first;
        Second = second;
        Margin = Padding.Empty;
        Controls.Add(first);
        Controls.Add(second);
        first.CompactColumns = true;
        second.CompactColumns = true;
    }

    private bool SideBySide(int width) => width >= UiScale.Px(860, 720);

    internal void ApplyUiScale()
    {
        First.ApplyUiScale();
        Second.ApplyUiScale();
        PerformLayout();
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var width = Math.Max(260, proposedSize.Width);
        if (SideBySide(width))
        {
            var gap = UiScale.Px(14, 10);
            var leftWidth = (width - gap) / 2;
            var rightWidth = width - gap - leftWidth;
            var leftSize = First.GetPreferredSize(new Size(leftWidth, 0));
            var rightSize = Second.GetPreferredSize(new Size(rightWidth, 0));
            var height = Math.Max(leftSize.Height, rightSize.Height) + UiScale.Px(16, 10);
            return new Size(width, height);
        }
        var s1 = First.GetPreferredSize(new Size(width, 0));
        var s2 = Second.GetPreferredSize(new Size(width, 0));
        var vGap = UiScale.Px(14, 10);
        return new Size(width, s1.Height + vGap + s2.Height + UiScale.Px(16, 10));
    }

    protected override void OnPaintBackground(PaintEventArgs e) =>
        WindowTheme.PaintCanvas(e.Graphics, this, WindowTheme.Background);

    protected override void OnLayout(LayoutEventArgs e)
    {
        if (_arranging) return;
        _arranging = true;
        try
        {
            var width = Math.Max(260, Width);
            if (SideBySide(width))
            {
                var gap = UiScale.Px(14, 10);
                var leftWidth = (width - gap) / 2;
                var rightWidth = width - gap - leftWidth;
                var h1 = First.GetPreferredSize(new Size(leftWidth, 0)).Height;
                var h2 = Second.GetPreferredSize(new Size(rightWidth, 0)).Height;
                var rowH = Math.Max(h1, h2);
                var firstRect = new Rectangle(0, 0, leftWidth, rowH);
                var secondRect = new Rectangle(leftWidth + gap, 0, rightWidth, rowH);
                if (First.Bounds != firstRect) First.Bounds = firstRect;
                if (Second.Bounds != secondRect) Second.Bounds = secondRect;
                var targetHeight = rowH + UiScale.Px(16, 10);
                if (Height != targetHeight) Height = targetHeight;
            }
            else
            {
                var vGap = UiScale.Px(14, 10);
                var s1 = First.GetPreferredSize(new Size(width, 0));
                var s2 = Second.GetPreferredSize(new Size(width, 0));
                var firstRect = new Rectangle(0, 0, width, s1.Height);
                var secondRect = new Rectangle(0, s1.Height + vGap, width, s2.Height);
                if (First.Bounds != firstRect) First.Bounds = firstRect;
                if (Second.Bounds != secondRect) Second.Bounds = secondRect;
                var targetHeight = s1.Height + vGap + s2.Height + UiScale.Px(16, 10);
                if (Height != targetHeight) Height = targetHeight;
            }
        }
        finally { _arranging = false; }
        base.OnLayout(e);
    }
}
