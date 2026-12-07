using System.Globalization;
using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

// Compact timecode view over the existing precise numeric trim value.
internal sealed class ClipTimeInput : GlassPanel
{
    private readonly NumericUpDown _value;
    private readonly TextBox _text = new() { BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Center, Margin = Padding.Empty };
    private readonly bool _end;
    private bool _invalid;
    // The large form shows its name under the time, and the whole tile can be clicked.
    private readonly string? _caption;
    private readonly Font? _valueFont;
    internal bool Large => _caption is not null;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Fine { get; set; }
    // Two arrows move the time by one frame, and keep going while held.
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<int>? Step { get; set; }
    private System.Windows.Forms.Timer? _repeat;
    private int _stepping, _hoverStep;
    private bool CanStep => Step is not null && Width >= 150 * DeviceDpi / 96f;
    internal Rectangle StepBounds(int direction)
    { var size = (int)(30 * DeviceDpi / 96f); var right = Width - (int)(12 * DeviceDpi / 96f); return new(direction > 0 ? right - size : right - size * 2 - 2, (Height - size) / 2, size, size); }
    private int StepAt(Point at) => !CanStep ? 0 : StepBounds(-1).Contains(at) ? -1 : StepBounds(1).Contains(at) ? 1 : 0;
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); if (e.Button != MouseButtons.Left || StepAt(e.Location) is var direction && direction == 0) return;
        _stepping = direction; Invalidate(); if (_text.Focused) Commit(); Step!(direction);
        _repeat ??= new(); _repeat.Interval = 380; _repeat.Tick -= Repeat; _repeat.Tick += Repeat; _repeat.Start();
    }
    private void Repeat(object? sender, EventArgs e) { if (_stepping == 0 || !Capture) { EndStep(); return; } _repeat!.Interval = 45; Step?.Invoke(_stepping); }
    private void EndStep() { _repeat?.Stop(); if (_stepping == 0) return; _stepping = 0; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); EndStep(); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); var over = StepAt(e.Location); Cursor = over != 0 ? Cursors.Hand : Large ? Cursors.IBeam : Cursors.Default; if (over != _hoverStep) { _hoverStep = over; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hoverStep != 0) { _hoverStep = 0; Invalidate(); } }
    private string Show(double seconds) => Format(seconds, Fine ? 3 : 2);
    internal ClipTimeInput(NumericUpDown value, bool end, string? caption = null, string? name = null)
    {
        _caption = caption;
        if (caption is not null) { _valueFont = new(UiFonts.Family, 15f, FontStyle.Bold); _text.Font = _valueFont; _text.TextAlign = HorizontalAlignment.Left; Cursor = Cursors.IBeam; Click += (_, _) => { if (StepAt(PointToClient(MousePosition)) != 0) return; _text.Focus(); _text.SelectAll(); }; }
        _value = value; _end = end; Dock = DockStyle.Fill; MinimumSize=new Size(0,30); Height = 32; Margin = Padding.Empty;
        _text.BackColor=WindowTheme.Input;
        _text.AccessibleName = name ?? (end ? "Trim end timecode" : "Trim start timecode");
        _text.GotFocus += (_, _) => Invalidate(); _text.LostFocus += (_, _) => Invalidate();
        Controls.Add(_text); value.ValueChanged += ValueChanged;
        _text.Leave += (_, _) => Commit();
        _text.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { Commit(); e.Handled = e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Escape) { RefreshValue(); e.Handled = e.SuppressKeyPress = true; }
        };
        RefreshValue();
    }
    private void ValueChanged(object? sender, EventArgs e) { if (!_text.Focused) RefreshValue(); }
    private void RefreshValue()
    {
        _text.Text = Show((double)_value.Value);
        _invalid = false; Invalidate();
    }
    // Shows a time the hand is still choosing, before it becomes the value.
    internal void Follow(double seconds) { var text = Show(seconds); if (!_text.Focused && _text.Text != text) _text.Text = text; }
    internal static string Format(double seconds, int places = 2)
    {
        // Round first: 4.999 is 00:05, not 00:04 followed by a 1.
        var time = TimeSpan.FromSeconds(Math.Round(seconds, places));
        var text = time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{(int)time.TotalMinutes:00}:{time.Seconds:00}";
        return time.Milliseconds != 0 ? text + (time.Milliseconds / 1000d).ToString(places > 2 ? ".###" : ".##", CultureInfo.InvariantCulture) : text;
    }
    internal static bool TrySeconds(string text, out decimal seconds)
    {
        seconds = 0; var parts = text.Trim().Split(':');
        if (parts.Length is < 1 or > 3) return false;
        for (var i=0; i<parts.Length; i++)
        {
            if (!decimal.TryParse(parts[i], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var part) || part < 0 ||
                i < parts.Length-1 && part != decimal.Truncate(part) || i > 0 && part >= 60) return false;
            seconds = seconds * 60 + part;
            if (seconds > 86400) return false;
        }
        return true;
    }
    private void Commit()
    {
        // Leaving a field that was not changed must not round the exact time behind it.
        if (_text.Text == Show((double)_value.Value)) { RefreshValue(); return; }
        if (!TrySeconds(_text.Text, out var value) || value < _value.Minimum || value > _value.Maximum)
        { _invalid = true; _text.AccessibleDescription = "Use minutes:seconds within this clip."; Invalidate(); return; }
        _value.Value = value; _text.AccessibleDescription = ""; RefreshValue();
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_text is not null && _valueFont is not null)
        { var stack = _valueFont.Height + Font.Height + 2; var left = (int)(14 * DeviceDpi / 96f); _text.SetBounds(left, Math.Max(2, (Height - stack) / 2), Math.Max(1, (CanStep ? StepBounds(-1).Left : Width) - left - 8), _text.PreferredHeight); }
        else if (_text is not null) _text.SetBounds(28, Math.Max(2,(Height-_text.PreferredHeight)/2), Math.Max(1,Width-38), _text.PreferredHeight);
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        WindowTheme.PaintCanvas(e.Graphics,this,Parent?.BackColor??WindowTheme.Surface);
        using var path = WindowTheme.Round(new Rectangle(1, 1, Math.Max(1,Width-3), Math.Max(1,Height-3)), Large ? 13 * DeviceDpi / 96f : 8);
        using var fill = new SolidBrush(WindowTheme.Input); e.Graphics.FillPath(fill,path);
        using var border = new Pen(_invalid ? Color.IndianRed : Large ? _text.Focused ? EditorTrackColors.OnSurface(Tint) : WindowTheme.Input : WindowTheme.BorderHover, Large ? 2 : 1); e.Graphics.DrawPath(border,path);
        if (_caption is not null) { PaneValueTile.Paint(e.Graphics, ClientRectangle, null, _valueFont!, _caption, Font, 14, DeviceDpi / 96f); if (CanStep) PaintSteps(e.Graphics); return; }
        WindowTheme.DrawText(e.Graphics, _end ? "]" : "[", Font, new(9,0,17,Height), WindowTheme.Secondary, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
    }
    private void PaintSteps(Graphics graphics)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias; var scale = DeviceDpi / 96f;
        foreach (var direction in new[] { -1, 1 })
        {
            var box = StepBounds(direction); var strength = _stepping == direction ? .9 : _hoverStep == direction ? .6 : .3;
            using (var face = new SolidBrush(WindowTheme.Blend(WindowTheme.Input, WindowTheme.BorderHover, strength))) graphics.FillEllipse(face, box);
            using var pen = new Pen(Enabled ? WindowTheme.Text : WindowTheme.Muted, 1.8f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            float x = box.Left + box.Width / 2f, y = box.Top + box.Height / 2f, reach = 2.6f * scale * direction, rise = 4.6f * scale;
            graphics.DrawLines(pen, [new PointF(x - reach, y - rise), new PointF(x + reach, y), new PointF(x - reach, y + rise)]);
        }
    }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color Tint { get; set; } = WindowTheme.Accent;
    protected override void Dispose(bool disposing) { if (disposing) { _value.ValueChanged -= ValueChanged; _valueFont?.Dispose(); _repeat?.Dispose(); } base.Dispose(disposing); }
}
