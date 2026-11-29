using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

// The native edit keeps text selection, keyboard shortcuts and screen reader support.
internal sealed class SearchField : GlassPanel
{
    private readonly TextBox _edit = new() { BorderStyle = BorderStyle.None, PlaceholderText = "Search your clips", AccessibleName = "Search clips" };
    private readonly Font _icon = new("Segoe Fluent Icons", 12);
    private readonly UiMotion _motion = new();
    private double _focus;
    internal SearchField()
    {
        Height = 38; MinimumSize = new Size(100, 38); TabStop = false;
        Controls.Add(_edit);
        _edit.TextChanged += (_, _) => OnTextChanged(EventArgs.Empty);
        _edit.GotFocus += (_, _) => FocusBorder(1); _edit.LostFocus += (_, _) => FocusBorder(0);
        MouseDown += (_, _) => _edit.Focus();
    }
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string Text { get => _edit?.Text ?? ""; set { if (_edit is not null) _edit.Text = value ?? ""; } }
    private void FocusBorder(double target)
    { var start = _focus; _motion.Start(WindowTheme.FeedbackDuration, t => { _focus = start + (target - start) * t; Invalidate(); }); }
    protected override void OnLayout(LayoutEventArgs args)
    {
        base.OnLayout(args);
        var inset = (int)Math.Round(34 * DeviceDpi / 96.0);
        _edit.SetBounds(inset, Math.Max(1, (Height - _edit.PreferredHeight) / 2), Math.Max(1, Width - inset - 12), _edit.PreferredHeight);
    }
    protected override void OnPaint(PaintEventArgs args)
    {
        base.OnPaint(args); var g = args.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = WindowTheme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 10);
        using var fill = new SolidBrush(WindowTheme.Input); g.FillPath(fill, shape);
        using var border = new Pen(WindowTheme.Blend(WindowTheme.InputBorder, WindowTheme.Accent, _focus));
        g.DrawPath(border, shape);
        WindowTheme.DrawText(g, "\uE721", _icon, new Rectangle(7, 0, 25, Height), WindowTheme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
    protected override void Dispose(bool disposing) { if (disposing) { _motion.Dispose(); _icon.Dispose(); } base.Dispose(disposing); }
}
