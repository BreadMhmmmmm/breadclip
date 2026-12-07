using System.ComponentModel;

namespace InstantReplay.Tray;

internal enum EditorTool { Export = -1, Crop, Trim, Zoom, Speed, Filters, Text, Blur, Highlights, Audio, Sounds, Captions }

// The editing tools as one column of native buttons on the pane's outer edge.
// It stays in place when the pane is hidden, so a tool is always one click away.
internal sealed class EditorToolRail : GlassPanel
{
    // A full title sits beside each icon. Narrow windows put it underneath.
    internal const int RailWidth = 148, NarrowWidth = 136, StackedWidth = 78;
    internal static int WidthFor(int pane) => pane >= 580 ? RailWidth : pane >= 440 ? NarrowWidth : StackedWidth;
    private const int WideItem = 46, LabelledItem = 47, CompactItem = 42;
    // Each tool keeps one colour in the rail, in its settings and on the video.
    internal static Color Tint(EditorTool tool) => ColorTranslator.FromHtml(tool switch
    {
        EditorTool.Trim => "#ffd02e", EditorTool.Zoom => "#b69df5", EditorTool.Speed => "#dda56c", EditorTool.Filters => "#dd97c0",
        EditorTool.Highlights => "#e8b36c", EditorTool.Audio => "#63ccb3", EditorTool.Sounds => "#e16c6d", EditorTool.Export => "#8fd18f",
        EditorTool.Text => "#7fd6e8", EditorTool.Blur => "#aeb9cc",
        _ => "#73aef1"
    });
    internal static readonly IReadOnlyList<(EditorTool Tool, string Label, string Title, string Glyph)> Tools =
    [
        (EditorTool.Crop, "Crop", "Crop", ""),
        (EditorTool.Trim, "Trim", "Trim", ""),
        (EditorTool.Zoom, "Zoom", "Zoom", ""),
        (EditorTool.Speed, "Speed", "Speed", ""),
        (EditorTool.Filters, "Filters", "Filters", ""),
        (EditorTool.Text, "Text", "Text", "\uE8D2"),
        (EditorTool.Blur, "Blur", "Blur", "\uED1A"),
        (EditorTool.Highlights, "Highlights", "Highlights", ""),
        (EditorTool.Audio, "Audio", "Audio", ""),
        (EditorTool.Sounds, "Sound effects", "Sound effects", ""),
        (EditorTool.Captions, "Captions", "Captions", ""),
        (EditorTool.Export, "Export", "Export", "")
    ];
    private readonly EditorRailButton[] _buttons;
    private readonly ToolTip _tips = new();
    private bool _open = true, _labels = true, _wide = true;
    private EditorTool _selected = EditorTool.Export;
    internal event Action<EditorTool>? ToolInvoked;
    internal bool ShowsLabels => _labels;
    internal bool Wide => _wide;
    // The selection is one shape that travels between the tools.
    internal double PillTop => _glide.Current?.Y ?? _pillTop;
    internal double RestingTop => _pillTop;
    internal IReadOnlyList<EditorRailButton> Buttons => _buttons;
    internal bool PaneOpen => _open;

