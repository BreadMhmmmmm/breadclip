namespace InstantReplay.Tray;

// One setting: what it is on the left, its control on the right. The control
// moves below the text when a column is too narrow for both.
internal sealed class SettingRow : GlassPanel
{
    private readonly Control? _input;
    private readonly int _inputWidth;
    private readonly bool _below;
    private string _description;
    private Font _titleFont = UiScale.Font(10f, FontStyle.Bold, minPt: 7.75f), _textFont = UiScale.Font(9f, minPt: 7.25f);
    private bool _arranging;
    private Rectangle _titleArea, _textArea;

    // inputWidth 0 uses the control's own width; -1 fills the row.
    internal SettingRow(string title, string description = "", Control? input = null, int inputWidth = 0, bool below = false)
    {
        Text = AccessibleName = title; _description = AccessibleDescription = description; _input = input; _inputWidth = inputWidth; _below = below;
        AccessibleRole = AccessibleRole.Grouping; Margin = Padding.Empty; TabStop = false;
        if (input is null) return;
        input.Dock = DockStyle.None; input.Anchor = AnchorStyles.Top | AnchorStyles.Left; input.Margin = Padding.Empty;
        if (string.IsNullOrEmpty(input.AccessibleName) && (input is ColourButton || input is not (Button or FlowLayoutPanel))) input.AccessibleName = title;
        if (input is CheckBox) { input.AccessibleDescription = description; Cursor = Cursors.Hand; }
        Controls.Add(input);
        foreach (var child in input is FlowLayoutPanel ? input.Controls.Cast<Control>().ToArray() : [input])
        {
            child.TextChanged += (_, _) => { if (child is Button) Remeasure(); };
            if (input is FlowLayoutPanel) child.VisibleChanged += (_, _) => Remeasure();
        }
    }
    internal Control? Input => _input;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string Description
    {
        get => _description;
        set
        {
            if (_description == value) return;
            _description = value; AccessibleDescription = value; if (_input is CheckBox) _input.AccessibleDescription = value;
            Remeasure(); Invalidate();
        }
    }
    internal void Remeasure()
    {
        if (_arranging || IsDisposed) return;
        for (var parent = Parent; parent is not null; parent = parent.Parent)
            if (parent is FormSection section) { section.Remeasure(); PerformLayout(); return; } // the input can change width while the row keeps its size
    }
    internal void ApplyUiScale(Font body)
    {
        _titleFont = UiScale.Font(10f, FontStyle.Bold, minPt: 7.75f); _textFont = UiScale.Font(9f, minPt: 7.25f);
        if (_input is NavigationSidebar or FlowLayoutPanel or TableLayoutPanel)
            foreach (Control child in _input.Controls) child.Font = body;
        else if (_input is ThemePresetPicker themes) themes.ApplyUiScale();
        else if (_input is not null) _input.Font = body;
        Invalidate();
    }
    private Size InputSize(int width)
    {
        if (_input is null) return Size.Empty;
        if (_input is CheckBox) return new(UiScale.Px(44, 36), UiScale.Px(26, 24));
        var wanted = _inputWidth < 0 ? width : _inputWidth > 0 ? Math.Min(width, UiScale.Px(_inputWidth, _inputWidth * 3 / 4)) : 0;
        if (_input is NavigationSidebar) return new(wanted, UiScale.Px(38, 30));
        var preferred = _input.GetPreferredSize(new(wanted > 0 ? wanted : width, 0));
        var height = _input is ComboBox or TextBoxBase ? Math.Max(_input.Height, preferred.Height) : preferred.Height;
        return new(wanted > 0 ? wanted : Math.Min(width, preferred.Width), height);
    }
    private int Arrange(int width, bool commit)
    {
        var pad = UiScale.Px(11, 7); var gap = UiScale.Px(16, 10);
        var title = TextRenderer.MeasureText(Text, _titleFont, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        var natural = _description.Length == 0 ? 0 : TextRenderer.MeasureText(_description, _textFont, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
        var input = InputSize(width);
        var below = _input is not null && (_below || width - input.Width - gap < Math.Max(title.Width, Math.Min(natural, UiScale.Px(170, 120))));
        var textWidth = Math.Max(40, _input is null || below ? width : width - input.Width - gap);
        var titleHeight = TextRenderer.MeasureText(Text, _titleFont, new(textWidth, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
        var descriptionHeight = _description.Length == 0 ? 0 : TextRenderer.MeasureText(_description, _textFont, new(textWidth, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 2;
        var text = titleHeight + descriptionHeight;
        var content = below ? text + UiScale.Px(8, 6) + input.Height : Math.Max(text, input.Height);
        if (commit)
        {
            var top = pad + (below ? 0 : (content - text) / 2);
            _titleArea = new(0, top, textWidth, titleHeight); _textArea = new(0, top + titleHeight + 2, textWidth, descriptionHeight);
            if (_input is not null)
                _input.SetBounds(below ? 0 : width - input.Width, below ? pad + text + UiScale.Px(8, 6) : pad + (content - input.Height) / 2, input.Width, input.Height);
        }
        return content + pad * 2;
    }
    public override Size GetPreferredSize(Size proposedSize) => new(proposedSize.Width, Arrange(Math.Max(80, proposedSize.Width), commit: false));
    protected override void OnLayout(LayoutEventArgs e)
    {
        if (_arranging || _titleFont is null) return;
        _arranging = true;
        try { Arrange(Math.Max(80, Width), commit: true); } finally { _arranging = false; }
        base.OnLayout(e);
    }
    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (_input is CheckBox { Enabled: true } box) { box.Focus(); box.Checked = !box.Checked; }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Top > (Parent?.Controls.OfType<SettingRow>().Min(row => row.Top) ?? 0))
        { using var line = new Pen(WindowTheme.Border); e.Graphics.DrawLine(line, 0, 0, Width, 0); }
        const TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
        WindowTheme.DrawText(e.Graphics, Text, _titleFont, _titleArea, WindowTheme.Text, flags);
        if (_description.Length > 0) WindowTheme.DrawText(e.Graphics, _description, _textFont, _textArea, WindowTheme.Secondary, flags);
    }
}

// Segmented buttons over an existing combo box, which keeps the value and its rules.
internal sealed class ComboSegments
{
    private readonly ComboBox _source;
    private readonly Func<object, string> _label;
    private object[] _items = [];
    internal NavigationSidebar Bar { get; }
    internal ComboSegments(string name, string title, ComboBox source, Func<object, string> label)
    {
        _source = source; _label = label;
        Bar = new(horizontal: true) { Name = name, AccessibleName = title, AccessibleRole = AccessibleRole.Grouping, Segmented = true, Height = 38 };
        source.SelectedIndexChanged += (_, _) => Refresh();
        source.EnabledChanged += (_, _) => Refresh();
        Refresh();
    }
    internal int Count => _items.Length;
    internal void Refresh()
    {
        if (Bar.IsDisposed) return;
        var items = _source.Items.Cast<object>().ToArray();
        if (!items.SequenceEqual(_items))
        {
            _items = items; Bar.SuspendLayout();
            foreach (var old in Bar.Controls.OfType<RoundedButton>().ToArray()) { Bar.Controls.Remove(old); old.Dispose(); }
            foreach (var item in items)
            {
                var button = new RoundedButton(_label(item)) { Name = Bar.Name + _label(item).Replace(" ", ""), NavigationStyle = true, StableDisabledAppearance = true, AutoSize = false, MinimumSize = Size.Empty, Font = UiScale.Font(10f, minPt: 7.75f), AccessibleName = $"{Bar.AccessibleName} {_label(item)}", AccessibleRole = AccessibleRole.RadioButton };
                // The highlight answers the press. Applying the choice can take longer, and then has the last word.
                button.Click += (_, _) => { if (!_source.Enabled || Equals(_source.SelectedItem, item)) return; Bar.Select(button); _source.SelectedItem = item; Refresh(); };
                Bar.Controls.Add(button);
            }
            Bar.ResumeLayout(true);
        }
        var index = Array.IndexOf(_items, _source.SelectedItem); var buttons = Bar.Controls.OfType<RoundedButton>().ToArray();
        for (var i = 0; i < buttons.Length; i++)
        {
            buttons[i].Enabled = _source.Enabled; buttons[i].Emphasized = i == index; buttons[i].AccessibleDescription = i == index ? "Selected" : "";
        }
        if (index >= 0 && index < buttons.Length) Bar.Select(buttons[index]); else Bar.ClearSelection();
    }
}

// Cards in one to three columns. Each width has a fixed arrangement, so a card
// never changes column because another card grew.
internal sealed class SettingsBoard : GlassPanel
{
    private readonly FormSection[] _cards;
    private readonly int[][] _two, _three;
    private bool _arranging;
    private int _columns;
    internal int Columns => _columns;
    internal IReadOnlyList<FormSection> Cards => _cards;
    internal SettingsBoard(FormSection[] cards, int[][] two, int[][] three)
    { Name = "SettingsBoard"; Margin = Padding.Empty; _cards = cards; _two = two; _three = three; Controls.AddRange(cards); }
    internal void ApplyUiScale() { foreach (var card in _cards) card.ApplyUiScale(); PerformLayout(); }
    private int Arrange(int width, bool commit)
    {
        var gap = UiScale.Px(14, 10); var column = UiScale.Px(400, 330);
        var columns = width >= column * 3 + gap * 2 ? _three : width >= column * 2 + gap ? _two : [Enumerable.Range(0, _cards.Length).ToArray()];
        var cardWidth = (width - gap * (columns.Length - 1)) / columns.Length; var tallest = 0;
        if (commit && _columns != columns.Length)
        {
            _columns = columns.Length; var order = 0;
            foreach (var index in columns.SelectMany(list => list)) _cards[index].TabIndex = order++;
        }
        for (var c = 0; c < columns.Length; c++)
        {
            var y = 0;
            foreach (var index in columns[c])
            {
                var height = _cards[index].GetPreferredSize(new(cardWidth, 0)).Height;
                if (commit) _cards[index].SetBounds(c * (cardWidth + gap), y, cardWidth, height);
                y += height + gap;
            }
            tallest = Math.Max(tallest, y - gap);
        }
        return tallest;
    }
    public override Size GetPreferredSize(Size proposedSize) => new(proposedSize.Width, Arrange(Math.Max(240, proposedSize.Width), commit: false));
    protected override void OnPaintBackground(PaintEventArgs e) => WindowTheme.PaintCanvas(e.Graphics, this, WindowTheme.Background);
    protected override void OnLayout(LayoutEventArgs e)
    {
        if (_arranging || _cards is null) return;
        _arranging = true;
        try { Height = Arrange(Math.Max(240, Width), commit: true); } finally { _arranging = false; }
        base.OnLayout(e);
    }
}

// The native text box with the same frame as the app's other inputs.
internal sealed class FramedTextBox : GlassPanel
{
    private readonly TextBox _box;
    internal FramedTextBox(TextBox box)
    {
        _box = box; box.BorderStyle = BorderStyle.None; box.Dock = DockStyle.None; box.BackColor = WindowTheme.Input; box.ForeColor = WindowTheme.Text;
        AccessibleName = box.AccessibleName; Cursor = Cursors.IBeam; Controls.Add(box);
        box.GotFocus += (_, _) => Invalidate(); box.LostFocus += (_, _) => Invalidate(); Click += (_, _) => box.Focus();
    }
    public override Size GetPreferredSize(Size proposedSize) => new(proposedSize.Width, Math.Max(UiScale.Px(38, 30), _box.PreferredHeight + 10));
    protected override void OnLayout(LayoutEventArgs e)
    { base.OnLayout(e); if (_box is { Multiline: true }) _box.SetBounds(12, 10, Math.Max(1, Width - 24), Math.Max(1, Height - 20)); else if (_box is not null) _box.SetBounds(10, Math.Max(1, (Height - _box.PreferredHeight) / 2), Math.Max(1, Width - 20), _box.PreferredHeight); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); if (_box is not null) { _box.Font = Font; PerformLayout(); } }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); if (_box.BackColor != WindowTheme.Input) { _box.BackColor = WindowTheme.Input; _box.ForeColor = WindowTheme.Text; }
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var shape = WindowTheme.Round(new RectangleF(.5f, .5f, Width - 2, Height - 2), 7);
        using var fill = new SolidBrush(WindowTheme.Input); using var edge = new Pen(_box.Focused ? WindowTheme.Accent : WindowTheme.InputBorder);
        e.Graphics.FillPath(fill, shape); e.Graphics.DrawPath(edge, shape);
    }
}
