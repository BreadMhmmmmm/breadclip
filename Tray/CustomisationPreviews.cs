using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

internal sealed class ThemePresetPicker : GlassPanel
{
    private readonly List<ThemePresetButton> _tiles = [];
    private readonly List<PresetGroup> _groups = [];
    internal event Action<ThemePreset>? Selected;
    private readonly bool _mascots;
    private readonly bool _compact;
    private Font? _groupFont;
    private string _groupFontFamily = "";
    private int _groupFontDpi;

    private sealed record PresetGroup(string? Title, IReadOnlyList<ThemePreset> Presets, List<ThemePresetButton> Tiles, GlassLabel? Heading);

    internal ThemePresetPicker(bool mascots = false, bool compact = false)
    {
        _mascots = mascots; _compact = compact;
        Name = mascots ? "MascotPresets" : "ThemePresets"; Dock = DockStyle.Fill; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; Height = 288;
        var groups = mascots
            ? new[] { new PresetGroup(null, AppearancePresets.Themes, [], null) }
            : new[]
            {
                new PresetGroup("Dark", AppearancePresets.ThemePickerOrder().Where(preset => preset.Theme == AppTheme.Dark).ToArray(), [], null),
                new PresetGroup("Light", AppearancePresets.ThemePickerOrder().Where(preset => preset.Theme == AppTheme.Light).ToArray(), [], null)
            };
        if (!mascots) RefreshGroupFont();
        foreach (var group in groups)
        {
            GlassLabel? heading = null;
            if (group.Title is { } title)
            {
                heading = new GlassLabel
                {
                    Name = title + "AtmospheresHeading", Text = title, AccessibleName = title + " atmospheres",
                    AccessibleRole = AccessibleRole.StaticText, AutoSize = false, TabStop = false,
                    TextAlign = ContentAlignment.MiddleLeft, ForeColor = WindowTheme.Secondary, Font = _groupFont!
                };
                Controls.Add(heading);
            }
            var tiles = new List<ThemePresetButton>();
            foreach (var preset in group.Presets)
            {
                var button = new ThemePresetButton(preset, mascots, compact);
                button.Click += (_, _) => Selected?.Invoke(preset);
                _tiles.Add(button); tiles.Add(button); Controls.Add(button);
            }
            _groups.Add(group with { Tiles = tiles, Heading = heading });
        }
    }
    internal void Set(AppearancePreferences value) { foreach (var tile in _tiles) tile.SetSelected(tile.Preset.Matches(value)); }
    internal void SetMascot(string? mascot) { foreach (var tile in _tiles) tile.SetSelected(tile.Preset.Name == mascot); }
    private int Columns(int width) => _mascots ? Math.Clamp(width / (116 * DeviceDpi / 96), 2, 8) : _compact ? Math.Clamp(width / (100 * DeviceDpi / 96), 2, 4) : width >= 880 * DeviceDpi / 96 ? 4 : 2;

    private int TileHeight => (int)((_mascots ? 92 : _compact ? 50 : 132) * DeviceDpi / 96f);
    private int TileGap => (_compact ? 8 : 12) * DeviceDpi / 96;
    private int HeadingHeight => (_compact ? 18 : 22) * DeviceDpi / 96;
    private int HeadingGap => (_compact ? 2 : 3) * DeviceDpi / 96;
    private int GroupGap => (_compact ? 4 : 8) * DeviceDpi / 96;

