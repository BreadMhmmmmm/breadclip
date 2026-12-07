using System.Drawing.Drawing2D;
using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

// Text on the video and areas that are hidden.
internal sealed partial class PreviewEditor
{
    private const string FirstWords = "Your text";
    private TextSection[] _texts = [];
    private BlurSection[] _blurs = [];
    private int _selectedText = -1, _selectedBlur = -1;
    // What the next text or blur looks like: the same as the last one that was changed.
    private TextSection _nextText = new(0, 1, FirstWords);
    private BlurLook _nextBlur;
    private static Color TextTint => EditorToolRail.Tint(EditorTool.Text);
    private static Color BlurTint => EditorToolRail.Tint(EditorTool.Blur);
    private readonly NumericUpDown _textIn = Seconds("Text start"), _textOut = Seconds("Text end"), _blurIn = Seconds("Blur start"), _blurOut = Seconds("Blur end");
    private readonly TextBox _textWords = new() { Name = "TextWords", AccessibleName = "Text on the video", Multiline = true, AcceptsReturn = true, MaxLength = TextSection.LongestText, ScrollBars = ScrollBars.None };
    private readonly ModernSlider _textSize = new() { Name = "TextSize", Minimum = (int)(TextSection.SmallestSize * 1000), Maximum = (int)(TextSection.LargestSize * 1000), Value = 80, Width = 170, AutoSize = false, Height = 28, AccessibleName = "Text size" };
    private readonly ModernCheckBox _textFade = new() { Name = "TextFade", Checked = true };
    private readonly ColourChoices _textColour = new([("White", 0xFFFFFF), ("Yellow", 0xFFD60A), ("Red", 0xFF453A), ("Green", 0x32D74B), ("Blue", 0x0A84FF), ("Pink", 0xFF6FB5)]) { Name = "TextColour", AccessibleName = "Text colour", Width = 340, Height = 46, Margin = new(0, 3, 0, 6) };
    private readonly RoundedButton _removeText = new("Delete text") { Name = "RemoveText" }, _removeBlur = new("Delete blur") { Name = "RemoveBlur" }, _blurWhole = new("Hide for the whole clip") { Name = "BlurWholeClip" };
    private readonly EditorActionButton _addText = new("Add text", "", TextTint) { Name = "AddText", Detail = "3 s at the playhead", Margin = new(3, 3, 3, 6) }, _addBlur = new("Add a blur", "", BlurTint) { Name = "AddBlur", Detail = "Or drag a box on the video", Margin = new(3, 3, 3, 6) };
    private readonly Label _textHint = Copy(""), _blurHint = Copy("");
    private RoundedButton[] _textLooks = [], _blurLooks = [];
    private NavigationSidebar _textLookBar = null!, _blurLookBar = null!; // Set by BuildCreatorTools.