    internal EditorToolRail()
    {
        _glide = new(this);
        Name = "EditorToolRail"; AccessibleName = "Editing tools"; AccessibleRole = AccessibleRole.ToolBar; Margin = Padding.Empty;
        _buttons = Tools.Select(entry => new EditorRailButton(this, entry.Tool, entry.Label, entry.Title, entry.Glyph)).ToArray();
        foreach (var button in _buttons)
        {
            button.Click += (_, _) => ToolInvoked?.Invoke(button.Tool);
            button.Enter += (_, _) => RoveTo(button);
        }
        Controls.AddRange(_buttons); RoveTo(_buttons[0]);
    }
    // Tab reaches the rail once; the arrow keys move inside it.
    private void RoveTo(EditorRailButton target) { foreach (var button in _buttons) button.TabStop = button == target; }
    internal void MoveFocus(EditorRailButton from, Keys key)
    {
        var at = Array.IndexOf(_buttons, from); var count = _buttons.Length;
        var next = key switch { Keys.Up => (at + count - 1) % count, Keys.Down => (at + 1) % count, Keys.Home => 0, _ => count - 1 };
        _buttons[next].Focus();
    }
    internal void FocusTool(EditorTool tool) => _buttons.First(button => button.Tool == tool).Focus();
    private readonly SelectionGlide _glide; private double _pillTop; private int _item;
    internal Task SelectionMotion => _glide.Completion;
    // While the glide pictures the rail: 1 is without any highlight, 2 is fully lit.
    internal int Picture { get; private set; }
    private void PictureRail(Graphics graphics, bool lit)
    {
        Picture = lit ? 2 : 1;
        try
        {
            OnPaintBackground(new(graphics, ClientRectangle)); OnPaint(new(graphics, ClientRectangle));
            foreach (var button in _buttons) { var state = graphics.Save(); graphics.TranslateTransform(button.Left, button.Top); graphics.SetClip(button.ClientRectangle, System.Drawing.Drawing2D.CombineMode.Intersect); button.PaintPicture(graphics); graphics.Restore(state); }
        }
        finally { Picture = 0; }
    }
    private void MovePill(bool animate)
    {
        var target = _buttons.First(button => button.Tool == _selected); var from = new RectangleF(target.Left, (float)_pillTop, target.Width, target.Height);
        if (!animate && _glide.Running && _pillTop == target.Top && Visible) return;
        _pillTop = target.Top;
        if (animate && _open) _glide.To(from, target.Bounds, 10 * DeviceDpi / 96f, PictureRail); else _glide.Cancel();
        foreach (var button in _buttons) button.Invalidate();
    }
    internal void Select(EditorTool tool)
    {
        var moved = _selected != tool; _selected = tool; if (moved) MovePill(true);
        foreach (var button in _buttons)
        {
            button.SetSelected(_open && button.Tool == tool);
            if (button.Tool == tool && !ContainsFocus) RoveTo(button);
        }
    }
    internal void SettleButtons() { foreach (var button in _buttons) button.Settle(); }
    internal void Settle() { _glide.Cancel(); MovePill(false); foreach (var button in _buttons) button.Settle(); }
    internal void SetPane(bool open)
    {
        if (_open == open) return;
        _open = open; Select(_selected); MovePill(false); Invalidate();
    }
    internal void SetEdited(EditorTool tool, bool edited) => _buttons.First(button => button.Tool == tool).SetEdited(edited);
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_buttons is null || Height < 1) return;
        var scale = DeviceDpi / 96d; _wide = Width >= 110 * scale; var inset = (int)Math.Round((_wide ? 8 : 4) * scale);
        var available = Math.Max(_buttons.Length, Height - inset * 2);
        var labels = _wide || available >= (int)(LabelledItem * scale) * _buttons.Length;
        var item = _wide ? Math.Min((int)(WideItem * scale), available / _buttons.Length) : labels ? (int)(LabelledItem * scale) : Math.Min((int)(CompactItem * scale), available / _buttons.Length);
        // Keep the rows where they are when a track takes or gives back a little height.
        if (_wide) { if (_item > 0 && _item * _buttons.Length <= available && item - _item <= 5) item = _item; else if (item < (int)(WideItem * scale)) item = Math.Max(item - 4, Math.Min(item, (int)(30 * scale))); _item = item; } else _item = 0;
        if (labels != _labels || string.IsNullOrEmpty(_tips.GetToolTip(_buttons[0])) && !labels)
        {
            _labels = labels;
            foreach (var button in _buttons) { _tips.SetToolTip(button, labels && button.Text == button.AccessibleName ? "" : button.AccessibleName); button.Invalidate(); }
        }
        for (var i = 0; i < _buttons.Length; i++) _buttons[i].SetBounds(inset, inset + i * item, Math.Max(1, Width - inset * 2), Math.Max(1, item - 2));
        MovePill(false);
    }
    protected override void Dispose(bool disposing) { if (disposing) { _tips.Dispose(); _glide.Dispose(); } base.Dispose(disposing); }
}

