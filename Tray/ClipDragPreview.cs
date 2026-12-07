using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

// Source-owned feedback stays visible over windows that do not implement the
// shell drag-image helper. It never receives input or accepts a file drop.
internal sealed class ClipDragPreview : NativeWindow, IDisposable
{
    [StructLayout(LayoutKind.Sequential,Pack=1)]private struct Blend{public byte Operation,Flags,Alpha,Format;}
    [DllImport("user32.dll",SetLastError=true)]private static extern bool UpdateLayeredWindow(nint window,nint destinationDc,ref Point position,ref Size size,nint sourceDc,ref Point source,uint key,ref Blend blend,uint flags);
    [DllImport("user32.dll", EntryPoint = "UpdateLayeredWindow")]
    private static extern bool MoveLayeredWindow(nint window, nint dc, ref Point position,
        nint size, nint sourceDc, nint source, uint key, nint blend, uint flags);
    [DllImport("user32.dll")]private static extern bool ShowWindow(nint window,int command);
    [DllImport("user32.dll")]private static extern bool SetWindowPos(nint window,nint after,int x,int y,int width,int height,uint flags);
    private readonly TransitionSurface _surface;
    private readonly UiFrameClock _frames = UiFrameClock.Current;
    private Point? _position;
    private bool _disposed;
    private Form? _owner;
    private readonly Point? _anchor;
    internal ClipDragPreview(Bitmap thumbnail,Form? owner,Point? anchor=null)
    {
        _anchor=anchor;
        _surface=new(thumbnail.Width,thumbnail.Height,premultipliedAlpha:true);
        try
        {
            _owner = owner;
            if (_owner is not null) _owner.FormClosed += OwnerClosed;
            using(var g=Graphics.FromImage(_surface.Image))
            {g.CompositingMode=CompositingMode.SourceCopy;g.Clear(Color.Transparent);g.DrawImageUnscaled(thumbnail,Point.Empty);g.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);}
            CreateHandle(new CreateParams{Caption="Bread Clip drag preview",Parent=owner?.Handle??0,Style=unchecked((int)0x80000000),ExStyle=0x080800A8,Width=thumbnail.Width,Height=thumbnail.Height});
            var position=PointerPosition();var size=thumbnail.Size;var source=Point.Empty;var blend=new Blend{Alpha=255,Format=1};
            if(!UpdateLayeredWindow(Handle,0,ref position,ref size,_surface.Dc,ref source,0,ref blend,2))throw new Win32Exception(Marshal.GetLastWin32Error());
            ShowWindow(Handle,4);FollowPointer();_frames.Subscribe(FollowPointer, interactive: true);
        }
        catch{Dispose();throw;}
    }
    internal static Bitmap CreateThumbnail(Bitmap? thumbnail)
    {
        var image = new Bitmap(192,118,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(image);g.Clear(Color.Transparent);g.SmoothingMode=SmoothingMode.AntiAlias;
        using var shape=WindowTheme.Round(new Rectangle(1,1,190,116),10);g.SetClip(shape);
        using(var fill=new SolidBrush(WindowTheme.Surface))g.FillRectangle(fill,0,0,192,118);
        if(thumbnail is not null)
        {
            var ratio=Math.Min(188d/thumbnail.Width,106d/thumbnail.Height);
            var width=(int)(thumbnail.Width*ratio);var height=(int)(thumbnail.Height*ratio);
            g.DrawImage(thumbnail,new Rectangle((192-width)/2,(118-height)/2,width,height));
        }
        else AppIcons.Draw(g,"\uE714",new Rectangle(72,24,48,48),WindowTheme.Text);
        g.ResetClip();using var edge=new Pen(WindowTheme.Accent,2);g.DrawPath(edge,shape);
        return image;
    }
    private Point PointerPosition()
    {
        var point=Cursor.Position;if(_anchor is {} held)return new(point.X-held.X,point.Y-held.Y);var screen=Screen.FromPoint(point).Bounds;
        var x = point.X - 18 - _surface.Width;
        var y = point.Y - 18 - _surface.Height;
        if (x < screen.Left) x = point.X + 18;
        if (y < screen.Top) y = point.Y + 18;
        return new(Math.Max(screen.Left,x),Math.Max(screen.Top,y));
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct CursorInfo { internal int Size, Flags; internal nint Cursor; internal Point Position; }
    [DllImport("user32.dll")] private static extern bool GetCursorInfo(ref CursorInfo info);
    [DllImport("user32.dll")] private static extern nint SetCursor(nint cursor);

    private static void RestoreArrowIfNeeded()
    {
        var info = new CursorInfo { Size = Marshal.SizeOf<CursorInfo>() };
        if (GetCursorInfo(ref info) && info.Cursor != Cursors.Arrow.Handle) SetArrow();
    }

    internal static void SetArrow() => SetCursor(Cursors.Arrow.Handle);
    internal static void UseArrow(GiveFeedbackEventArgs args)
    {
        args.UseDefaultCursors = false;
        SetArrow();
    }

    internal void FollowPointer()
    {
        if(_disposed||Handle==0)return;
        if (_owner?.Bounds.Contains(Cursor.Position) == true) RestoreArrowIfNeeded();
        var at=PointerPosition();
        if (_position == at) return;
        // Move the cached layered surface without asking the source window to repaint.
        if (!MoveLayeredWindow(Handle, 0, ref at, 0, 0, 0, 0, 0, 0))
            SetWindowPos(Handle, 0, at.X, at.Y, 0, 0, 0x215);
        _position = at;
    }
    protected override void WndProc(ref Message message)
    {
        if(message.Msg==0x84){message.Result=-1;return;}
        if(message.Msg==0x21){message.Result=3;return;}
        base.WndProc(ref message);
    }
    private void OwnerClosed(object? sender, FormClosedEventArgs e) => Dispose();
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_owner is not null) _owner.FormClosed -= OwnerClosed;
        _owner = null;
        _frames.Unsubscribe(FollowPointer);
        try { if (Handle != 0) DestroyHandle(); }
        finally { _surface.Dispose(); }
    }
}
