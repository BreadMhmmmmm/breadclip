namespace InstantReplay.Tray;

// Continuous drag position, inertial release, and an integer selection at rest.
internal sealed class DurationWheel : Control
{
    private const int RowHeight = 36;
    private readonly UiMotion _motion = new();
    private readonly Font _number = new(UiFonts.Family, 12);
    private readonly string _unit;
    private readonly int _maximum;
    private double _position, _velocity;
    private int _target, _lastY;
    private long _lastMove;
    private bool _dragging;
    internal event EventHandler? ValueChanged;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int Value
    {
        get => _target;
        set => SetValue(value, animate:false);
    }

    internal DurationWheel(string name, string unit, int maximum)
    {
        AccessibleName = name;
        AccessibleRole = AccessibleRole.SpinButton;
        _unit = unit;
        _maximum = maximum;
        TabStop = true;
        Cursor = Cursors.Hand;
        Anchor = AnchorStyles.Left | AnchorStyles.Right;
        MinimumSize = new Size(0, RowHeight * 5);
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    private void SetValue(int value, bool animate, int duration = 180)
    {
        value = Math.Clamp(value, 0, _maximum);
        var changed = _target != value;
        _target = value;
        _motion.Stop();
        if (animate)
        {
            var from = _position;
            _motion.Start(duration, t => { _position = from + (value - from) * t; Invalidate(); },
                easing: t => 1 - Math.Pow(1 - t, 3));
        }
        else { _position = value; Invalidate(); }
        if (changed) ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
        var steps = Math.Max(1, Math.Abs(e.Delta) / SystemInformation.MouseWheelScrollDelta);
        SetValue(_target - Math.Sign(e.Delta) * steps, animate:true);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        _motion.Stop();
        _dragging = Capture = true;
        _velocity = 0;
        _lastY = e.Y;
        _lastMove = System.Diagnostics.Stopwatch.GetTimestamp();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging || e.Y == _lastY) return;
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        var delta = (_lastY - e.Y) / (double)RowHeight;
        var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(_lastMove, now).TotalSeconds;
        _velocity = .28 * _velocity + .72 * delta / Math.Max(.008, elapsed);
        _lastMove = now;
        _lastY = e.Y;
        _position = Math.Clamp(_position + delta, 0, _maximum);
        var selection = (int)Math.Round(_position);
        if (selection != _target)
        {
            _target = selection;
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_dragging || e.Button != MouseButtons.Left) return;
        _dragging = false;
        Capture = false;
        var fresh = System.Diagnostics.Stopwatch.GetElapsedTime(_lastMove).TotalMilliseconds < 100;
        var momentum = fresh && UiMotion.Enabled ? Math.Clamp(_velocity * .16, -12, 12) : 0;
        SetValue((int)Math.Round(_position + momentum), animate:true, duration: Math.Abs(momentum) > 1 ? 460 : 180);
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!_dragging || Capture) return;
        _dragging = false;
        SetValue((int)Math.Round(_position), animate:true);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var next = e.KeyCode switch { Keys.Up => _target - 1, Keys.Down => _target + 1, Keys.Home => 0, Keys.End => _maximum, _ => -2 };
        if (next == -2) return;
        SetValue(next, animate:true);
        e.Handled = e.SuppressKeyPress = true;
    }

    protected override void OnPaintBackground(PaintEventArgs e) => WindowTheme.PaintCanvas(e.Graphics,this,WindowTheme.Surface);
    protected override void OnPaint(PaintEventArgs e)
    {
        var center = Height / 2;
        var band = new Rectangle(2, center - RowHeight/2, Width-4, RowHeight);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var shape = WindowTheme.Round(band, 8);
        using var fill = new SolidBrush(WindowTheme.Blend(WindowTheme.Raised, WindowTheme.Accent, .12));
        using var border = new Pen(Focused ? WindowTheme.AccentSelected : WindowTheme.Border);
        e.Graphics.FillPath(fill, shape);
        e.Graphics.DrawPath(border, shape);
        var midpoint = (int)Math.Round(_position);
        for (var item = Math.Max(0, midpoint - 3); item <= Math.Min(_maximum, midpoint + 3); item++)
        {
            var distance = item - _position;
            var y = center + (int)Math.Round(distance * RowHeight);
            var ink = WindowTheme.Blend(WindowTheme.Text, WindowTheme.Surface, Math.Min(.74, Math.Abs(distance)*.29));
            var label = item == midpoint ? $"{item} {_unit}" : item.ToString();
            WindowTheme.DrawText(e.Graphics, label, _number, new Rectangle(0, y-RowHeight/2, Width, RowHeight),
                ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { _motion.Dispose(); _number.Dispose(); }
        base.Dispose(disposing);
    }
}

