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
    internal ClipTimeInput(NumericUpDown value, bool end, string? caption = null, string? name = null)
    {
        _caption = caption;
        if (caption is not null) { _valueFont = new(UiFonts.Family, 15f, FontStyle.Bold); _text.Font = _valueFont; _text.TextAlign = HorizontalAlignment.Left; Cursor = Cursors.IBeam; Click += (_, _) => { _text.Focus(); _text.SelectAll(); }; }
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
        _text.Text = Format((double)_value.Value);
        _invalid = false; Invalidate();
    }
    // Shows a time the hand is still choosing, before it becomes the value.
    internal void Follow(double seconds) { var text = Format(seconds); if (!_text.Focused && _text.Text != text) _text.Text = text; }
    internal static string Format(double seconds)
    {
        // Round first: 4.999 is 00:05, not 00:04 followed by a 1.
        var time = TimeSpan.FromSeconds(Math.Round(seconds, 2));
        var text = time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{(int)time.TotalMinutes:00}:{time.Seconds:00}";
        return time.Milliseconds != 0 ? text + (time.Milliseconds / 1000d).ToString(".##", CultureInfo.InvariantCulture) : text;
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
        if (!TrySeconds(_text.Text, out var value) || value < _value.Minimum || value > _value.Maximum)
        { _invalid = true; _text.AccessibleDescription = "Use minutes:seconds within this clip."; Invalidate(); return; }
        _value.Value = value; _text.AccessibleDescription = ""; RefreshValue();
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_text is not null && _valueFont is not null)
        { var stack = _valueFont.Height + Font.Height + 2; var left = (int)(14 * DeviceDpi / 96f); _text.SetBounds(left, Math.Max(2, (Height - stack) / 2), Math.Max(1, Width - left - 8), _text.PreferredHeight); }
        else if (_text is not null) _text.SetBounds(28, Math.Max(2,(Height-_text.PreferredHeight)/2), Math.Max(1,Width-38), _text.PreferredHeight);
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        WindowTheme.PaintCanvas(e.Graphics,this,Parent?.BackColor??WindowTheme.Surface);
        using var path = WindowTheme.Round(new Rectangle(1, 1, Math.Max(1,Width-3), Math.Max(1,Height-3)), Large ? 13 * DeviceDpi / 96f : 8);
        using var fill = new SolidBrush(WindowTheme.Input); e.Graphics.FillPath(fill,path);
        using var border = new Pen(_invalid ? Color.IndianRed : Large ? _text.Focused ? EditorTrackColors.OnSurface(Tint) : WindowTheme.Input : WindowTheme.BorderHover, Large ? 2 : 1); e.Graphics.DrawPath(border,path);
        if (_caption is not null) { PaneValueTile.Paint(e.Graphics, ClientRectangle, null, _valueFont!, _caption, Font, 14, DeviceDpi / 96f); return; }
        WindowTheme.DrawText(e.Graphics, _end ? "]" : "[", Font, new(9,0,17,Height), WindowTheme.Secondary, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
    }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color Tint { get; set; } = WindowTheme.Accent;
    protected override void Dispose(bool disposing) { if (disposing) { _value.ValueChanged -= ValueChanged; _valueFont?.Dispose(); } base.Dispose(disposing); }
}
