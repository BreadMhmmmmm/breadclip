using System.Drawing.Imaging;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed class FilterPresetButton(VideoFilter filter,string title):Button
{
    private Bitmap? _thumbnail;
    private bool _selected;
    internal VideoFilter Filter=>filter;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color AccentTint {get;set;}=Color.FromArgb(139,193,224);
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Selected{get=>_selected;set{if(_selected==value)return;_selected=value;AccessibleDescription=value?"Selected filter":"Apply this filter";Invalidate();}}
    internal void SetThumbnail(ClipThumbnail source)
    {
        var pixels=source.Bgra.ToArray();var colour=FilterColour.For(filter,1);
        static byte Byte(double value)=>(byte)Math.Clamp((int)Math.Round(value*255),0,255);
        for(var i=0;i<pixels.Length;i+=4)
        {
            var r=pixels[i+2]/255d;var g=pixels[i+1]/255d;var b=pixels[i]/255d;
            var y=.2126*r+.7152*g+.0722*b;var u=(b-y)/1.8556*colour.Saturation+colour.U;var v=(r-y)/1.5748*colour.Saturation+colour.V;
            y=(y-.5)*colour.Contrast+.5+colour.Brightness;
            pixels[i]=Byte(y+1.8556*u);pixels[i+1]=Byte(y-.1873*u-.4681*v);pixels[i+2]=Byte(y+1.5748*v);pixels[i+3]=255;
        }
        var bitmap=new Bitmap(source.Width,source.Height,PixelFormat.Format32bppArgb);var data=bitmap.LockBits(new(Point.Empty,bitmap.Size),ImageLockMode.WriteOnly,bitmap.PixelFormat);
        try{for(var y=0;y<source.Height;y++)System.Runtime.InteropServices.Marshal.Copy(pixels,y*source.Width*4,data.Scan0+y*data.Stride,source.Width*4);}finally{bitmap.UnlockBits(data);}
        _thumbnail?.Dispose();_thumbnail=bitmap;Invalidate();
    }
    protected override Size DefaultSize=>new(96,72);
    protected override void OnCreateControl(){Text=title;AccessibleName=title+" video filter";base.OnCreateControl();}
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;WindowTheme.PaintCanvas(g,this,Parent?.BackColor??WindowTheme.Surface);g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var scale=DeviceDpi/96f;var bounds=new RectangleF(1.5f*scale,1.5f*scale,Math.Max(1,Width-4*scale),Math.Max(1,Height-4*scale));
        using var shape=WindowTheme.Round(bounds,12*scale);using var fill=new SolidBrush(WindowTheme.Raised);g.FillPath(fill,shape);
        var label=Font.Height+(int)(10*scale);var state=g.Save();g.SetClip(shape,System.Drawing.Drawing2D.CombineMode.Intersect);
        if(_thumbnail is{} thumb)
        {
            // Fill the tile without stretching the picture.
            var ratio=Math.Max(bounds.Width/thumb.Width,bounds.Height/thumb.Height);var width=thumb.Width*ratio;var height=thumb.Height*ratio;
            g.DrawImage(thumb,new RectangleF(bounds.X+(bounds.Width-width)/2,bounds.Y+(bounds.Height-height)/2,width,height));
            var shade=new RectangleF(0,Height-label*1.7f,Width,label*1.7f+1);using var dark=new System.Drawing.Drawing2D.LinearGradientBrush(shade,Color.Transparent,Color.FromArgb(190,0,0,0),90f);g.FillRectangle(dark,shade);
        }
        g.Restore(state);
        WindowTheme.DrawText(g,title,Font,new((int)(11*scale),Height-label-(int)(2*scale),Math.Max(1,Width-(int)(16*scale)),label),_thumbnail is null?WindowTheme.Text:Color.White,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis,transparentSurface:true);
        using var border=new Pen(Selected?EditorTrackColors.OnSurface(AccentTint):Focused&&ShowFocusCues?WindowTheme.Text:WindowTheme.Border,(Selected?3:1)*scale);g.DrawPath(border,shape);
    }
    protected override void Dispose(bool disposing){if(disposing)_thumbnail?.Dispose();base.Dispose(disposing);}
}
