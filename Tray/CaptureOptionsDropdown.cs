namespace InstantReplay.Tray;

// Native dropdown ownership gives outside-click/Escape dismissal and keyboard
// focus without creating a second dialog or blocking the recorder window.
internal sealed class CaptureOptionsDropdown : ToolStripDropDown, IMessageFilter
{
    private readonly ToolStripControlHost _host;
    private const int FramePadding = 8;
    private float CornerRadius => 14 * DeviceDpi / 96f;
    private static readonly ToolStripRenderer SurfaceRenderer = new PopupRenderer();
    private sealed class PopupRenderer : ToolStripRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(e.ToolStrip.BackColor);
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }
    }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Control? AnchorControl {get;private set;}
    private long _anchorDismissed;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<int>? WheelStep {get;set;}
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Control? WheelTarget { get; set; }
    bool IMessageFilter.PreFilterMessage(ref Message message)
    {
        const int MouseWheel = 0x020A;
        if (message.Msg != MouseWheel || !Visible || WheelStep is null ||
            (WheelTarget ?? AnchorControl) is not { } target) return false;
        var pointer = Cursor.Position;
        if (!target.RectangleToScreen(target.ClientRectangle).Contains(pointer) &&
            !(WheelTarget is not null && Bounds.Contains(pointer))) return false;
        var delta = unchecked((short)(message.WParam.ToInt64() >> 16));
        WheelStep(Math.Sign(delta));
        return true;
    }
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        Application.AddMessageFilter(this);
    }
    protected override void OnClosed(ToolStripDropDownClosedEventArgs e)
    {
        Application.RemoveMessageFilter(this);
        base.OnClosed(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width < 4 || Height < 4) return;
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        // The HWND reveal mask is pixel-aligned. Paint the visible rounded
        // stroke inside it so the rasterized region cannot cut into the bend.
        var scale = DeviceDpi / 96f;
        var inset = scale;
        e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        using var ring = WindowTheme.Round(RectangleF.Inflate(ClientRectangle, -inset, -inset), CornerRadius - inset);
        using var edge = new Pen(WindowTheme.Blend(WindowTheme.BorderHover, WindowTheme.Secondary, .26), scale);
        e.Graphics.DrawPath(edge, ring);
        if (!SystemInformation.HighContrast)
        {
            using var rimBrush = new System.Drawing.Drawing2D.LinearGradientBrush(ClientRectangle,
                Color.FromArgb(WindowTheme.Light ? 200 : 88, Color.White),
                Color.FromArgb(0, Color.White), 90f);
            using var rim = new Pen(rimBrush, scale * 1.15f);
            e.Graphics.DrawPath(rim, ring);
        }
    }

    private void RevealRegion(double progress)
    {
        using var path=WindowTheme.Round(new Rectangle(0,0,Width,Height),CornerRadius);
        var region=new Region(path);
        region.Intersect(new Rectangle(0,0,Width,(int)Math.Ceiling(Height*progress)));
        var previous=Region;
        Region=region;
        previous?.Dispose();
    }
    internal bool ConsumeAnchorDismissal()
    {
        var time=_anchorDismissed;_anchorDismissed=0;
        return time!=0&&System.Diagnostics.Stopwatch.GetElapsedTime(time).TotalMilliseconds<500;
    }
    private readonly UiMotion _motion=new();
    private ComboPopupSurface.DismissSurface? _dismiss;
    private Form? _owner;
    private double _presented;
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd,int attribute,ref int value,int size);
    protected override void OnHandleCreated(EventArgs e)
    {base.OnHandleCreated(e);var corner=1;DwmSetWindowAttribute(Handle,33,ref corner,4);var noBorder=unchecked((int)0xfffffffe);DwmSetWindowAttribute(Handle,34,ref noBorder,4);}
    protected override void OnClosing(ToolStripDropDownClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.CloseReason == ToolStripDropDownCloseReason.AppClicked &&
            AnchorControl is RecordingDurationDial dial && dial.IsStepButtonAt(Cursor.Position))
            e.Cancel = true;
        if(e.Cancel)return;_motion.Stop();
        _anchorDismissed=e.CloseReason==ToolStripDropDownCloseReason.AppClicked&&AnchorControl is{} anchor&&anchor.RectangleToScreen(anchor.ClientRectangle).Contains(Cursor.Position)?System.Diagnostics.Stopwatch.GetTimestamp():0;
        if(_dismiss is null||!Visible||_presented<=0||!UiMotion.Enabled)return;
        Bitmap? image=null;
        try{image=new Bitmap(Width,Height);DrawToBitmap(image,new(Point.Empty,image.Size));_dismiss.Begin(image,Bounds,_presented,Region);image=null;}
        catch(Exception error)when(error is System.Runtime.InteropServices.ExternalException or InvalidOperationException or ArgumentException){}
        finally{image?.Dispose();}
    }
    protected override void Dispose(bool disposing)
    {if(disposing){Application.RemoveMessageFilter(this);_motion.Dispose();_dismiss?.Dispose();}base.Dispose(disposing);}

    internal CaptureOptionsDropdown(UserControl content)
    {
        Name="CaptureOptionsDropdown";AutoSize=false;Padding=new(FramePadding);Margin=Padding.Empty;
        BackColor=WindowTheme.Surface; DropShadowEnabled=false; Renderer=SurfaceRenderer;
        _host=new ToolStripControlHost(content){AutoSize=false,Size=content.Size,Padding=Padding.Empty,Margin=Padding.Empty};
        Items.Add(_host);Size=new(content.Width + Padding.Horizontal, content.Height + Padding.Vertical);
    }
    internal void ShowAt(Control anchor)
    {
        AnchorControl=anchor;_anchorDismissed=0;
        Font=anchor.Font;_host.Font=anchor.Font;_host.Control.Font=anchor.Font;
        var gap = _host.Control is ReplayDurationPanel ? -(int)Math.Round(6 * anchor.DeviceDpi / 96d) : 8;
        var point=anchor.PointToScreen(new Point(0,anchor.Height+gap));var work=Screen.FromControl(anchor).WorkingArea;
        _host.Control.PerformLayout();
        var body=_host.Control.Controls.OfType<Panel>().Single();
        var stack=body.Controls.OfType<SectionStack>().Single();
        var section=stack.Controls.OfType<FormSection>().Single();
        var sectionHeight=section.GetPreferredSize(new Size(Math.Max(240,Width-body.Padding.Horizontal-stack.Padding.Horizontal-Padding.Horizontal),0)).Height;
        var desired=sectionHeight+section.Margin.Vertical+stack.Padding.Vertical+body.Padding.Vertical+Padding.Vertical;
        var height=Math.Min(desired,work.Height-16);var width=Math.Min(Width,work.Width-16);
        Size=new(width,height);_host.Size=new(width-Padding.Horizontal,height-Padding.Vertical);_host.Control.Size=_host.Size;
        point.X=Math.Clamp(point.X,work.Left+8,Math.Max(work.Left+8,work.Right-width-8));
        if(point.Y+height>work.Bottom-8)point.Y=Math.Max(work.Top+8,anchor.PointToScreen(Point.Empty).Y-height-gap);
        _owner=anchor.FindForm();
        if(_owner is not null)_dismiss??=new ComboPopupSurface.DismissSurface(new(0,0,1,1),_owner,anchor.DeviceDpi);
        // Create the HWND before setting the empty reveal region. Nothing can
        // paint outside that region even on the first native Show.
        _ = Handle;
        _host.Control.CreateControl();
        _presented=0;
        RevealRegion(0);
        Show(point);
        _motion.Start(MotionTokens.PopupOpenMs,t=>
        {
            if(IsDisposed||!Visible)return;
            _presented=t;
            RevealRegion(t);
        },()=>{if(!IsDisposed&&Visible)_host.Control.SelectNextControl(null,true,true,true,false);}, easing: MotionTokens.PopupEase, interactive: true);

    }
}