    private void RefreshGroupFont()
    {
        if (_mascots || (_groupFontFamily == UiFonts.StyleFamily && _groupFontDpi == DeviceDpi)) return;
        var next = UiScale.DensityFont(9.5f, DeviceDpi / 96f, FontStyle.Bold, minPt: 8f);
        _groupFont = next; _groupFontFamily = UiFonts.StyleFamily; _groupFontDpi = DeviceDpi;
        foreach (var group in _groups) if (group.Heading is { } heading) heading.Font = next;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        // TableLayout probes children with a narrow width before allocating full-span rows.
        // Measure against the row's actual available width, as the tiles do when laid out.
        var width = Parent is TableLayoutPanel table ? Math.Max(1, table.ClientSize.Width - table.Padding.Horizontal - Margin.Horizontal)
            : proposedSize.Width > 0 ? proposedSize.Width : Math.Max(300, Width);
        var columns = Columns(width); var tileHeight = TileHeight; var gap = TileGap;
        var height = 0;
        for (var groupIndex = 0; groupIndex < _groups.Count; groupIndex++)
        {
            var group = _groups[groupIndex];
            if (groupIndex > 0) height += GroupGap;
            if (group.Heading is not null) height += HeadingHeight + HeadingGap;
            var rows = (int)Math.Ceiling(group.Tiles.Count / (double)columns);
            height += rows * tileHeight + Math.Max(0, rows - 1) * gap;
        }
        return new(width, height);
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e); if (_tiles is null) return;
        RefreshGroupFont();
        var columns = Columns(Width); var gap = TileGap; var tileHeight = TileHeight;
        var width = Math.Max(1, (Width - (columns - 1) * gap) / columns); var y = 0;
        foreach (var group in _groups)
        {
            if (group.Heading is { } heading)
            {
                if (y > 0) y += GroupGap;
                heading.SetBounds(0, y, Width, HeadingHeight);
                y += HeadingHeight + HeadingGap;
            }
            for (var i = 0; i < group.Tiles.Count; i++)
                group.Tiles[i].SetBounds(i % columns * (width + gap), y + i / columns * (tileHeight + gap), width, tileHeight);
            var rows = (int)Math.Ceiling(group.Tiles.Count / (double)columns);
            y += rows * tileHeight + Math.Max(0, rows - 1) * gap;
        }
    }

    private sealed class ThemePresetButton : Button
    {
        internal ThemePreset Preset { get; }
        private bool _selected, _hover;
        private readonly bool _mascotOnly, _compact;
        private Bitmap? _raster;
        private (Size Size, int Dpi, Color Canvas, Color Surface, Color Edge, Color Text, Color Detail, bool Selected, string Typeface) _rasterKey;
        internal ThemePresetButton(ThemePreset preset, bool mascotOnly, bool compact)
        {
            _mascotOnly = mascotOnly; _compact = compact;
            Preset = preset; Text = AccessibleName = mascotOnly ? preset.Name : preset.Name + ", " + preset.Detail; AccessibleRole = AccessibleRole.RadioButton; Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }
        internal void SetSelected(bool value) { _selected = value; Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 24 || Height < 24) return;
            var hue = _selected || Focused ? WindowTheme.AccentSelected : _hover ? WindowTheme.BorderHover : WindowTheme.Border;
            var key = (Size, DeviceDpi, BackColor, WindowTheme.Surface, hue, WindowTheme.Text, WindowTheme.Secondary, _selected, UiFonts.StyleFamily);
            if (_raster is null || _rasterKey != key)
            {
                _raster?.Dispose();
                _raster = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                _raster.SetResolution(DeviceDpi, DeviceDpi);
                using var painter = Graphics.FromImage(_raster);
                PaintTile(painter, hue);
                _rasterKey = key;
            }
            e.Graphics.DrawImageUnscaled(_raster, Point.Empty);
        }
        private void PaintTile(Graphics g, Color hue)
        {
            WindowTheme.PaintCanvas(g, this, BackColor); g.SmoothingMode = SmoothingMode.AntiAlias; var scale = DeviceDpi / 96f;
            var bounds = new Rectangle(1, 1, Width - 3, Height - 3); using var shape = WindowTheme.Round(bounds, 10);
            using var fill = new SolidBrush(WindowTheme.Surface); using var edge = new Pen(hue, _selected ? 2 : 1);
            g.FillPath(fill, shape); g.DrawPath(edge, shape);
            if (_mascotOnly)
            {
                var side = (int)(54 * scale);
                AppBrand.DrawQualityBread(g, new Rectangle((Width - side) / 2, (int)(7 * scale), side, side),
                    InstantReplay.Poc.Encoding.RecordingQuality.Qhd, Preset.Name);
                WindowTheme.DrawText(g, Preset.Name, Font, new Rectangle(4, (int)(62 * scale), Width - 8, (int)(23 * scale)),
                    WindowTheme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                return;
            }
            var demo = new Rectangle(10, _compact ? 4 : 10, Width - 20, (int)((_compact ? 19 : 62) * scale)); var bg = AppearancePreferences.Colour(Preset.Background); var accent = Preset.Name=="Breadify"?Color.FromArgb(72,209,122):AppearancePreferences.Colour(Preset.Accent);
            using var canvas = new SolidBrush(bg); using var panel = new SolidBrush(Preset.Theme == AppTheme.Light ? Color.FromArgb(255, 254, 251) : WindowTheme.Blend(bg, Color.White, .08));
            using var tint = new SolidBrush(Color.FromArgb(75, accent)); using var ink = new SolidBrush(accent); using var round = WindowTheme.Round(demo, 6); g.FillPath(canvas, round);
            g.FillRectangle(tint, demo.X + 5, demo.Y + 5, demo.Width / 7, demo.Height - 10);
            var left = demo.X + demo.Width / 5; var top = demo.Y + 7;
            g.FillRectangle(panel, left, top, demo.Width * .48f, demo.Height - 14); g.FillRectangle(panel, left + demo.Width * .51f, top, demo.Width * .23f, demo.Height - 14);
            g.FillRectangle(ink, left + 6, top + 6, Math.Max(3, demo.Width * .18f), 4);
            var mascotSize = Math.Min(demo.Height - 8, Math.Max(18, demo.Width / 3));
            AppBrand.DrawQualityBread(g, new Rectangle(demo.Right - mascotSize - 5, demo.Top + (demo.Height - mascotSize) / 2, mascotSize, mascotSize),
                InstantReplay.Poc.Encoding.RecordingQuality.Qhd, Preset.Name);
            var nameBounds = new Rectangle(12, demo.Bottom + (_compact ? 0 : 7), Width - (_compact && _selected ? 40 : 24), (int)((_compact ? 20 : 22) * scale));
            WindowTheme.DrawText(g, Preset.Name, Font, nameBounds, WindowTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (_compact && _selected) AppIcons.Draw(g, "\uE73E", new Rectangle(Width - 23, nameBounds.Top + (nameBounds.Height - 13) / 2, 13, 13), WindowTheme.Accent);
            if (!_compact) WindowTheme.DrawText(g, Preset.Detail, Font, new Rectangle(12, demo.Bottom + (int)(27 * scale), Width - 24, (int)(22 * scale)), WindowTheme.Secondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) _raster?.Dispose();
            base.Dispose(disposing);
        }
    }
}

