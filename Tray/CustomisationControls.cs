using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

// Equal tiles in as many columns as fit. A long set shows its first rows until it is
// opened; the tile in use is always among the ones shown.
internal sealed class ChoiceGallery : GlassPanel
{
    private readonly Control[] _tiles;
    private readonly int _tileWidth, _tileHeight, _short;
    private readonly RoundedButton _more = new("") { AutoSize = false, MinimumSize = Size.Empty, Borderless = true };
    private Func<Control, bool> _filter = _ => true;
    private Control? _selected;
    private bool _open, _arranging;

    // shortCount 0 always shows everything.
    internal ChoiceGallery(string name, string title, Control[] tiles, int tileWidth, int tileHeight, int shortCount = 0)
    {
        Name = name; AccessibleName = title; AccessibleRole = AccessibleRole.Grouping;
        _tiles = tiles; _tileWidth = tileWidth; _tileHeight = tileHeight; _short = shortCount;
        _more.Name = name + "More"; _more.Click += (_, _) => { _open = !_open; Remeasure(); };
        Controls.AddRange(tiles); Controls.Add(_more);
    }
    internal void Filter(Func<Control, bool> filter) { _filter = filter; Remeasure(); }
    internal void Select(Control? tile)
    {
        foreach (var item in _tiles) item.AccessibleDescription = item == tile ? "Selected" : "";
        if (_selected == tile) return;
        _selected = tile; Remeasure();
    }
    private void Remeasure() { if (Parent is SettingRow row) row.Remeasure(); PerformLayout(); }
    private int Arrange(int width, bool commit)
    {
        var gap = UiScale.Px(8, 6); var least = UiScale.Px(_tileWidth, _tileWidth * 3 / 4); var height = UiScale.Px(_tileHeight, _tileHeight * 3 / 4); var more = UiScale.Px(34, 28);
        var columns = Math.Max(2, (width + gap) / (least + gap)); var cell = (width - gap * (columns - 1)) / columns;
        var matching = _tiles.Where(_filter).ToList(); var limit = _short == 0 ? matching.Count : (_short + columns - 1) / columns * columns;
        var shortened = matching.Count > limit; var shown = matching;
        if (shortened && !_open)
        {
            shown = matching.Take(limit).ToList();
            if (_selected is not null && matching.Contains(_selected) && !shown.Contains(_selected)) shown[^1] = _selected;
        }
        var rows = (shown.Count + columns - 1) / columns; var bottom = Math.Max(0, rows * (height + gap) - gap);
        if (commit)
        {
            for (var i = 0; i < shown.Count; i++) shown[i].SetBounds(i % columns * (cell + gap), i / columns * (height + gap), cell, height);
            foreach (var tile in _tiles) tile.Visible = shown.Contains(tile);
            _more.Text = _open ? "Show fewer" : $"Show all {matching.Count}"; _more.AccessibleName = $"{_more.Text}: {AccessibleName}"; _more.Visible = shortened;
            _more.SetBounds(0, bottom + gap, UiScale.Px(130, 100), more);
        }
        return shortened ? bottom + gap + more : bottom;
    }
    public override Size GetPreferredSize(Size proposedSize) => new(proposedSize.Width, Arrange(Math.Max(120, proposedSize.Width), commit: false));
    protected override void OnLayout(LayoutEventArgs e)
    {
        if (_arranging || _tiles is null) return;
        _arranging = true; try { Arrange(Math.Max(120, Width), commit: true); } finally { _arranging = false; }
    }
}

internal sealed class PetTile : Button
{
    private bool _hover, _selected;
    private AppearancePreferences _appearance = new();
    internal DesktopPetStyle Pet { get; }
    internal PetTile(DesktopPetStyle pet)
    {
        Pet = pet; Name = "PetRoster_" + pet.Id.Replace(" ", ""); Text = pet.Name; AccessibleName = pet.Name + " desktop pet"; AccessibleRole = AccessibleRole.RadioButton;
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    internal void Set(AppearancePreferences appearance, bool selected) { _appearance = appearance; _selected = selected; Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; WindowTheme.PaintCanvas(g, this, WindowTheme.Surface); g.SmoothingMode = SmoothingMode.AntiAlias;
        if (Width < 12 || Height < 12) return;
        using var shape = WindowTheme.Round(new RectangleF(1, 1, Width - 3, Height - 3), UiScale.Radius(10));
        using var fill = new SolidBrush(_hover ? WindowTheme.HoverSurface : WindowTheme.Surface);
        using var edge = new Pen(_selected || Focused ? WindowTheme.AccentSelected : _hover ? WindowTheme.BorderHover : WindowTheme.Border, _selected ? 2 : 1);
        g.FillPath(fill, shape); g.DrawPath(edge, shape);
        var label = UiScale.Px(24, 18); var side = Math.Max(8, Height - label - UiScale.Px(16, 11));
        AppBrand.DrawQualityBread(g, new Rectangle((Width - side) / 2, UiScale.Px(8, 5), side, side), InstantReplay.Poc.Encoding.RecordingQuality.Qhd, DesktopPetCatalog.MascotPreviewName(Pet.Id, _appearance));
        WindowTheme.DrawText(g, Text, UiScale.Font(9f, minPt: 7.25f), new Rectangle(4, Height - label - UiScale.Px(5, 3), Width - 8, label), WindowTheme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -5, -5));
    }
}

