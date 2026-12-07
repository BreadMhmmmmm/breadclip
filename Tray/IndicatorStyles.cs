using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

internal sealed record IndicatorStylePreset(string Name, IndicatorVisual Visual, IndicatorShape Shape, int Background, int Accent, int Dot, int Opacity, bool Wave = true)
{
    internal AppearancePreferences Apply(AppearancePreferences p) => p with { IndicatorVisual=Visual,IndicatorShape=Shape,IndicatorBackground=Background,IndicatorAccent=Accent,IndicatorStatus=Dot,IndicatorOpacity=Opacity,IndicatorWaveform=Wave };
    internal bool Matches(AppearancePreferences p) => Apply(p)==p;
    internal static readonly IndicatorStylePreset[] All =
    [new("Toast edge",IndicatorVisual.Classic,IndicatorShape.EdgeTab,0x080808,0xE2B36F,0x48D17A,60),
     new("Invert screen",IndicatorVisual.Inverted,IndicatorShape.EdgeTab,0xF7F7F7,0x101010,0x101010,100),
     new("Pixel arcade",IndicatorVisual.Pixel,IndicatorShape.EdgeTab,0x080B14,0xACFF87,0xFFB76B,100),
     new("Minimal",IndicatorVisual.Minimal,IndicatorShape.Pill,0x101112,0xFFFFFF,0xFFFFFF,85),
     new("Solid black",IndicatorVisual.Classic,IndicatorShape.EdgeTab,0x000000,0xE2B36F,0x48D17A,100),
     new("Solid light",IndicatorVisual.Minimal,IndicatorShape.Pill,0xF5F1E9,0x27231D,0x27231D,100),
     new("Neon pixels",IndicatorVisual.Pixel,IndicatorShape.Pill,0x140A22,0xE4A1FF,0x68E9FF,100),
     new("Quiet dot",IndicatorVisual.Minimal,IndicatorShape.Pill,0x000000,0xFFFFFF,0xFFFFFF,100,false),
     new("Glass whisper",IndicatorVisual.Minimal,IndicatorShape.EdgeTab,0x12151C,0xDCE6F2,0x32C478,50),
     new("Pure dot",IndicatorVisual.Minimal,IndicatorShape.Pill,0x0E1014,0xFFFFFF,0xFFFFFF,75,false),
     new("Paper edge",IndicatorVisual.Minimal,IndicatorShape.EdgeTab,0xF6F2EA,0x2B2722,0x1F8A5B,95),
     new("Emerald pulse",IndicatorVisual.Classic,IndicatorShape.Pill,0x0A1A14,0x4CE29B,0x32C478,88),
     new("Cyber grid",IndicatorVisual.Pixel,IndicatorShape.EdgeTab,0x0B0F24,0x5CE1E6,0xFF6EC7,100),
     new("Sunset bar",IndicatorVisual.Classic,IndicatorShape.Pill,0x1E120D,0xFFB86C,0xFF7B54,90),
     new("Midnight frost",IndicatorVisual.Classic,IndicatorShape.EdgeTab,0x0C1524,0xA8D4FF,0x62E6C5,80),
     new("Stealth ghost",IndicatorVisual.Minimal,IndicatorShape.EdgeTab,0x090B0E,0xDCE2EA,0xDCE2EA,35,false)];
}

internal static class IndicatorPreview
{
    internal static Color Inverse(Color c) => Color.FromArgb(255-c.R,255-c.G,255-c.B);
    internal static void Draw(Graphics g, Rectangle box, AppearancePreferences p)
    {
        var state=g.Save();g.SmoothingMode=p.IndicatorVisual==IndicatorVisual.Pixel?SmoothingMode.None:SmoothingMode.AntiAlias;
        using var shape=IndicatorGeometry.Shape(box,p.IndicatorShape,p.IndicatorVisual);
        if(p.IndicatorVisual==IndicatorVisual.Inverted)
        {
            using var gradient=new LinearGradientBrush(box,Inverse(Color.FromArgb(28,40,57)),Inverse(Color.FromArgb(235,208,156)),0f);
            g.FillPath(gradient,shape);
        }
        else { using var fill=new SolidBrush(Color.FromArgb((int)Math.Round(p.IndicatorOpacity*2.55),AppearancePreferences.Colour(p.IndicatorBackground)));g.FillPath(fill,shape); }
        var color=p.IndicatorVisual==IndicatorVisual.Inverted?Color.FromArgb(18,18,18):AppearancePreferences.Colour(p.IndicatorAccent);
        var dotColor=p.IndicatorVisual==IndicatorVisual.Inverted?color:AppearancePreferences.Colour(p.IndicatorStatus);
        using var dot=new SolidBrush(dotColor);var dotBox=new Rectangle(box.Left+12,box.Top+box.Height/2-3,6,6);
        if(p.IndicatorVisual==IndicatorVisual.Pixel)g.FillRectangle(dot,dotBox);else g.FillEllipse(dot,dotBox);
        if(p.IndicatorVisual==IndicatorVisual.Inverted){using var rim=new Pen(Color.White,1);g.DrawEllipse(rim,dotBox);}
        if(p.IndicatorWaveform)
        {
            using var pen=new Pen(color,p.IndicatorVisual==IndicatorVisual.Pixel?2:1.6f);
            var points=Enumerable.Range(0,13).Select(i=>new PointF(box.Left+34+i*(box.Width-49)/12f,box.Top+box.Height/2+(i%2==0?-1:1)*(i%3+1)*(p.IndicatorVisual==IndicatorVisual.Minimal?.45f:1))).ToArray();
            if(p.IndicatorVisual==IndicatorVisual.Inverted){using var halo=new Pen(Color.White,3.2f);g.DrawCurve(halo,points,.4f);}
            if(p.IndicatorVisual==IndicatorVisual.Pixel)g.DrawLines(pen,points);else g.DrawCurve(pen,points,.4f);
        }
        g.Restore(state);
    }
}

