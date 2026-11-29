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
    internal ClipTimeInput(NumericUpDown value, bool end)
    {
        _value = value; _end = end; Dock = DockStyle.Fill; MinimumSize=new Size(0,30); Height = 32; Margin = Padding.Empty;
        _text.BackColor=WindowTheme.Input;
        _text.AccessibleName = end ? "Trim end timecode" : "Trim start timecode";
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
        var time = TimeSpan.FromSeconds((double)_value.Value);
        _text.Text = time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{(int)time.TotalMinutes:00}:{time.Seconds:00}";
        if (time.Milliseconds != 0) _text.Text += (time.Milliseconds / 1000d).ToString(".##", CultureInfo.InvariantCulture);
        _invalid = false; Invalidate();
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
    { base.OnLayout(e); if (_text is not null) _text.SetBounds(28, Math.Max(2,(Height-_text.PreferredHeight)/2), Math.Max(1,Width-38), _text.PreferredHeight); }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        WindowTheme.PaintCanvas(e.Graphics,this,Parent?.BackColor??WindowTheme.Surface);
        using var path = WindowTheme.Round(new Rectangle(1, 1, Math.Max(1,Width-3), Math.Max(1,Height-3)), 8);
        using var fill = new SolidBrush(WindowTheme.Input); e.Graphics.FillPath(fill,path);
        using var border = new Pen(_invalid ? Color.IndianRed : WindowTheme.BorderHover); e.Graphics.DrawPath(border,path);
        WindowTheme.DrawText(e.Graphics, _end ? "]" : "[", Font, new(9,0,17,Height), WindowTheme.Secondary, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
    }
    protected override void Dispose(bool disposing) { if (disposing) _value.ValueChanged -= ValueChanged; base.Dispose(disposing); }
}