    private void BuildTextControls()
    {
        _tools.Controls.Add(Heading("Text")); _tools.Controls.Add(_textHint);
        var words = new FramedTextBox(_textWords) { Width = 340, Height = 84, MinimumSize = new(0, 84), Font = new(UiFonts.Family, 12), Margin = new(0, 3, 0, 6) }; _tools.Controls.Add(words);
        _textLooks = new[] { "Clean", "Outline", "Label", "Highlight" }.Select(name => new RoundedButton(name) { StackedIcon = true, AccessibleName = name + " text style" }).ToArray();
        for (var i = 0; i < _textLooks.Length; i++) { var look = (TextLook)i; _textLooks[i].IconPainter = (graphics, box, colour) => PaintLook(graphics, box, colour, look); }
        _textLookBar = StudioChoices("TextLookChoices", _textLooks, TextTint, index => { if (_syncingMotionFields) return; if (SelectedBlock(5) < 0) AddText((TextLook)index); else EditText(text => text with { Look = (TextLook)index }); }); _textLookBar.Height = 92;
        _tools.Controls.Add(_textLookBar); _tools.Controls.Add(_textColour);
        _textSize.AccentTint = _textFade.AccentTint = TextTint; _textSize.FaderValue = value => $"{value / 10d:0.#}%"; var size = SliderRow("Size", _textSize); _tools.Controls.Add(size);
        var times = Tiles(BlockTime(5, _textIn, false, "From", "Text start"), BlockTime(5, _textOut, true, "To", "Text end")); _tools.Controls.Add(times);
        var fade = ToggleRow("Fade in and out", _textFade); _tools.Controls.Add(fade); _blockControls[5].AddRange([words, _textColour, size, times, fade]);
        foreach (var row in BlockActions(5, _removeText, "Delete text")) _tools.Controls.Add(row);
        _tools.Controls.Add(_addText);
        _textWords.TextChanged += (_, _) => { if (!_syncingMotionFields) EditText(text => text with { Text = Typed(_textWords.Text) }); };
        // The typing line on the video follows the one in the box.
        _textWords.KeyUp += (_, _) => _onVideo?.Refresh(); _textWords.MouseUp += (_, _) => _onVideo?.Refresh(); _textWords.GotFocus += (_, _) => _onVideo?.Refresh(); _textWords.LostFocus += (_, _) => { FlushHistory(); _onVideo?.Refresh(); };
        _textWords.KeyDown += (_, args) => { if (args.KeyCode == Keys.Escape) { Timeline.Focus(); args.Handled = args.SuppressKeyPress = true; } };
        _textColour.Chosen += colour => EditText(text => text with { Colour = colour });
        _textSize.ValueChanged += (_, _) => { if (!_syncingMotionFields) EditText(text => text with { Size = _textSize.Value / 1000d }); };
        _textFade.CheckedChanged += (_, _) => { if (!_syncingMotionFields) EditText(text => text with { Fade = _textFade.Checked }); };
        _removeText.Click += (_, _) => RemoveOverlay(5); _addText.Click += (_, _) => AddText(_nextText.Look);
    }
    private void BuildBlurControls()
    {
        _tools.Controls.Add(Heading("Blur")); _tools.Controls.Add(_blurHint);
        _blurLooks = new[] { "Blur", "Pixels", "Solid" }.Select(name => new RoundedButton(name) { AccessibleName = name + " cover" }).ToArray();
        _blurLookBar = StudioChoices("BlurLookChoices", _blurLooks, BlurTint, index =>
        {
            if (_syncingMotionFields) return; _nextBlur = (BlurLook)index;
            if (SelectedBlock(6) is >= 0 and var at) { FlushHistory(); SetOverlays(_texts, Replace(_blurs, at, _blurs[at] with { Look = _nextBlur })); FlushHistory(); } else SyncSelectedMotionFields();
        }); _blurLookBar.Height = 54; _tools.Controls.Add(_blurLookBar);
        var times = Tiles(BlockTime(6, _blurIn, false, "From", "Blur start"), BlockTime(6, _blurOut, true, "To", "Blur end")); _tools.Controls.Add(times); var whole = Wide(_blurWhole); _tools.Controls.Add(whole);
        _blockControls[6].AddRange([times, whole]);
        foreach (var row in BlockActions(6, _removeBlur, "Delete blur")) _tools.Controls.Add(row);
        _tools.Controls.Add(_addBlur);
        _blurWhole.Click += (_, _) => { if (SelectedBlock(6) is >= 0 and var at) ChangeOverlay(6, at, new(0, _preview.Duration.TotalSeconds, ""), false); };
        _removeBlur.Click += (_, _) => RemoveOverlay(6);
        _addBlur.Click += (_, _) =>
        {
            if (!CanEditCreator()) return; _preview.Pause(); var crop = _preview.Crop; double wide = crop.Right - crop.Left, high = crop.Bottom - crop.Top;
            ((IOnVideoEdits)this).ChangeBlur(-1, new(crop.Left + wide * .36, crop.Top + high * .42, crop.Left + wide * .64, crop.Top + high * .58));
        };
    }
    private static void PaintLook(Graphics graphics, Rectangle box, Color colour, TextLook look)
    {
        var state = graphics.Save(); graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var family = new FontFamily(look == TextLook.Outline ? "Segoe UI Black" : "Segoe UI"); using var shape = new GraphicsPath(); using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        shape.AddString("Aa", family, (int)(look == TextLook.Outline ? FontStyle.Regular : FontStyle.Bold), box.Height * .56f, box, format);
        var bounds = shape.GetBounds(); using (var centre = new Matrix()) { centre.Translate(box.X + box.Width / 2f - bounds.X - bounds.Width / 2, box.Y + box.Height / 2f - bounds.Y - bounds.Height / 2); shape.Transform(centre); }
        var ink = colour;
        if (look is TextLook.Label or TextLook.Highlight)
        {
            using var plate = WindowTheme.Round(new RectangleF(box.X, box.Y + box.Height * .14f, box.Width, box.Height * .72f), box.Height * .16f);
            using var fill = new SolidBrush(look == TextLook.Label ? Color.FromArgb(255, 12, 13, 16) : TextTint); graphics.FillPath(fill, plate); ink = look == TextLook.Label ? Color.White : Color.FromArgb(16, 17, 20);
        }
        else if (look == TextLook.Outline) { using var edge = new Pen(Color.Black, box.Height * .13f) { LineJoin = LineJoin.Round }; graphics.DrawPath(edge, shape); ink = Color.White; }
        using (var fill = new SolidBrush(ink)) graphics.FillPath(fill, shape);
        graphics.Restore(state);
    }