internal sealed class HomeLayoutDiagram : Control
{
    private AppearancePreferences _value = new(), _preview = new();
    private HomeWidget _selected = HomeWidget.Clips;
    private HomeWidget? _dragging, _over;
    private Point _pressed;
    private bool _compact;
    private readonly UiMotion _motion = new();
    private Dictionary<HomeWidget, RectangleF> _drawn = [];
    internal event Action<AppearancePreferences>? Changed;
    internal event Action<HomeWidget>? SelectionChanged;
    internal HomeLayoutDiagram()
    { Name = "HomeLayoutDiagram"; AccessibleName = "Home layout diagram; drag cards, or select a widget and use Alt plus arrow keys"; AccessibleRole = AccessibleRole.Pane; AutoSize = true; Height = 330; TabStop = true; DoubleBuffered = true; Cursor = Cursors.Hand; SetStyle(ControlStyles.ResizeRedraw, true); }
    internal void Set(AppearancePreferences value) { _value = value; if (_dragging is null) { _preview = value; Arrange(false); } }
    internal void SelectWidget(HomeWidget widget) { _selected = widget; Invalidate(); }
    internal void SetCompact(bool compact) { _compact = compact; Arrange(true); }
    public override Size GetPreferredSize(Size proposedSize) => new(Math.Max(320, proposedSize.Width), 330 * DeviceDpi / 96);
    private Dictionary<HomeWidget, RectangleF> Boxes(AppearancePreferences preferences)
    {
        var width = _compact ? 820 : 1440; var plan = HomeLayoutPlan.Build(preferences.Home, width, _compact ? 980 : 750);
        var viewport = new Rectangle(18, 38, Math.Max(1, Width - 36), Math.Max(1, Height - 56));
        return plan.Cards.ToDictionary(pair => pair.Key, pair => new RectangleF(viewport.X + pair.Value.X * viewport.Width / (float)width,
            viewport.Y + pair.Value.Y * viewport.Height / (float)Math.Max(1, plan.Height), pair.Value.Width * viewport.Width / (float)width, pair.Value.Height * viewport.Height / (float)Math.Max(1, plan.Height)));
    }
    private void Arrange(bool animate)
    {
        var after = Boxes(_preview); var before = _drawn.ToDictionary(pair => pair.Key, pair => pair.Value);
        if (!animate || before.Count == 0) { _drawn = after; Invalidate(); return; }
        _motion.Start(160, progress =>
        { _drawn = after.ToDictionary(pair => pair.Key, pair => { var to = pair.Value; var from = before.GetValueOrDefault(pair.Key, to); return new RectangleF(from.X + (to.X - from.X) * (float)progress, from.Y + (to.Y - from.Y) * (float)progress, from.Width + (to.Width - from.Width) * (float)progress, from.Height + (to.Height - from.Height) * (float)progress); }); Invalidate(); });
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); if (_value is not null) Arrange(false); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; WindowTheme.PaintCanvas(g, this, BackColor);
        using var frame = WindowTheme.Round(new Rectangle(1, 1, Width - 3, Height - 3), 12); using var fill = new SolidBrush(WindowTheme.Input); using var border = new Pen(WindowTheme.Border); g.FillPath(fill, frame); g.DrawPath(border, frame);
        WindowTheme.DrawText(g, "HOME  /  " + (_compact ? "Compact preview" : "Desktop preview"), Font, new Rectangle(18, 8, Width - 36, 24), WindowTheme.Secondary, TextFormatFlags.VerticalCenter);
        foreach (var pair in _drawn)
        {
            var box = pair.Value; if (box.Width < 1 || box.Height < 1) continue;
            using var shape = WindowTheme.Round(box, 9); using var surface = new SolidBrush(WindowTheme.Surface);
            using var edge = new Pen(pair.Key == _selected || pair.Key == _over ? WindowTheme.AccentSelected : WindowTheme.BorderHover, pair.Key == _selected ? 2 : 1);
            g.FillPath(surface, shape); g.DrawPath(edge, shape);
            var title = Rectangle.Round(new RectangleF(box.X + 10, box.Y + 6, box.Width - 20, Math.Min(26, box.Height - 8)));
            WindowTheme.DrawText(g, "⠿  " + AppearancePreferences.WidgetName(pair.Key), Font, title, WindowTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (box.Height > 72)
            {
                var content = new RectangleF(box.X + 12, box.Y + 39, box.Width - 24, box.Height - 51);
                using var tint = new SolidBrush(Color.FromArgb(28, WindowTheme.Accent)); using var detail = new SolidBrush(WindowTheme.Border);
                if (pair.Key is HomeWidget.Clips or HomeWidget.Latest)
                { var count = pair.Key == HomeWidget.Clips ? 3 : 1; var cell = (content.Width - (count - 1) * 8) / count; for (var i = 0; i < count; i++) { using var well = WindowTheme.Round(new RectangleF(content.X + i * (cell + 8), content.Y, cell, content.Height), 6); g.FillPath(tint, well); } }
                else { g.FillRectangle(tint, content); g.FillRectangle(detail, content.X + 10, content.Y + content.Height / 2, content.Width * .6f, 5); }
            }
        }
        if (_drawn.Count == 0) WindowTheme.DrawText(g, "All widgets are hidden. Choose a widget below to show it again.", Font, new Rectangle(24, 55, Width - 48, Height - 80), WindowTheme.Secondary, TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
    }
    private HomeWidget? Hit(Point point) => _drawn.Where(pair => pair.Value.Contains(point)).Select(pair => (HomeWidget?)pair.Key).FirstOrDefault();
    protected override void OnMouseDown(MouseEventArgs e)
    { base.OnMouseDown(e); if (e.Button != MouseButtons.Left || Hit(e.Location) is not { } widget) return; Focus(); _selected = widget; SelectionChanged?.Invoke(widget); _pressed = e.Location; _dragging = widget; _preview = _value; Capture = true; Invalidate(); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e); if (_dragging is not { } source || Math.Abs(e.X - _pressed.X) + Math.Abs(e.Y - _pressed.Y) < 8) return;
        if (Hit(e.Location) is { } target && target != source && _over != target) { _over = target; _preview = _value.Move(source, target); Arrange(true); }
    }
    protected override void OnMouseUp(MouseEventArgs e)
    { base.OnMouseUp(e); if (_dragging is null) return; var changed = !_value.Home.SequenceEqual(_preview.Home); _dragging = null; _over = null; Capture = false; _value = _preview; if (changed) Changed?.Invoke(_preview); Invalidate(); }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (_dragging is not null && !Capture) { _dragging = null; _over = null; _preview = _value; Arrange(true); } }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); if (e.KeyCode == Keys.Escape && _dragging is not null) { Capture = false; e.Handled = true; return; }
        if (!e.Alt || e.KeyCode is not (Keys.Up or Keys.Down)) return;
        var order=_value.Home.Where(row=>row.Widget!=HomeWidget.Latest).ToArray();
        var index = Array.FindIndex(order, row => row.Widget == _selected); var next = Math.Clamp(index + (e.KeyCode == Keys.Up ? -1 : 1), 0, order.Length-1);
        if (next != index) Changed?.Invoke(_value.Move(_selected, order[next].Widget)); e.Handled = true;
    }
    protected override void Dispose(bool disposing) { if (disposing) _motion.Dispose(); base.Dispose(disposing); }
}
