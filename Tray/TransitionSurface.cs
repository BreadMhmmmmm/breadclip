using System.ComponentModel;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

// One DIB backs both GDI capture/blits and GDI+ panel composition. No per-frame
// image conversion or duplicate native copy of the full-window snapshot.
internal sealed class TransitionSurface : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] private struct BitmapInfo
    { public uint Size; public int Width,Height; public ushort Planes,Bits; public uint Compression,ImageSize; public int X,Y; public uint Used,Important; }
    [DllImport("gdi32.dll",SetLastError=true)] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll",SetLastError=true)] private static extern nint CreateDIBSection(nint dc,ref BitmapInfo info,uint usage,out nint bits,nint section,uint offset);
    [DllImport("gdi32.dll",SetLastError=true)] private static extern nint SelectObject(nint dc,nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(nint target,int x,int y,int width,int height,nint source,int sx,int sy,uint operation);
    [DllImport("gdi32.dll")] private static extern bool StretchBlt(nint target,int x,int y,int width,int height,nint source,int sx,int sy,int sourceWidth,int sourceHeight,uint operation);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(nint dc,int mode);
    [DllImport("gdi32.dll")] private static extern int SaveDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool RestoreDC(nint dc,int saved);
    [DllImport("gdi32.dll")] private static extern int SelectClipRgn(nint dc,nint region);
    [DllImport("gdi32.dll")] private static extern int ExtSelectClipRgn(nint dc,nint region,int mode);
    [DllImport("msimg32.dll")] private static extern bool AlphaBlend(nint target,int x,int y,int width,int height,nint source,int sx,int sy,int sourceWidth,int sourceHeight,uint blend);
    [StructLayout(LayoutKind.Sequential)] private struct LayerBlend { public byte Operation,Flags,Alpha,Format; }
    [DllImport("user32.dll",SetLastError=true)] private static extern bool UpdateLayeredWindow(nint window,nint destinationDc,ref Point destination,ref Size size,nint sourceDc,ref Point source,uint key,ref LayerBlend blend,uint flags);
    private nint _bitmap,_previous;
    internal nint Dc { get; private set; }
    internal nint Bits { get; private set; }
    internal Bitmap Image { get; private set; } = null!;
    internal int Width => Image.Width;
    internal int Height => Image.Height;
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window,uint command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window,out NativeRect rectangle);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window,nint dc);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window,int attribute,out int value,int bytes);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window,int attribute,out NativeRect value,int bytes);
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left,Top,Right,Bottom; }
    internal static Rectangle VisibleWindowBounds(Form window)
    {
        if(DwmGetWindowAttribute(window.Handle,9,out NativeRect frame,Marshal.SizeOf<NativeRect>())==0)
        {
            var bounds=Rectangle.FromLTRB(frame.Left,frame.Top,frame.Right,frame.Bottom);
            if(bounds.Width>0&&bounds.Height>0&&window.Bounds.Contains(bounds))return bounds;
        }
        return window.Bounds;
    }
    // The outgoing page is already on screen. Copy those exact pixels instead
    // of asking every child HWND to repaint synchronously. Occlusion/offscreen
    // cases use the normal native control snapshot, never another app's pixels.
    [DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(nint window,out uint affinity);
    internal static TransitionSurface? CaptureVisible(Control control, nint ownedCover = default) => CaptureVisible(control, control.RectangleToScreen(control.ClientRectangle), ownedCover);
    internal static TransitionSurface? CaptureVisible(Control control, Rectangle bounds, nint ownedCover = default)
    {
        if (!control.Visible || !control.IsHandleCreated || control.ClientSize.Width<1 || control.ClientSize.Height<1 ||
            (long)control.Width*control.Height>16_777_216) return null;
        if (control.FindForm() is not { Visible:true, WindowState:not FormWindowState.Minimized } owner) return null;
        if (!SystemInformation.VirtualScreen.Contains(bounds)) return null;
        for(var above=GetWindow(owner.Handle,3);above!=0;above=GetWindow(above,3))
        {
            if (above == ownedCover || SelectionGlide.Owns(above)) continue;
            // A window hidden from capture, such as the recording tab, is not in the picture.
            if (GetWindowDisplayAffinity(above,out var affinity) && affinity==0x11) continue;
            if (!IsWindowVisible(above) || DwmGetWindowAttribute(above,14,out int cloaked,4)==0 && cloaked!=0) continue;
            if(GetWindowRect(above,out var r) && bounds.IntersectsWith(Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom))) return null;
        }
        var surface=new TransitionSurface(bounds.Width,bounds.Height);
        var screen=GetDC(0);
        try
        {
            if(screen!=0 && BitBlt(surface.Dc,0,0,bounds.Width,bounds.Height,screen,bounds.X,bounds.Y,0x40CC0020)) { GdiFlush(); return surface; }
            surface.Dispose(); return null;
        }
        finally { if(screen!=0)ReleaseDC(0,screen); }
    }
    internal TransitionSurface(int width,int height,bool premultipliedAlpha=false)
    {
        try
        {
            Dc=CreateCompatibleDC(0); if(Dc==0)throw new Win32Exception(Marshal.GetLastWin32Error());
            var info=new BitmapInfo { Size=(uint)Marshal.SizeOf<BitmapInfo>(),Width=width,Height=-height,Planes=1,Bits=32 };
            _bitmap=CreateDIBSection(Dc,ref info,0,out var bits,0,0); if(_bitmap==0||bits==0)throw new Win32Exception(Marshal.GetLastWin32Error());
            Bits=bits;
            _previous=SelectObject(Dc,_bitmap); if(_previous==0||_previous==new nint(-1))throw new Win32Exception(Marshal.GetLastWin32Error());
            Image=new Bitmap(width,height,checked(width*4),premultipliedAlpha?PixelFormat.Format32bppPArgb:PixelFormat.Format32bppRgb,bits);
        }
        catch { Dispose(); throw; }
    }
    internal void CopyFrom(Graphics graphics, Rectangle source)
    {
        var dc = graphics.GetHdc();
        try { BitBlt(Dc, 0, 0, source.Width, source.Height, dc, source.X, source.Y, 0x00CC0020); GdiFlush(); }
        finally { graphics.ReleaseHdc(dc); }
    }

    internal void Blit(nint target,int x,int y,int width=-1,int height=-1,int sx=0,int sy=0)
    { if(width<0)width=Width; if(height<0)height=Height; if(width>0&&height>0)BitBlt(target,x,y,width,height,Dc,sx,sy,0x00CC0020); }
    internal void PresentLayered(nint window,Point location,bool opaque=false)
    {
        var size=new Size(Width,Height);var source=Point.Empty;var blend=new LayerBlend{Alpha=255,Format=(byte)(opaque?0:1)};
        if(!UpdateLayeredWindow(window,0,ref location,ref size,Dc,ref source,0,ref blend,2))throw new Win32Exception(Marshal.GetLastWin32Error());
    }
    internal void MakeOpaqueAlpha()
    {
        var count = checked(Width * Height);
        var pixels = new int[count];
        Marshal.Copy(Bits, pixels, 0, count);
        for (var i = 0; i < pixels.Length; i++) pixels[i] |= unchecked((int)0xFF000000);
        Marshal.Copy(pixels, 0, Bits, count);
        GdiFlush();
    }

    internal bool BlendPremultiplied(Graphics graphics, Rectangle destination, Rectangle source, float opacity)
    {
        using var clip = graphics.Clip;
        var region = clip.GetHrgn(graphics);
        var target = graphics.GetHdc();
        var saved = SaveDC(target);
        try
        {
            SelectClipRgn(target, region);
            if (opacity >= 0.999f && destination.Size == source.Size)
                return BitBlt(target, destination.X, destination.Y, destination.Width, destination.Height, Dc, source.X, source.Y, 0x00CC0020);
            var alpha = (uint)Math.Clamp((int)Math.Round(opacity * 255), 0, 255);
            return AlphaBlend(target, destination.X, destination.Y, destination.Width, destination.Height,
                Dc, source.X, source.Y, source.Width, source.Height, (1u << 24) | (alpha << 16));
        }
        finally { if (saved != 0) RestoreDC(target, saved); graphics.ReleaseHdc(target); DeleteObject(region); }
    }

    // Native BitBlt that preserves the target DC's existing clip region (WM_PAINT update
    // region, WS_CLIPCHILDREN, BufferedGraphics, and WM_PRINT child rects) by intersecting
    // any non-infinite GDI+ clip via RGN_AND instead of replacing it with SelectClipRgn.
    internal bool BlitPreserveClip(Graphics graphics, Rectangle destination, Rectangle source)
    {
        nint region = 0;
        using (var clip = graphics.Clip)
        {
            if (!clip.IsInfinite(graphics)) region = clip.GetHrgn(graphics);
        }
        var target = graphics.GetHdc();
        var saved = SaveDC(target);
        try
        {
            if (region != 0) ExtSelectClipRgn(target, region, 1); // RGN_AND
            return BitBlt(target, destination.X, destination.Y, destination.Width, destination.Height, Dc, source.X, source.Y, 0x00CC0020);
        }
        finally { if (saved != 0) RestoreDC(target, saved); graphics.ReleaseHdc(target); if (region != 0) DeleteObject(region); }
    }

    // Native panel composition avoids resampling a full video viewport in GDI+
    // on every frame. Source alpha is ignored: captured HWND pixels are opaque.
    internal bool Draw(Graphics graphics,Rectangle destination,Rectangle source,float opacity,bool smooth=false)
    {
        using var clip=graphics.Clip;var region=clip.GetHrgn(graphics);var target=graphics.GetHdc();var saved=SaveDC(target);
        try
        {
            SelectClipRgn(target,region);SetStretchBltMode(target,smooth?4:3);
            if (opacity >= 1 && destination.Size == source.Size)
                return BitBlt(target, destination.X, destination.Y, destination.Width, destination.Height, Dc, source.X, source.Y, 0x00CC0020);
            return opacity>=1?StretchBlt(target,destination.X,destination.Y,destination.Width,destination.Height,Dc,source.X,source.Y,source.Width,source.Height,0x00CC0020):
                AlphaBlend(target,destination.X,destination.Y,destination.Width,destination.Height,Dc,source.X,source.Y,source.Width,source.Height,(uint)Math.Clamp((int)Math.Round(opacity*255),0,255)<<16);
        }
        finally{if(saved!=0)RestoreDC(target,saved);graphics.ReleaseHdc(target);DeleteObject(region);}
    }
    public void Dispose()
    {
        Image?.Dispose(); if(_previous!=0&&_previous!=new nint(-1))SelectObject(Dc,_previous);
        if(_bitmap!=0)DeleteObject(_bitmap); if(Dc!=0)DeleteDC(Dc); _bitmap=_previous=Dc=Bits=0;
    }
}
