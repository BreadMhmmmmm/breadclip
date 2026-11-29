using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

internal sealed partial class FloatingScrollSurface
{
    [StructLayout(LayoutKind.Sequential)] private struct NativeScrollInfo
    { public uint Size,Mask;public int Minimum,Maximum;public uint Page;public int Position,Track; }
    [StructLayout(LayoutKind.Sequential)] private struct PaintState
    { public nint Dc;public int Erase;public Rect Bounds;public int Restore,Update;[MarshalAs(UnmanagedType.ByValArray,SizeConst=32)]public byte[] Reserved; }
    [DllImport("user32.dll")] private static extern nint BeginPaint(nint window,out PaintState state);
    [DllImport("user32.dll")] private static extern bool EndPaint(nint window,ref PaintState state);
    [DllImport("user32.dll")] private static extern bool GetScrollInfo(nint window,int bar,ref NativeScrollInfo info);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern nint GetCapture();
    [DllImport("user32.dll")] private static extern nint SetCapture(nint window);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window,int message,nint w,nint l);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint window);
    internal static void UpdateScroll(Control owner,Action update)
    {
        if(SystemInformation.HighContrast||!owner.IsHandleCreated||!owner.Visible){update();return;}
        if(owner is SmoothPanel)
        {
            // Its descendant compositor owns the atomic paint. WM_SETREDRAW
            // removes WS_VISIBLE and exposes white/stale child surfaces here.
            update();owner.Invalidate(true);Paint(owner.Handle,owner);return;
        }
        var handle=owner.Handle;SendMessage(handle,0xB,0,0); // WM_SETREDRAW, only for this atomic scroll commit.
        try{update();}
        finally
        {
            if(IsWindow(handle))
            {SendMessage(handle,0xB,1,0);owner.Invalidate(true);Paint(handle,owner);}
        }
    }
    private void RefreshStandaloneGeometry()
    {
        if(!GetWindowRect(Handle,out var bounds))return;
        var info=new ScrollInfo{Size=(uint)Marshal.SizeOf<ScrollInfo>(),State=new uint[6]};
        if(!GetScrollBarInfo(Handle,-4,ref info)||info.Bounds.Right-info.Bounds.Left==bounds.Right-bounds.Left&&info.Bounds.Bottom-info.Bounds.Top==bounds.Bottom-bounds.Top)return;
        // The native scrollbar caches its accessibility/thumb geometry while
        // painting. Prime it offscreen after resize, then publish only our skin.
        using var scratch=new TransitionSurface(Math.Max(1,bounds.Right-bounds.Left),Math.Max(1,bounds.Bottom-bounds.Top));
        var print=Message.Create(Handle,0x317,scratch.Dc,0xE);base.WndProc(ref print);
    }
    private bool _tracking,_verticalTrack;
    private int _trackOrigin,_trackLength,_thumbLength,_grabOffset,_scrollMinimum,_scrollMaximum;

    private bool HandlePointer(ref Message message)
    {
        if(_tracking&&message.Msg==0x215){_tracking=false;return false;}
        if(_tracking&&message.Msg is 0x1F or 0x5 or 0x18){StopTracking();return false;}
        if(_tracking&&message.Msg is 0x200 or 0xA0 or 0x202 or 0xA2)
        {
            MoveThumb();if(message.Msg is 0x202 or 0xA2){if(_nativePopup)_tracking=false;else StopTracking();}message.Result=0;return true;
        }
        if(!_control.Enabled||!_nativePopup&&_control is not (ScrollableControl or ScrollBar or ListBox))return false;
        if(message.Msg==0xA0&&(int)message.WParam is 6 or 7){message.Result=0;return true;}
        if(_control is ScrollBar&&message.Msg is 0x200 or 0x2A3){message.Result=0;return true;}
        var standalone=_control is ScrollBar;
        var popupDown=_nativePopup&&message.Msg==0x201; // An open combo already owns mouse capture.
        if(!(popupDown||standalone&&message.Msg==0x201||!standalone&&message.Msg==0xA1&&(int)message.WParam is 6 or 7))return false;
        _verticalTrack=standalone?_control is VScrollBar:popupDown||(int)message.WParam==7;
        var bar=new ScrollInfo{Size=(uint)Marshal.SizeOf<ScrollInfo>(),State=new uint[6]};
        var range=new NativeScrollInfo{Size=(uint)Marshal.SizeOf<NativeScrollInfo>(),Mask=7};
        if(!GetScrollBarInfo(Handle,standalone?-4:_verticalTrack?-5:-6,ref bar)||
            !GetScrollInfo(Handle,standalone?2:_verticalTrack?1:0,ref range)||(bar.State[0]&0x18000)!=0||!GetCursorPos(out var point))return false;
        if(popupDown&&!Rectangle.FromLTRB(bar.Bounds.Left,bar.Bounds.Top,bar.Bounds.Right,bar.Bounds.Bottom).Contains(point))return false;
        _trackOrigin=(_verticalTrack?bar.Bounds.Top:bar.Bounds.Left)+bar.Button;
        _trackLength=(_verticalTrack?bar.Bounds.Bottom-bar.Bounds.Top:bar.Bounds.Right-bar.Bounds.Left)-2*bar.Button;
        _thumbLength=Math.Max(1,bar.ThumbBottom-bar.ThumbTop);
        var relative=(_verticalTrack?point.Y-bar.Bounds.Top:point.X-bar.Bounds.Left);
        _grabOffset=relative>=bar.ThumbTop&&relative<=bar.ThumbBottom?relative-bar.ThumbTop:_thumbLength/2;
        _scrollMinimum=range.Minimum;_scrollMaximum=Math.Max(range.Minimum,range.Maximum-(int)range.Page+1);
        _tracking=true;if(GetCapture()!=Handle)SetCapture(Handle);MoveThumb();message.Result=0;return true;
    }
    private void MoveThumb()
    {
        if(!GetCursorPos(out var point))return;
        var fraction=Math.Clamp(((_verticalTrack?point.Y:point.X)-_trackOrigin-_grabOffset)/(double)Math.Max(1,_trackLength-_thumbLength),0,1);
        var value=_scrollMinimum+(int)Math.Round(fraction*(_scrollMaximum-_scrollMinimum));
        // Keep the platform scroll range and accessibility provider. Bypassing
        // DefWindowProc's modal thumb loop prevents its classic artwork flashes.
        if(_nativePopup)
        {
            // A combo owns capture/visibility while open. Keep that menu state
            // intact and update only when its first visible item changes.
            if((int)SendMessage(Handle,0x18E,0,0)!=value)SendMessage(Handle,0x197,value,0);
            return;
        }
        if(_verticalTrack&&_control is SmoothPanel smooth){smooth.ScrollTo(value);return;}
        UpdateScroll(_control,()=>
        {
            if(_control is ScrollBar scrollbar)scrollbar.Value=Math.Clamp(value,scrollbar.Minimum,Math.Max(scrollbar.Minimum,scrollbar.Maximum-scrollbar.LargeChange+1));
            else if(_verticalTrack&&_control is ClipGallery gallery)gallery.ScrollTo(value);
            else if(_verticalTrack&&_control is ListBox list)list.TopIndex=Math.Clamp(value,0,Math.Max(0,list.Items.Count-1));
            else if(_control is ScrollableControl scroll)
            {
                var current=scroll.AutoScrollPosition;
                scroll.AutoScrollPosition=_verticalTrack?new(-current.X,value):new(value,-current.Y);
            }
        });
    }
    private void StopTracking(){if(!_tracking)return;_tracking=false;if(GetCapture()==Handle)ReleaseCapture();}
}
