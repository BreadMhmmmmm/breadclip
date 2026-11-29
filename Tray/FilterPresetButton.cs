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
    internal bool QuickApply { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool BareThumbnail { get; set; }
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
        var bounds=new Rectangle(1,1,Math.Max(1,Width-3),Math.Max(1,Height-(BareThumbnail?25:3)));using var shape=WindowTheme.Round(bounds,9);using var fill=new SolidBrush(WindowTheme.Raised);g.FillPath(fill,shape);
        if(_thumbnail is{} thumb){var state=g.Save();g.SetClip(shape);g.DrawImage(thumb,new Rectangle(1,1,Width-3,Height-24));g.Restore(state);}
        WindowTheme.DrawText(g,title,Font,new(2,Height-23,Width-4,21),WindowTheme.Text,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        using var border=new Pen(Selected?EditorTrackColors.OnSurface(AccentTint):Focused?WindowTheme.Text:WindowTheme.Border,Selected?2:1);g.DrawPath(border,shape);
    }
    protected override void Dispose(bool disposing){if(disposing)_thumbnail?.Dispose();base.Dispose(disposing);}
}