// A small, reusable screen sample, only for the explicitly selected invert style.
// The overlay is capture-excluded before sampling; no image is persisted.
internal sealed class InvertedIndicatorBackdrop : IDisposable
{
    private Bitmap? _image;
    private long _sampled;
    private byte[] _pixels=[];
    private bool _valid;
    private Rectangle _screen;
    internal Color Average { get; private set; } = Color.White;
    internal Bitmap? Sample(Rectangle screen, bool excluded, Rectangle region)
    {
        if(!excluded||screen.Width<1||screen.Height<1)return null;
        if(_screen==screen && _image?.Size==screen.Size && System.Diagnostics.Stopwatch.GetElapsedTime(_sampled).TotalMilliseconds<125)return _valid?_image:null;
        _sampled=System.Diagnostics.Stopwatch.GetTimestamp();_screen=screen;
        if(_image?.Size!=screen.Size){_image?.Dispose();_image=new Bitmap(screen.Width,screen.Height,PixelFormat.Format32bppRgb);}
        _valid=false;
        try
        {
            using(var g=Graphics.FromImage(_image))g.CopyFromScreen(screen.Location,Point.Empty,screen.Size,CopyPixelOperation.SourceCopy);
            var bits=_image.LockBits(new(Point.Empty,_image.Size),ImageLockMode.ReadWrite,PixelFormat.Format32bppRgb);
            long red=0,green=0,blue=0,count=0;
            try
            {
                if(_pixels.Length!=bits.Stride*bits.Height)_pixels=new byte[bits.Stride*bits.Height];var bytes=_pixels;Marshal.Copy(bits.Scan0,bytes,0,bytes.Length);
                for(var y=0;y<bits.Height;y++)for(var x=0;x<bits.Width;x++)
                {var i=y*bits.Stride+x*4;bytes[i]=(byte)(255-bytes[i]);bytes[i+1]=(byte)(255-bytes[i+1]);bytes[i+2]=(byte)(255-bytes[i+2]);if(region.Contains(x,y)){red+=bytes[i+2];green+=bytes[i+1];blue+=bytes[i];count++;}}
                Marshal.Copy(bytes,0,bits.Scan0,bytes.Length);Average=count>0?Color.FromArgb((int)(red/count),(int)(green/count),(int)(blue/count)):Color.White;_valid=true;
            }
            finally{_image.UnlockBits(bits);}
            return _image;
        }
        catch(Exception e) when(e is System.ComponentModel.Win32Exception or ExternalException or ArgumentException){Average=Color.White;return null;}
    }
    public void Dispose(){_image?.Dispose();_image=null;_valid=false;_pixels=[];Average=Color.White;}
}

internal class IndicatorPresetButton : Button
{
    private readonly string label;
    private readonly Func<AppearancePreferences,AppearancePreferences> apply;
    private readonly Func<AppearancePreferences,bool> matches;
    internal IndicatorPresetButton(string name,Func<AppearancePreferences,AppearancePreferences> transform,Func<AppearancePreferences,bool> selected)
    {label=name;apply=transform;matches=selected;DoubleBuffered=true;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);}
    private bool _selected;
    private AppearancePreferences _preview=new();
    private Bitmap? _raster;
    private (Size Size, int Dpi, Color Canvas, Color Surface, Color Border, Color Text, bool Selected, bool Focused, bool FocusCues) _rasterKey;
    internal void Set(AppearancePreferences value)
    {
        _selected = matches(value); _preview = apply(value);
        _raster?.Dispose(); _raster = null; Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 4 || Height < 4) return;
        var key = (Size, DeviceDpi, BackColor, WindowTheme.Surface, WindowTheme.Border, WindowTheme.Text, _selected, Focused, ShowFocusCues);
        if (_raster is null || _rasterKey != key)
        {
            _raster?.Dispose();
            _raster = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            _raster.SetResolution(DeviceDpi, DeviceDpi);
            using var painter = Graphics.FromImage(_raster);
            PaintTile(painter);
            _rasterKey = key;
        }
        e.Graphics.DrawImageUnscaled(_raster, Point.Empty);
    }
    private void PaintTile(Graphics g)
    {
        WindowTheme.PaintCanvas(g,this,BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        using var shape=WindowTheme.Round(new RectangleF(1,1,Width-3,Height-3),10);using var fill=new SolidBrush(WindowTheme.Surface);
        using var edge=new Pen(_selected||Focused?WindowTheme.AccentSelected:WindowTheme.Border,_selected?2:1);g.FillPath(fill,shape);g.DrawPath(edge,shape);
        var preview=new Rectangle(12,10,Width-24,Math.Min(34,Height-48));IndicatorPreview.Draw(g,preview,_preview);
        WindowTheme.DrawText(g,label,Font,new(6,preview.Bottom+5,Width-12,24),WindowTheme.Text,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-5,-5));
    }
    protected override void OnVisibleChanged(EventArgs e)
    {
        if (!Visible) { _raster?.Dispose(); _raster = null; }
        base.OnVisibleChanged(e);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) _raster?.Dispose();
        base.Dispose(disposing);
    }

}
