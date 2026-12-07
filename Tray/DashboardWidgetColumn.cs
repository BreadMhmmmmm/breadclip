namespace InstantReplay.Tray;

// Owns scrolling and edge composition for Home's widget column.
internal sealed class DashboardWidgetColumn : GlassPanel, IMessageFilter
{
    internal sealed class Viewport : SmoothPanel { }
    private readonly Viewport _scroll = new() { Dock = DockStyle.Fill, TabStop = true, AccessibleName = "Home widgets" };
    internal GlassPanel Content { get; } = new() { Name = "DashboardWidgetContent" };
    private readonly Edge _bottom;
    private int BottomEdgeFadeDistance => Math.Max(1, (int)Math.Round(48 * DeviceDpi / 96d));
    // Reserve the native scrollbar gutter only while the column actually
    // overflows. Always subtracting it left a dead 17px strip on compact
    // 1080p layouts and made the three Home cards look pinched against the rail.
    internal int ContentWidth => Math.Max(1, Width - (HasOverflow ? SystemInformation.VerticalScrollBarWidth : 0));
    internal int ScrollOffset => -_scroll.AutoScrollPosition.Y;
    internal bool HasOverflow => Content.Height > _scroll.ClientSize.Height;
    internal int MaximumScrollOffset => Math.Max(0, Content.Height - _scroll.ClientSize.Height);
    internal int RemainingScrollDistance => Math.Max(0, MaximumScrollOffset - ScrollOffset);
    internal float BottomEdgeStrength => Math.Clamp(RemainingScrollDistance / (float)BottomEdgeFadeDistance, 0f, 1f);
    internal bool BottomEdgeVisible => _bottom.Visible;
    internal event Action? ViewportChanged;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<Point, bool>? PickerContains { get; set; }

    private sealed class Edge(DashboardWidgetColumn owner) : Control
    {
        protected override void OnHandleCreated(EventArgs e)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            base.OnHandleCreated(e);
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) => owner.PaintEdge(e.Graphics, ClientRectangle);
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84) { m.Result = new nint(-1); return; } // Pointer input reaches the widget underneath.
            base.WndProc(ref m);
        }
    }

    internal DashboardWidgetColumn()
    {
        Name = "DashboardWidgetColumn";
        _bottom = new Edge(this) { TabStop = false, Visible = false };
        _scroll.Controls.Add(Content);
        Controls.AddRange([_scroll, _bottom]);
        _scroll.Scroll += (_, _) => RefreshEdges();
        _scroll.ScrollPositionChanged += () => { RefreshEdges(); ViewportChanged?.Invoke(); };
        _scroll.SizeChanged += (_, _) => RefreshEdges();
    }

    internal void SetContentHeight(int height)
    {
        var size = new Size(ContentWidth, Math.Max(0, height));
        if (Content.Size != size)
        {
            Content.SetBounds(0, _scroll.AutoScrollPosition.Y, size.Width, size.Height);
            _scroll.AutoScrollMinSize = new(0, size.Height);
        }
        RefreshEdges();
    }

    internal void ScrollTo(int offset) { _scroll.ScrollTo(offset); RefreshEdges(); }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Application.AddMessageFilter(this); }
    protected override void OnHandleDestroyed(EventArgs e) { Application.RemoveMessageFilter(this); base.OnHandleDestroyed(e); }
    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg != 0x20A || !Visible || !HasOverflow) return false;
        var point = new Point(unchecked((short)(long)m.LParam), unchecked((short)((long)m.LParam >> 16)));
        if (PickerContains?.Invoke(point) == true) return true;
        var target = Control.FromChildHandle(m.HWnd);
        if (!RectangleToScreen(ClientRectangle).Contains(point) || target?.FindForm() != FindForm()) return false;
        for (var control = target; control is not null; control = control.Parent)
            if (control is ComboBox { DroppedDown: true } or TrackBar { Focused: true }) return false;
        _scroll.ScrollWheel(unchecked((short)((long)m.WParam >> 16)));
        return true;
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_bottom is null) return;
        var edgeHeight = Math.Min(Math.Max(2, (int)Math.Round(3 * DeviceDpi / 96d)), Height);
        _bottom.SetBounds(0, Math.Max(0, Height - edgeHeight), ContentWidth, edgeHeight);
        _bottom.BringToFront();
        RefreshEdges();
    }

    private void RefreshEdges()
    {
        if (_bottom is null || IsDisposed) return;
        _bottom.Visible = Visible && HasOverflow && RemainingScrollDistance > 0 && !SystemInformation.HighContrast;
        _bottom.Invalidate();
    }

    private void PaintEdge(Graphics g, Rectangle bounds)
    {
        if (bounds.IsEmpty || BottomEdgeStrength <= 0) return;
        using var edge = new Pen(WindowTheme.Blend(WindowTheme.Background, WindowTheme.Accent, .35 * BottomEdgeStrength), bounds.Height);
        g.DrawLine(edge, 0, bounds.Height / 2, bounds.Width, bounds.Height / 2);
    }

    internal void RefreshTheme() => RefreshEdges();
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); RefreshEdges(); }
}
