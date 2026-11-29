using System.Runtime.InteropServices;
using System.Drawing.Imaging;

namespace InstantReplay.Tray;

// Skin the existing ComboLBox HWND. Windows retains selection, keyboard,
// scrolling, dismissal and accessibility; only its popup frame is customized.
internal sealed class ComboPopupSurface : NativeWindow, IDisposable
{
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct ComboInfo
    { public int Size; public NativeRect Item,Button; public uint State; public nint Combo,Edit,List; }
    [DllImport("user32.dll")] private static extern bool GetComboBoxInfo(nint window,ref ComboInfo info);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] private static extern nint GetWindowStyle(nint window,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")] private static extern nint SetWindowStyle(nint window,int index,nint value);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(nint window,uint colour,byte alpha,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern bool SetWindowText(nint window,string text);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window,int command);
    [DllImport("user32.dll")] private static extern bool RedrawWindow(nint window,nint rect,nint region,uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window,out NativeRect rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window,nint after,int x,int y,int width,int height,uint flags);
    [DllImport("uxtheme.dll",CharSet=CharSet.Unicode)] private static extern int SetWindowTheme(nint window,string app,string? id);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window,int attribute,ref int value,int size);
    private readonly UiMotion _motion=new();
    private readonly ComboBox _owner;

    private DismissSurface? _dismiss;
    private bool _capturing;
    private double _opacity=1;
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window,nint dc,uint flags);
    private int _request;
    private bool? _light;
    private Color _border;
    private ComboPopupSurface(ComboBox owner,nint list)
    {
        _owner=owner;AssignHandle(list);
        var corner=2;DwmSetWindowAttribute(list,33,ref corner,4);
        SetWindowStyle(list,-20,GetWindowStyle(list,-20)|0x80000);
        SetLayeredWindowAttributes(list,0,0,2);
        ApplyTheme();
        owner.VisibleChanged+=PrepareDismiss;owner.ParentChanged+=PrepareDismiss;
        PrepareDismiss(this,EventArgs.Empty);
    }
    private void PrepareDismiss(object? sender,EventArgs args)
    {
        // Combos may create their handles before joining the window hierarchy.
        // Prepare when their actual owner becomes visible, before dropdown capture.
        if(_dismiss is null&&Handle!=0&&!_owner.IsDisposed&&_owner.Visible&&!_owner.DroppedDown&&_owner.FindForm() is{} form)
        {
            try{_dismiss=new DismissSurface(new(0,0,1,1),form,_owner.DeviceDpi);}
            catch(Exception error) when(error is ExternalException or InvalidOperationException or ArgumentException){_dismiss?.Dispose();_dismiss=null;}
        }
    }
    private void ApplyTheme()
    {
        if(_light==WindowTheme.Light&&_border==WindowTheme.Border)return;
        _light=WindowTheme.Light;_border=WindowTheme.Border;
        // Our floating thumb owns the gutter; native theme fades must not
        // repaint a second scrollbar over it after the popup has been drawn.
        SetWindowTheme(Handle, _light.Value || SystemInformation.HighContrast ? "Explorer" : "DarkMode_Explorer", null);
        var dark=_light.Value?0:1;DwmSetWindowAttribute(Handle,20,ref dark,4);
        var edge=_border.R|_border.G<<8|_border.B<<16;DwmSetWindowAttribute(Handle,34,ref edge,4);
    }
    internal static ComboPopupSurface? Attach(ComboBox owner)
    {
        var info=new ComboInfo{Size=Marshal.SizeOf<ComboInfo>()};
        return GetComboBoxInfo(owner.Handle,ref info)&&info.List!=0?new ComboPopupSurface(owner,info.List):null;
    }
    internal void Open(ComboBox owner)
    {
        if(Handle==0)return;
        var request=++_request;_motion.Stop();CancelDismiss();ApplyTheme();
        var style=GetWindowStyle(Handle,-20);
        if((style&0x80000)==0)SetWindowStyle(Handle,-20,style|0x80000); // WS_EX_LAYERED, local to this popup.
        _opacity=0;
        if(!SetLayeredWindowAttributes(Handle,0,0,2)){SetWindowStyle(Handle,-20,style&~0x80000);return;} // Retain an opaque native popup if composition is unavailable.
        // Mark the native list visible at zero opacity. AnimateWindow otherwise
        // slides stale row snapshots and blocks the UI thread for about 200 ms.
        // Windows still owns its final bounds, selection, capture and dismissal.
        ShowWindow(Handle,4);
        owner.BeginInvoke(()=>
        {
            if(Handle==0||owner.IsDisposed||!owner.DroppedDown||request!=_request)return;
            RedrawWindow(Handle,0,0,0x185);
            if(!GetWindowRect(Handle,out var bounds)){SetLayeredWindowAttributes(Handle,0,255,2);return;}
            var work = Screen.FromControl(owner).WorkingArea;
            var width = Math.Min(bounds.Right - bounds.Left, work.Width);
            var height = Math.Min(bounds.Bottom - bounds.Top, work.Height);
            if (owner.Name == "GameFilter")
            {
                var anchor = owner.RectangleToScreen(owner.ClientRectangle);
                var gap = (int)Math.Round(6 * owner.DeviceDpi / 96d);
                bounds.Left = anchor.Right - width;
                bounds.Top = anchor.Bottom + gap + height <= work.Bottom ? anchor.Bottom + gap : anchor.Top - gap - height;
            }
            bounds.Left = Math.Clamp(bounds.Left, work.Left, work.Right - width);
            bounds.Top = Math.Clamp(bounds.Top, work.Top, work.Bottom - height);
            bounds.Bottom = bounds.Top + height;
            SetWindowPos(Handle, 0, bounds.Left, bounds.Top, width, height, 0x214);
            var offset=UiMotion.Enabled?Math.Min((int)Math.Round(6*owner.DeviceDpi/96d),Math.Max(0,work.Bottom-bounds.Bottom)):0;
            SetWindowPos(Handle,0,bounds.Left,bounds.Top+offset,0,0,0x215);
            _motion.Start(MotionTokens.PopupOpenMs,t=>
            {
                if(Handle==0)return;_opacity=t;
                SetWindowPos(Handle,0,bounds.Left,bounds.Top+(int)Math.Round(offset*(1-t)),0,0,0x215);
                SetLayeredWindowAttributes(Handle,0,(byte)Math.Round(255*t),2);
            }, easing: MotionTokens.PopupEase, interactive: true);
        });
    }
    internal void Close(){++_request;_motion.Stop();}
    protected override void WndProc(ref Message message)
    {
        if(message.Msg==0x14&&message.WParam!=0) // WM_ERASEBKGND, including the native animation's snapshot.
        {
            using var g=Graphics.FromHdc(message.WParam);
            using var fill=new SolidBrush(WindowTheme.Input);g.FillRectangle(fill,g.VisibleClipBounds);
            message.Result=1;return;
        }
        if(message.Msg==0x18&&message.WParam!=0)
            SetLayeredWindowAttributes(Handle,0,0,2);
        if(message.Msg==0x18&&message.WParam==0)
        {
            Close();
            // Capture while the HWND still exists. The logical native popup
            // closes immediately; only a non-interactive painted frame settles.
            BeginDismiss();
        }
        base.WndProc(ref message);

        // DWM owns rounded clipping. Changing the window region during native
        // show/slide animation invalidates its snapshot and exposes white frames.
    }
    private void BeginDismiss()
    {
        if(_capturing||!UiMotion.Enabled||!_owner.Visible||_owner.IsDisposed||_owner.FindForm() is not{} owner||owner.WindowState==FormWindowState.Minimized)return;
        if(_dismiss is not{} surface||surface.IsDisposed)return;
        if(!GetWindowRect(Handle,out var r)||r.Right<=r.Left||r.Bottom<=r.Top||(long)(r.Right-r.Left)*(r.Bottom-r.Top)>4_194_304)return;
        _capturing=true;Bitmap? image=null;
        try
        {
            image=new Bitmap(r.Right-r.Left,r.Bottom-r.Top,PixelFormat.Format32bppRgb);
            using(var g=Graphics.FromImage(image))
            {var dc=g.GetHdc();try{if(!PrintWindow(Handle,dc,3))return;}finally{g.ReleaseHdc(dc);}}
            // The prepared input-transparent HWND is painted before the native
            // list hides. There is no hidden-popup/queued-show flash between them.
            surface.Begin(image,new(r.Left,r.Top,image.Width,image.Height),_opacity);image=null;
            SetLayeredWindowAttributes(Handle,0,0,2);
        }
        catch(Exception error) when(error is System.Runtime.InteropServices.ExternalException or InvalidOperationException or ArgumentException){CancelDismiss();} // Cosmetic motion must never block native dismissal.
        finally{image?.Dispose();_capturing=false;}
    }
    private void CancelDismiss()=>_dismiss?.Reset();
    internal void Cancel(){Close();CancelDismiss();}
    public void Dispose(){_owner.VisibleChanged-=PrepareDismiss;_owner.ParentChanged-=PrepareDismiss;Cancel();_dismiss?.Dispose();_dismiss=null;_motion.Dispose();ReleaseHandle();}

    internal sealed class DismissSurface:NativeWindow,IDisposable
    {
        private Bitmap? _image;
        private readonly UiMotion _motion=new();
        private Rectangle _start;
        private readonly Form _owner;
        private readonly int _offset;
        internal bool IsDisposed{get;private set;}
        [DllImport("user32.dll")] private static extern int SetWindowRgn(nint window,nint region,bool redraw);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);
        [DllImport("user32.dll")] private static extern bool ValidateRect(nint window,nint rect);
        internal DismissSurface(Rectangle bounds,Form owner,int dpi)
        {
            _start=bounds;_owner=owner;_offset=Math.Max(1,(int)Math.Round(4*dpi/96d));
            CreateHandle(new CreateParams{Caption="Bread Clip popup preparation",Parent=_owner.Handle,Style=unchecked((int)0x80000000),ExStyle=0x080800A0,
                X=_start.X,Y=_start.Y,Width=_start.Width,Height=_start.Height});
        }
        internal void Begin(Bitmap image,Rectangle bounds,double opacity,Region? clip=null)
        {
            if(IsDisposed){image.Dispose();return;}
            Reset();_image=image;_start=bounds;SetWindowText(Handle,"Bread Clip popup dismissal");
            SetWindowPos(Handle,0,_start.Left,_start.Top,_start.Width,_start.Height,0x14);
            var corner=2;DwmSetWindowAttribute(Handle,33,ref corner,4);
            if (clip is not null)
            {
                using var g = Graphics.FromImage(image);
                var region = clip.GetHrgn(g);
                if (SetWindowRgn(Handle, region, false) == 0) DeleteObject(region);
            }
            _owner.Deactivate+=Cancel;_owner.LocationChanged+=Cancel;_owner.SizeChanged+=Cancel;_owner.VisibleChanged+=Cancel;
            SetLayeredWindowAttributes(Handle,0,0,2);ShowWindow(Handle,4);RedrawWindow(Handle,0,0,0x185);
            SetLayeredWindowAttributes(Handle,0,(byte)Math.Round(255*opacity),2);
            _motion.Start(MotionTokens.PopupCloseMs,t=>
            {
                if(IsDisposed)return;
                SetLayeredWindowAttributes(Handle,0,(byte)Math.Round(255*opacity*(1-t)),2);
                SetWindowPos(Handle,0,_start.Left,_start.Top-(int)Math.Round(_offset*t),0,0,0x215);
            },Reset);
        }
        private void Cancel(object? sender,EventArgs e)=>Reset();
        protected override void WndProc(ref Message message)
        {
            if(message.Msg==0xF){using var g=Graphics.FromHwnd(Handle);if(_image is{} image)g.DrawImageUnscaled(image,Point.Empty);else g.Clear(WindowTheme.Input);ValidateRect(Handle,0);message.Result=0;return;}
            if(message.Msg==0x14){message.Result=1;return;}
            if(message.Msg==0x84){message.Result=-1;return;} // HTTRANSPARENT
            if(message.Msg==0x21){message.Result=3;return;} // MA_NOACTIVATE
            base.WndProc(ref message);
        }
        internal void Reset()
        {
            if(IsDisposed)return;_motion.Stop();
            if(Handle!=0){ShowWindow(Handle,0);SetWindowRgn(Handle,0,false);SetWindowText(Handle,"Bread Clip popup preparation");SetWindowPos(Handle,0,0,0,1,1,0x14);}
            _owner.Deactivate-=Cancel;_owner.LocationChanged-=Cancel;_owner.SizeChanged-=Cancel;_owner.VisibleChanged-=Cancel;
            _image?.Dispose();_image=null;
        }
        public void Dispose()
        {
            if(IsDisposed)return;Reset();IsDisposed=true;_motion.Dispose();
            if(Handle!=0)DestroyHandle();
        }
    }
}