// The colour itself, with its value, opens the colour picker.
internal sealed class ColourButton : Button
{
    private int _value;
    private bool _hover;
    internal ColourButton(string name)
    {
        Name = name; Cursor = Cursors.Hand; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    internal void Set(int value) { _value = value; AccessibleDescription = $"#{value:X6}"; Invalidate(); }
    public override Size GetPreferredSize(Size proposedSize) => new(UiScale.Px(128, 100), UiScale.Px(38, 30));
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; WindowTheme.PaintCanvas(g, this, WindowTheme.Surface); g.SmoothingMode = SmoothingMode.AntiAlias;
        if (Width < 20 || Height < 14) return;
        using var shape = WindowTheme.Round(new RectangleF(.5f, .5f, Width - 2, Height - 2), 7);
        using var fill = new SolidBrush(WindowTheme.Input); using var edge = new Pen(Focused ? WindowTheme.Accent : _hover && Enabled ? WindowTheme.BorderHover : WindowTheme.InputBorder);
        g.FillPath(fill, shape); g.DrawPath(edge, shape);
        var side = Height - UiScale.Px(16, 12); var swatch = new RectangleF((Height - side) / 2f, (Height - side) / 2f, side, side);
        using var sample = WindowTheme.Round(swatch, 4); using var rim = new Pen(WindowTheme.BorderHover);
        using var colour = new SolidBrush(Color.FromArgb(Enabled ? 255 : 90, AppearancePreferences.Colour(_value)));
        g.FillPath(colour, sample); g.DrawPath(rim, sample);
        var left = (int)swatch.Right + UiScale.Px(9, 6);
        WindowTheme.DrawText(g, $"#{_value:X6}", Font, new Rectangle(left, 0, Math.Max(1, Width - left - 4), Height), Enabled ? WindowTheme.Text : WindowTheme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

// The preview with the save state, and Undo after a reset.
internal sealed class CustomisationAside : GlassPanel
{
    private readonly Control _stage, _note;
    private readonly Button _undo;
    internal CustomisationAside(Control stage, Control note, Button undo) { Name = "CustomisationAside"; _stage = stage; _note = note; _undo = undo; Controls.AddRange([stage, note, undo]); }
    internal void ApplyUiScale() { _stage.Font = _note.Font = _undo.Font = UiScale.Font(9.5f, minPt: 7.5f); PerformLayout(); }
    protected override void OnPaintBackground(PaintEventArgs e) => WindowTheme.PaintCanvas(e.Graphics, this, WindowTheme.Background);
    protected override void OnLayout(LayoutEventArgs e)
    {
        if (_undo is null || Width < 1 || Height < 1) return;
        var gap = UiScale.Px(14, 10); var button = new Size(UiScale.Px(96, 76), UiScale.Px(38, 30)); var line = UiScale.Px(46, 36);
        if ((Parent as PreferencePages)?.AsideAbove == true)
        {
            var width = Math.Min((int)(Height * 1.7), Width * 3 / 5); _stage.SetBounds(0, 0, width, Height);
            var left = width + gap; var room = Math.Max(1, Width - left);
            _note.SetBounds(left, Math.Max(0, Height / 2 - line), room, line); _undo.SetBounds(left, Height / 2 + gap / 2, button.Width, button.Height);
            return;
        }
        var height = Math.Max(1, Math.Min((int)(Width * .64), Height - line - gap)); _stage.SetBounds(0, 0, Width, height);
        var text = _undo.Visible ? Width - button.Width - gap : Width;
        _note.SetBounds(0, height + gap / 2, Math.Max(1, text), line); _undo.SetBounds(Width - button.Width, height + gap / 2 + (line - button.Height) / 2, button.Width, button.Height);
    }
}
