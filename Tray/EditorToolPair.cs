namespace InstantReplay.Tray;

// Keep short tool groups alongside each other, with a stacked compact fallback.
internal sealed class EditorToolPair : GlassPanel
{
    private readonly Control _first, _second;
    private bool _arranging;

    internal EditorToolPair(string name, Control first, Control second)
    {
        Name = name;
        Width = 560;
        Margin = new Padding(0, 0, 0, 20);
        _first = first;
        _second = second;
        first.Dock = second.Dock = DockStyle.None;
        first.Margin = second.Margin = Padding.Empty;
        Controls.AddRange([first, second]);
        first.SizeChanged += (_, _) => PerformLayout();
        second.SizeChanged += (_, _) => PerformLayout();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        if (_arranging || _first is null) return;
        _arranging = true;
        try
        {
            var gap = 16 * DeviceDpi / 96;
            var paired = Width >= 480 * DeviceDpi / 96;
            var firstWidth = paired ? (Width - gap) / 2 : Width;
            _first.Width = Math.Max(1, firstWidth);
            _second.Width = Math.Max(1, paired ? Width - firstWidth - gap : Width);
            _first.PerformLayout();
            _second.PerformLayout();
            _first.Location = Point.Empty;
            _second.Location = paired ? new(firstWidth + gap, 0) : new(0, _first.Height + gap);
            Height = paired ? Math.Max(_first.Height, _second.Height) : _second.Bottom;
        }
        finally { _arranging = false; }
        base.OnLayout(e);
    }
}
