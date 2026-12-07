using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

// A row of colours. The ring glides to the one that is pressed.
internal sealed class ColourChoices : GlassPanel
{
    private readonly (string Name, uint Colour)[] _colours;
    private readonly UiSpring _ring; private int _chosen;
    internal event Action<uint>? Chosen;
    internal ColourChoices((string Name, uint Colour)[] colours)
    {
        _colours = colours; SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true); TabStop = true; Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.Slider;
        _ring = new(0, _ => Invalidate(), rest: .004); Describe();
    }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal uint Value { get => _colours[_chosen].Colour; set { var at = Array.FindIndex(_colours, entry => entry.Colour == value); if (at >= 0) Show(at); } }
    internal Point MiddleOf(int index) { var box = Swatch(index); return new((int)(box.X + box.Width / 2), (int)(box.Y + box.Height / 2)); }
    private void Show(int at) { if (_chosen == at) return; _chosen = at; Describe(); if (UiMotion.Enabled && Visible) _ring.To(at, response: .28); else _ring.Place(at); Invalidate(); }
    private void Describe() => AccessibleDescription = _colours[_chosen].Name;
    private void Choose(int at) { if (at < 0 || at >= _colours.Length || at == _chosen) return; Show(at); Chosen?.Invoke(_colours[at].Colour); }
    private RectangleF Swatch(float index)
    { var size = Math.Min(Height - 14f, 28 * DeviceDpi / 96f); var cell = Width / (float)_colours.Length; return new(cell * (index + .5f) - size / 2, (Height - size) / 2, size, size); }
    protected override bool IsInputKey(Keys keys) => (keys & Keys.KeyCode) is Keys.Left or Keys.Right || base.IsInputKey(keys);
    protected override void OnKeyDown(KeyEventArgs args) { base.OnKeyDown(args); if (args.KeyCode is Keys.Left or Keys.Right) { Choose(_chosen + (args.KeyCode == Keys.Left ? -1 : 1)); args.Handled = true; } }
    protected override void OnMouseDown(MouseEventArgs args) { base.OnMouseDown(args); if (args.Button != MouseButtons.Left || Width <= 0) return; Focus(); Choose(Math.Clamp(args.X * _colours.Length / Width, 0, _colours.Length - 1)); }
    protected override void OnGotFocus(EventArgs args) { base.OnGotFocus(args); Invalidate(); }
    protected override void OnLostFocus(EventArgs args) { base.OnLostFocus(args); Invalidate(); }
    protected override void OnPaint(PaintEventArgs args)
    {
        base.OnPaint(args); var g = args.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
        using var edge = new Pen(Color.FromArgb(50, 0, 0, 0));
        for (var i = 0; i < _colours.Length; i++) { using var fill = new SolidBrush(Color.FromArgb(unchecked((int)(0xFF000000 | _colours[i].Colour)))); g.FillEllipse(fill, Swatch(i)); g.DrawEllipse(edge, Swatch(i)); }
        var scale = DeviceDpi / 96f; using var ring = new Pen(Focused ? WindowTheme.Accent : WindowTheme.Text, 2 * scale); g.DrawEllipse(ring, RectangleF.Inflate(Swatch((float)_ring.Value), 4 * scale, 4 * scale));
    }
    protected override void Dispose(bool disposing) { if (disposing) _ring.Dispose(); base.Dispose(disposing); }
}
