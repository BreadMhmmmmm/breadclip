using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

// Keep native scrolling/input/accessibility; replace only the gutter artwork.
internal sealed partial class FloatingScrollSurface:NativeWindow,IDisposable
{
    [StructLayout(LayoutKind.Sequential)] private struct Rect{public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)] private struct ScrollInfo
    {
        public uint Size;public Rect Bounds;public int Button,ThumbTop,ThumbBottom,Reserved;
        [MarshalAs(UnmanagedType.ByValArray,SizeConst=6)]public uint[] State;
    }
    [DllImport("user32.dll")]private static extern bool GetScrollBarInfo(nint window,int id,ref ScrollInfo info);
    [DllImport("user32.dll")]private static extern bool GetWindowRect(nint window,out Rect bounds);
    [DllImport("user32.dll")]private static extern bool ClientToScreen(nint window,ref Point point);
    [DllImport("user32.dll")]private static extern nint GetWindowDC(nint window);
    [DllImport("user32.dll")]private static extern int ReleaseDC(nint window,nint dc);
    [DllImport("uxtheme.dll",CharSet=CharSet.Unicode)]private static extern int SetWindowTheme(nint window,string app,string? id);
    [DllImport("gdi32.dll")]private static extern bool GdiFlush();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control,FloatingScrollSurface> Surfaces=new();
    private readonly Control _control;
    private readonly bool _nativePopup;
    private bool _painting;
    internal static void Attach(Control control)=>Surfaces.GetValue(control,c=>new(c));
    internal static FloatingScrollSurface AttachPopup(ComboBox owner,nint window)=>new(owner,window);
    private FloatingScrollSurface(Control control,nint window=0)
    {
        _control=control;control.Disposed+=Disposed;
        if(window!=0){_nativePopup=true;AssignHandle(window);return;}
        control.HandleCreated+=Created;control.HandleDestroyed+=Destroyed;
        if(control.IsHandleCreated)Created(control,EventArgs.Empty);
    }
    private void Created(object? sender,EventArgs e)
    {
        AssignHandle(_control.Handle);
        // Native themed scrollbar fades can repaint after WM_PAINT, over our
        // thumb. Disable that artwork, retaining the native scroll model/input.
        if(!SystemInformation.HighContrast)SetWindowTheme(Handle,"",null);
    }
    private void Destroyed(object? sender,EventArgs e){StopTracking();ReleaseHandle();}
    private void Disposed(object? sender,EventArgs e)=>Dispose();
    internal static bool PaintMessage(int message)=>message is 0x85 or 0xF or 0x115 or 0x114 or 0xA0 or 0xA1 or 0xA2 or 0x200 or 0x202 or 0x5 or 0x317 or 0x118 or 0x2A2 or 0x2A3 or 0x215 or 0x100 or 0x101 or 0x47 or 0x18 or 0x7D or 0x31A;
    protected override void WndProc(ref Message message)
    {
        if(!SystemInformation.HighContrast&&Handle!=0)
        {
            if(HandlePointer(ref message)){Paint(Handle,_control);return;}
            if(_control is ScrollBar&&message.Msg==0x14){message.Result=1;return;}
            if(_control is ScrollBar&&message.Msg==0xF)
            {
                RefreshStandaloneGeometry();
                var dc=BeginPaint(Handle,out var paint);
                try{Paint(Handle,_control,dc);}finally{EndPaint(Handle,ref paint);}
                message.Result=0;return;
            }
        }
        // These surfaces have no native frame to preserve. Do not paint a
        // Windows gutter first and then erase it: publish our entire gutter once.
        if(message.Msg==0x85&&!SystemInformation.HighContrast&&_control is ScrollableControl or ScrollBar or ListBox)
            message.Result=0;
        else base.WndProc(ref message);
        if(_painting||Handle==0||!PaintMessage(message.Msg))return;
        _painting=true;
        try{Paint(Handle,_control,message.Msg==0x317?message.WParam:0);}
        finally{_painting=false;}
    }
    internal static void Paint(nint window,Control owner,nint printDc=0)
    {
        if(SystemInformation.HighContrast||!GetWindowRect(window,out var outer))return;
        var standalone=owner is ScrollBar;var vertical=owner is not HScrollBar;
        foreach(var id in standalone?new[]{-4}:new[]{-5,-6})
        {
            var info=new ScrollInfo{Size=(uint)Marshal.SizeOf<ScrollInfo>(),State=new uint[6]};
            if(!GetScrollBarInfo(window,id,ref info)||(info.State[0]&0x18000)!=0)continue;
            var rect=Rectangle.FromLTRB(info.Bounds.Left-outer.Left,info.Bounds.Top-outer.Top,info.Bounds.Right-outer.Left,info.Bounds.Bottom-outer.Top);
            if(rect.Width<=0||rect.Height<=0)continue;
            var dc=printDc!=0?printDc:GetWindowDC(window);if(dc==0)continue;
            try
            {
                // Compose the canvas and thumb offscreen, in opaque RGB. Direct
                // GDI+ drawing on a non-client DC exposed intermediate clears
                // and undefined alpha as black rectangles during native input.
                using var surface=new TransitionSurface(rect.Width,rect.Height);
                using var g=Graphics.FromImage(surface.Image);
                var origin=Point.Empty;ClientToScreen(window,ref origin);
                g.TranslateTransform(origin.X-outer.Left-rect.Left,origin.Y-outer.Top-rect.Top);
                if(owner is ComboBox)WindowTheme.ClearCanvas(g,WindowTheme.Input);
                else WindowTheme.PaintCanvas(g,owner,owner.BackColor);
                g.ResetTransform();g.SmoothingMode=SmoothingMode.AntiAlias;
                var isVertical=standalone?vertical:id==-5;var size = owner is DashboardWidgetColumn.Viewport ? Math.Max(3, 3 * owner.DeviceDpi / 96) : Math.Max(4, 6 * owner.DeviceDpi / 96);
                var thumb=isVertical?new RectangleF((rect.Width-size)/2f,info.ThumbTop,size,info.ThumbBottom-info.ThumbTop):
                    new RectangleF(info.ThumbTop,(rect.Height-size)/2f,info.ThumbBottom-info.ThumbTop,size);
                if (isVertical && owner is PreferenceViewport { IsPresentingScrollFrame: true } viewport)
                {
                    var maximum = Math.Max(1, viewport.DisplayRectangle.Height - viewport.ClientSize.Height);
                    var travel = Math.Max(0, rect.Height - 2 * info.Button - thumb.Height);
                    thumb.Y = info.Button + (float)(travel * Math.Clamp(viewport.WheelOffset / (double)maximum, 0, 1));
                }
                if(thumb.Width>0&&thumb.Height>0)
                {
                    using var shape=WindowTheme.Round(thumb,size/2f);
                    using var fill=new SolidBrush(WindowTheme.Blend(owner is ComboBox?WindowTheme.Input:owner.BackColor,WindowTheme.Secondary,(info.State[3]&0x81)!=0?.9:.6));
                    g.FillPath(fill,shape);
                }
                g.Flush(FlushIntention.Sync);surface.Blit(dc,rect.Left,rect.Top);GdiFlush();
            }
            finally{if(printDc==0)ReleaseDC(window,dc);}
        }
    }
    public void Dispose(){StopTracking();_control.HandleCreated-=Created;_control.HandleDestroyed-=Destroyed;_control.Disposed-=Disposed;ReleaseHandle();}
}