    private static T[] Replace<T>(T[] values, int index, T value) { var copy = values.ToArray(); copy[index] = value; return copy; }
    private static string Typed(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');
    // The chosen text and blur stay chosen when the order changes.
    private bool SetOverlays(TextSection[] texts, BlurSection[] blurs)
    {
        if (!CanEditCreator()) return false;
        try
        {
            (CurrentEdit with { Texts = texts, Blurs = blurs }).Validate(_preview.Duration, _preview.SourceSize.Width, _preview.SourceSize.Height);
            var text = _selectedText >= 0 && _selectedText < texts.Length ? texts[_selectedText] : null; var blur = _selectedBlur >= 0 && _selectedBlur < blurs.Length ? blurs[_selectedBlur] : null;
            _texts = texts.OrderBy(r => r.Start).ToArray(); _blurs = blurs.OrderBy(r => r.Start).ToArray();
            _selectedText = text is null ? -1 : Array.FindIndex(_texts, value => ReferenceEquals(value, text)); _selectedBlur = blur is null ? -1 : Array.FindIndex(_blurs, value => ReferenceEquals(value, blur));
            ShowOverlays(); if (_selectedText >= 0) Timeline.SelectMotion(5, _selectedText, quiet: true); else if (_selectedBlur >= 0) Timeline.SelectMotion(6, _selectedBlur, quiet: true);
            SyncSelectedMotionFields(); SyncGuidedTools(); RecordEdit(); _status.Text = ""; return true;
        }
        catch (ArgumentException error) { ShowOverlays(); _status.Text = error.Message; return false; }
    }
    private void ShowOverlays()
    {
        _preview.SetOverlays(_texts, _blurs);
        Timeline.SetOverlays(_texts.Select(r => new TimelineEffect(r.Start, r.End, string.IsNullOrWhiteSpace(r.Text) ? "Empty text" : r.Text.Replace('\n', ' '))).ToArray(),
            _blurs.Select(r => new TimelineEffect(r.Start, r.End, r.Look.ToString())).ToArray());
        _onVideo?.Refresh();
    }
    private void EditText(Func<TextSection, TextSection> change)
    {
        var at = SelectedBlock(5); if (at < 0) return;
        var text = change(_texts[at]); if (text != _texts[at] && SetOverlays(Replace(_texts, at, text), _blurs)) _nextText = text;
    }
    private void AddText(TextLook look)
    {
        if (!CanEditCreator()) return;
        _preview.Pause(); var duration = _preview.Duration.TotalSeconds; var length = Math.Min(3, duration); var start = Math.Clamp(_preview.Position.TotalSeconds, 0, duration - length);
        _nextText = _nextText with { Look = look }; ChooseNew(5, start, start + length); _ = TypeNewTextAsync();
    }
    private async Task TypeNewTextAsync()
    {
        if (SelectedBlock(5) < 0) return; await ShowToolAsync(EditorTool.Text);
        if (!IsDisposed && SelectedBlock(5) >= 0 && _tool == EditorTool.Text) { _textWords.Focus(); _textWords.SelectAll(); _onVideo?.Refresh(); }
    }
    // Add one and choose it. New words step down when others are already in their place.
    private void ChooseNew(int lane, double start, double end, VideoCrop? area = null)
    {
        ShowTrack(lane); FlushHistory(); var (text, blur) = (_selectedText, _selectedBlur); _selectedZoom = _selectedFilter = _selectedSound = -1; _speedList.ClearSelected();
        bool done;
        if (lane == 5)
        {
            var y = .5; while (y < .9 && _texts.Any(other => other.Start < end && other.End > start && Math.Abs(other.X - .5) < .05 && Math.Abs(other.Y - y) < .06)) y += .12;
            _selectedText = _texts.Length; _selectedBlur = -1; done = SetOverlays([.. _texts, _nextText with { Start = start, End = end, Text = FirstWords, X = .5, Y = Math.Min(y, .95) }], _blurs);
        }
        else { _selectedBlur = _blurs.Length; _selectedText = -1; done = SetOverlays(_texts, [.. _blurs, new(start, end, area ?? new(.36, .42, .64, .58), _nextBlur)]); }
        if (!done) (_selectedText, _selectedBlur) = (text, blur);
        FlushHistory();
    }
    private void ChangeOverlay(int lane, int index, TimelineEffect? range, bool keepOpen)
    {
        if (index < 0) { if (range is not null) { ChooseNew(lane, range.Start, range.End); if (lane == 5) _ = TypeNewTextAsync(); } return; }
        if (index >= Blocks(lane).Length) return; if (!keepOpen) FlushHistory();
        if (range is null) { if (lane == 5) { _selectedText = -1; SetOverlays(_texts.Where((_, i) => i != index).ToArray(), _blurs); } else { _selectedBlur = -1; SetOverlays(_texts, _blurs.Where((_, i) => i != index).ToArray()); } }
        else if (lane == 5) { _selectedText = index; SetOverlays(Replace(_texts, index, _texts[index] with { Start = range.Start, End = range.End }), _blurs); }
        else { _selectedBlur = index; SetOverlays(_texts, Replace(_blurs, index, _blurs[index] with { Start = range.Start, End = range.End })); }
        if (!keepOpen) FlushHistory();
    }
    private void RemoveOverlay(int lane) { var at = SelectedBlock(lane); if (at >= 0) { Timeline.SelectMotion(lane, at, quiet: true); DeleteSelection(); } }
    // A copy keeps its time and stands a little aside, ready to be moved.
    private void DuplicateOverlay(int lane, int index)
    {
        FlushHistory();
        if (lane == 5) { var text = _texts[index]; _selectedText = _texts.Length; if (!SetOverlays([.. _texts, text with { X = Math.Min(1, text.X + .04), Y = text.Y > .85 ? text.Y - .12 : text.Y + .12 }], _blurs)) _selectedText = index; }
        else
        {
            var area = _blurs[index].Area; double x = area.Right + .04 <= 1 ? .04 : -Math.Min(.04, area.Left), y = area.Bottom + .04 <= 1 ? .04 : -Math.Min(.04, area.Top);
            _selectedBlur = _blurs.Length; if (!SetOverlays(_texts, [.. _blurs, _blurs[index] with { Area = new(area.Left + x, area.Top + y, area.Right + x, area.Bottom + y) }])) _selectedBlur = index;
        }
        FlushHistory();
    }
    // Called while the fields follow the selection, so nothing here makes an edit.
    private void SyncOverlayFields()
    {
        var at = SelectedBlock(5); var hidden = SelectedBlock(6); _addText.Quiet = at >= 0; _addBlur.Quiet = hidden >= 0;
        _addText.Text = at >= 0 ? "Add more text" : "Add text"; _addBlur.Text = hidden >= 0 ? "Add another blur" : "Add a blur";
        if (at >= 0)
        {
            var text = _texts[at]; if (Typed(_textWords.Text) != text.Text) _textWords.Text = text.Text.Replace("\n", "\r\n");
            _textColour.Value = text.Colour; _textSize.Value = (int)Math.Round(text.Size * 1000); _textFade.Checked = text.Fade; _textIn.Value = (decimal)text.Start; _textOut.Value = (decimal)text.End;
            _textHint.Text = $"Shown for {Span(text.End - text.Start)}. Drag it on the video to place it."; Mark(_textLookBar, _textLooks, (int)text.Look);
        }
        else { _textHint.Text = "Choose a style to add text here."; Mark(_textLookBar, _textLooks, -1); }
        if (hidden >= 0)
        {
            var blur = _blurs[hidden]; _blurIn.Value = (decimal)blur.Start; _blurOut.Value = (decimal)blur.End; var whole = blur.Start <= .0005 && blur.End >= _preview.Duration.TotalSeconds - .0005;
            _blurWhole.Enabled = !whole; _blurHint.Text = whole ? "Hidden for the whole clip. The box does not follow movement." : $"Hidden for {Span(blur.End - blur.Start)}. The box does not follow movement."; _nextBlur = blur.Look;
        }
        else _blurHint.Text = "Drag a box on the video over a name, chat or email.";
        Mark(_blurLookBar, _blurLooks, (int)_nextBlur);
    }
    private static void Mark(NavigationSidebar? bar, RoundedButton[] buttons, int index)
    { if (bar is null) return; for (var i = 0; i < buttons.Length; i++) buttons[i].Emphasized = i == index; if (index >= 0) bar.Select(buttons[index]); else bar.ClearSelection(); }

    IReadOnlyList<TextSection> IOnVideoEdits.Texts => _texts;
    IReadOnlyList<BlurSection> IOnVideoEdits.Blurs => _blurs;
    int IOnVideoEdits.SelectedText => SelectedBlock(5);
    int IOnVideoEdits.SelectedBlur => SelectedBlock(6);
    BlurLook IOnVideoEdits.NextBlur => _nextBlur;
    int IOnVideoEdits.TextCaret => _textWords.Focused && _textWords.SelectionLength == 0 ? Typed(_textWords.Text[..Math.Min(_textWords.SelectionStart, _textWords.TextLength)]).Length : -1;
    void IOnVideoEdits.ChooseOverlay(EditorTool tool, int index)
    {
        if (index < 0) { Timeline.ClearMotionSelection(); _selectedText = _selectedBlur = -1; if (_textWords.Focused) Timeline.Focus(); SyncSelectedMotionFields(); return; }
        Timeline.SelectMotion(tool == EditorTool.Text ? 5 : 6, index);
    }
    void IOnVideoEdits.ChangeText(int index, TextSection text) { if (index < 0 || index >= _texts.Length) return; _selectedText = index; if (SetOverlays(Replace(_texts, index, text), _blurs)) _nextText = text; }
    void IOnVideoEdits.ChangeBlur(int index, VideoCrop area)
    {
        // A name is usually on screen all the time, so a new box hides it all the time.
        if (index < 0) ChooseNew(6, 0, _preview.Duration.TotalSeconds, area);
        else if (index < _blurs.Length) { _selectedBlur = index; SetOverlays(_texts, Replace(_blurs, index, _blurs[index] with { Area = area })); }
    }
    void IOnVideoEdits.TypeText() { _textWords.Focus(); _textWords.SelectAll(); _onVideo?.Refresh(); }
}
