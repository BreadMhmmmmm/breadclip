using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

// A pointer-transparent edge over the scroller, using its cached content surface.
internal sealed class EditorScrollFade : Control
{
    private readonly SmoothPanel _viewport;
    private readonly Control _content;
    private Bitmap? _snapshot;
    private int _motionDepth;
    private bool _queued, _capturing, _dirty = true, _motionActive;

    internal EditorScrollFade(SmoothPanel viewport, Control content)
    {
        _viewport = viewport;
        _content = content;
        TabStop = false;
        AccessibleRole = AccessibleRole.None;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        viewport.ScrollStarting += CaptureSnapshot;
        viewport.Scroll += (_, _) => RefreshEdge();
        viewport.ScrollPositionChanged+=RefreshEdge;
        viewport.SizeChanged += (_, _) => Changed();
        viewport.VisibleChanged += (_, _) => Changed();
        content.Layout += (_, _) => Changed();
        ObserveValues(content);
    }

    private void ObserveValues(Control control)
    {
        control.TextChanged+=ValueChanged;
        control.EnabledChanged+=ValueChanged;
        if(control is TrackBar slider)slider.ValueChanged+=ValueChanged;
        if(control is CheckBox check)check.CheckedChanged+=ValueChanged;
        control.ControlAdded+=(_,args)=>{if(args.Control is {} child)ObserveValues(child);_dirty=true;};
        foreach(Control child in control.Controls)ObserveValues(child);
    }
    private void ValueChanged(object? sender,EventArgs args)=>_dirty=true;

    private void Changed()
    {
        if (_capturing || IsDisposed) return;
        _dirty = true;
        RefreshEdge();
    }

    internal void SetMotionActive(bool active)
    {
        _motionDepth=Math.Max(0,_motionDepth+(active?1:-1));
        _motionActive=_motionDepth>0;
        if(_motionActive)Visible=false;else RefreshContent();
    }

    internal void RefreshContent()
    {
        _dirty = true;
        _snapshot?.Dispose();
        _snapshot = null;
        RefreshEdge();
    }

    internal void RefreshEdge()
    {
        if (Parent is null || IsDisposed) return;
        var height = Math.Min(_viewport.Height, 24 * DeviceDpi / 96);
        SetBounds(_viewport.Left, _viewport.Bottom - height,
            Math.Max(1, _viewport.ClientSize.Width - (_viewport.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0)), height);
        Visible = !_motionActive && _viewport.Visible && !SystemInformation.HighContrast &&
            -_viewport.AutoScrollPosition.Y + _viewport.ClientSize.Height < _viewport.DisplayRectangle.Height - 1;
        if (!Visible) return;
        BringToFront();
        Invalidate();
        if (_queued || !_dirty || !IsHandleCreated) return;
        _queued = true;
        BeginInvoke(() => { _queued = false; if (!IsDisposed) CaptureSnapshot(); });
    }

    private void CaptureSnapshot()
    {
        if (_capturing || !Visible || !_content.IsHandleCreated ||
            _snapshot is not null && !_dirty) return;
        _capturing = true;
        try
        {
            if (_content.Width < 1 || _content.Height < 1 || (long)_content.Width * _content.Height > 16_777_216) return;
            var image = new Bitmap(_content.Width, _content.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            try { _content.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); }
            catch { image.Dispose(); throw; }
            _snapshot?.Dispose();
            _snapshot = image;
            _dirty = false;
            Invalidate();
        }
        finally { _capturing = false; }
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e)
    {
        WindowTheme.PaintCanvas(e.Graphics, this, WindowTheme.Surface);
        if (_snapshot is not null)
        {
            var source = _content.PointToClient(PointToScreen(Point.Empty));
            e.Graphics.DrawImage(_snapshot, ClientRectangle,
                new Rectangle(source, Size), GraphicsUnit.Pixel);
        }
        using var fade = new LinearGradientBrush(ClientRectangle,
            Color.FromArgb(0, WindowTheme.Surface), Color.FromArgb(245, WindowTheme.Surface), 90f);
        e.Graphics.FillRectangle(fade, ClientRectangle);
    }
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x84) { message.Result = new nint(-1); return; }
        base.WndProc(ref message);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { _viewport.ScrollStarting -= CaptureSnapshot;_viewport.ScrollPositionChanged-=RefreshEdge; _snapshot?.Dispose(); }
        base.Dispose(disposing);
    }
}