internal sealed class EditorRailButton : Button
{
    private readonly EditorToolRail _rail;
    private readonly string _glyph;
    private readonly UiMotion _motion = new();
    private readonly Font _labelFont = new(UiFonts.Family, 8f), _wideFont = new(UiFonts.Family, 9.75f), _iconFont = new("Segoe Fluent Icons", 13f);
    private double _selection, _hover;
    private bool _pointer, _pressed;
    internal EditorTool Tool { get; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Selected { get; private set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Edited { get; private set; }

    internal EditorRailButton(EditorToolRail rail, EditorTool tool, string label, string title, string glyph)
    {
        _rail = rail; Tool = tool; _glyph = glyph;
        Name = "EditorTool" + tool; Text = label; AccessibleName = title; AccessibleRole = AccessibleRole.PageTab;
        Margin = Padding.Empty; AutoSize = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Describe();
    }
    internal void SetSelected(bool selected)
    {
        if (Selected == selected) return;
        Selected = selected; Describe(); Animate();
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
    }
    internal void SetEdited(bool edited)
    {
        if (Edited == edited) return;
        Edited = edited; Describe(); Invalidate();
    }
    private void Describe() => AccessibleDescription = (Selected ? "Open. Press to hide the tools." : "Show these tools.") + (Edited ? " This clip uses it." : "");
    internal void Settle() { _motion.Stop(); _selection = Selected ? 1 : 0; _hover = _pointer ? 1 : 0; Invalidate(); }
    // Every change starts from what is on screen, so rapid switching never jumps.
    private void Animate()
    {
        var selection = _selection; var hover = _hover; double toSelection = Selected ? 1 : 0, toHover = _pointer ? 1 : 0;
        if (!Visible || !IsHandleCreated) { Settle(); return; }
        _motion.Start(MotionTokens.FeedbackMs, t => { _selection = selection + (toSelection - selection) * t; _hover = hover + (toHover - hover) * t; Invalidate(); });
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _pointer = true; Animate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _pointer = _pressed = false; Animate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = e.Button == MouseButtons.Left; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override bool IsInputKey(Keys keys) => keys is Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keys);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyData is Keys.Up or Keys.Down or Keys.Home or Keys.End) { _rail.MoveFocus(this, e.KeyData); e.Handled = true; return; }
        base.OnKeyDown(e);
    }
    protected override void OnPaintBackground(PaintEventArgs e) => WindowTheme.PaintCanvas(e.Graphics, this, Parent?.BackColor ?? WindowTheme.Surface);
    internal void PaintPicture(Graphics graphics) => OnPaint(new(graphics, ClientRectangle));
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; OnPaintBackground(e);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var scale = DeviceDpi / 96f; var face = new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f);
        using var shape = WindowTheme.Round(face, 8 * scale);
        if (_hover > 0 || _pressed)
        {
            using var hover = new SolidBrush(Color.FromArgb((int)((_pressed ? 30 : 16) * Math.Max(_hover, _pressed ? 1 : 0)), WindowTheme.Text));
            g.FillPath(hover, shape);
        }
        if (_rail.Picture == 2) { using var lit = new SolidBrush(Color.FromArgb(34, WindowTheme.Text)); g.FillRectangle(lit, ClientRectangle); }
        else if (_rail.PaneOpen && _rail.Picture == 0)
        {
            var top0 = (float)(_rail.RestingTop - Top);
            if (top0 < Height && top0 + Height > 0)
            {
                using var pill = WindowTheme.Round(new RectangleF(.5f, top0 + .5f, Width - 1.5f, Height - 1.5f), 10 * scale);
                using var fill = new SolidBrush(Color.FromArgb(34, WindowTheme.Text)); g.FillPath(fill, pill);
            }
        }
        var chosen = _rail.Picture == 0 ? _selection : _rail.Picture - 1;
        // A tint that is too faint on this theme gives way to the text colour.
        var tint = EditorToolRail.Tint(Tool); if (WindowTheme.Contrast(tint, WindowTheme.Surface) < 3) tint = WindowTheme.Text;
        var colour = WindowTheme.Blend(WindowTheme.Blend(WindowTheme.Secondary, WindowTheme.Text, _hover * .7), WindowTheme.Text, chosen);
        var iconColour = WindowTheme.Blend(colour, tint, chosen);
        if (!Enabled) { colour = WindowTheme.Blend(colour, WindowTheme.Surface, .55); iconColour = colour; }
        var icon = (int)Math.Round(20 * scale); var labels = _rail.ShowsLabels;
        if (_rail.Wide)
        {
            var side = (int)Math.Round((Width >= 120 * scale ? 10 : 7) * scale); var at = new Rectangle(side, (Height - icon) / 2, icon, icon);
            if (!AppIcons.Draw(g, _glyph, at, iconColour))
                WindowTheme.DrawText(g, _glyph, _iconFont, Rectangle.Inflate(at, 4, 4), iconColour, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding, transparentSurface: true);
            var x = at.Right + (int)Math.Round(8 * scale);
            WindowTheme.DrawText(g, Text, _wideFont, new Rectangle(x, 0, Math.Max(1, Width - x - 2), Height), colour,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis, transparentSurface: true);
            if (Edited) { using var mark = new SolidBrush(Enabled ? tint : colour); var dotSize = 5 * scale; g.FillEllipse(mark, at.Right - dotSize / 2, at.Top - dotSize / 2, dotSize, dotSize); }
            if (Focused && ShowFocusCues) { using var ring = new Pen(WindowTheme.Accent, 1.5f * scale); g.DrawPath(ring, shape); }
            return;
        }
        var text = labels ? (int)Math.Ceiling(_labelFont.GetHeight(DeviceDpi)) + 1 : 0;
        var top = (Height - icon - (labels ? text + (int)(2 * scale) : 0)) / 2;
        var glyph = new Rectangle((Width - icon) / 2, top, icon, icon);
        if (!AppIcons.Draw(g, _glyph, glyph, iconColour))
            WindowTheme.DrawText(g, _glyph, _iconFont, Rectangle.Inflate(glyph, 4, 4), iconColour, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding, transparentSurface: true);
        if (labels) WindowTheme.DrawText(g, Text, _labelFont, new Rectangle(0, top + icon + (int)(2 * scale), Width, text), colour,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding, transparentSurface: true);
        if (Edited)
        {
            using var dot = new SolidBrush(Enabled ? WindowTheme.Accent : colour); var size = 5 * scale;
            g.FillEllipse(dot, glyph.Right - size / 2, glyph.Top - size / 2, size, size);
        }
        if (Focused && ShowFocusCues) { using var focus = new Pen(WindowTheme.Accent, 1.5f * scale); g.DrawPath(focus, shape); }
    }
    protected override AccessibleObject CreateAccessibilityInstance() => new RailAccessible(this);
    private sealed class RailAccessible(EditorRailButton owner) : ButtonBaseAccessibleObject(owner)
    {
        public override AccessibleStates State => base.State | AccessibleStates.Selectable | (owner.Selected ? AccessibleStates.Selected : 0);
    }
    protected override void Dispose(bool disposing) { if (disposing) { _motion.Dispose(); _labelFont.Dispose(); _wideFont.Dispose(); _iconFont.Dispose(); } base.Dispose(disposing); }
}
