namespace InstantReplay.Tray;

internal sealed class ExportProgressBar : Control
{
    private int _value;
    private double _display;
    private readonly UiMotion _motion = new();
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color? AccentTint { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int Value
    {
        get => _value;
        set
        {
            var next = Math.Clamp(value, 0, 100); if (_value == next) return; _value = next;
            var from = _display;
            if (!IsHandleCreated || !Visible)
            {
                _motion.Stop(); _display = next; Invalidate();
            }
            else _motion.Start(190, progress => { _display = from + (next - from) * progress; Invalidate(); }, interactive: true);
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        }
    }
    internal void Settle() { _motion.Stop(); _display = _value; Invalidate(); }
    internal ExportProgressBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Height = 12; TabStop = false; AccessibleName = "Export progress"; AccessibleRole = AccessibleRole.ProgressBar;
    }
    protected override void OnPaint(PaintEventArgs args)
    {
        args.Graphics.Clear(Parent?.BackColor ?? WindowTheme.Background);
        var bounds = new Rectangle(0, Math.Max(0, (Height - 8) / 2), Math.Max(1, Width - 1), 8);
        using var path = WindowTheme.Round(bounds, 4);
        using var background = new SolidBrush(WindowTheme.Raised); args.Graphics.FillPath(background, path);
        var state = args.Graphics.Save(); args.Graphics.SetClip(path);
        using var fill = new SolidBrush(AccentTint is {} tint?EditorTrackColors.OnSurface(tint):WindowTheme.Accent);
        args.Graphics.FillRectangle(fill, bounds.Left, bounds.Top, bounds.Width * (float)_display / 100, bounds.Height);
        args.Graphics.Restore(state);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) _motion.Dispose();
        base.Dispose(disposing);
    }
    protected override AccessibleObject CreateAccessibilityInstance() => new ProgressAccessibility(this);
    private sealed class ProgressAccessibility(ExportProgressBar owner) : ControlAccessibleObject(owner)
    { public override string? Value { get => $"{owner.Value}%"; set { } } }
}
