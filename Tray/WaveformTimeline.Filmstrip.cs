using System.Drawing.Imaging;
using InstantReplay.Poc.Diagnostics;

namespace InstantReplay.Tray;

internal sealed partial class WaveformTimeline
{
    private Bitmap[] _filmstrip=[],_filmTiles=[];
    private int _filmTileHeight;
    private readonly UiMotion _filmMotion=new();
    private double _filmOpacity=1;
    private bool _filmPresented;
    internal void RevealFilmstrip(){if(_filmPresented)return;_filmPresented=true;if(_filmstrip.Length>0)FadeFilmstrip();}
    private void FadeFilmstrip()=>_filmMotion.Start(MotionTokens.DisclosureMs,t=>{_filmOpacity=t;Invalidate(new Rectangle(0,28,Width,VideoHeight));});
    internal void SetFilmstrip(IReadOnlyList<ClipThumbnail> frames)
    {
        var images=new List<Bitmap>();
        try
        {
            foreach(var frame in frames)
            {
                var image=new Bitmap(frame.Width,frame.Height,PixelFormat.Format32bppRgb);images.Add(image);
                var data=image.LockBits(new(Point.Empty,image.Size),ImageLockMode.WriteOnly,image.PixelFormat);
                try{for(var y=0;y<frame.Height;y++)System.Runtime.InteropServices.Marshal.Copy(frame.Bgra,y*frame.Width*4,data.Scan0+y*data.Stride,frame.Width*4);}finally{image.UnlockBits(data);}
            }
            ClearFilmstrip();_filmstrip=images.ToArray();images.Clear();_filmOpacity=0;if(_filmPresented)FadeFilmstrip();
        }
        finally{foreach(var image in images)image.Dispose();}
    }
    private void EnsureFilmTiles(int width,int height)
    {
        if(_filmTileHeight==height&&_filmTiles.Length==_filmstrip.Length)return;
        foreach(var tile in _filmTiles)tile.Dispose();_filmTiles=[];_filmTileHeight=0;
        var tiles=new List<Bitmap>();
        try
        {
            foreach(var frame in _filmstrip)
            {
                var tile=new Bitmap(width,height,PixelFormat.Format32bppPArgb);tiles.Add(tile);
                using var graphics=Graphics.FromImage(tile);
                graphics.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Default;
                graphics.DrawImage(frame,new Rectangle(0,0,width,height),0,0,frame.Width,frame.Height,GraphicsUnit.Pixel);
            }
            _filmTiles=tiles.ToArray();_filmTileHeight=height;tiles.Clear();
        }
        finally{foreach(var tile in tiles)tile.Dispose();}
    }
    private void PaintFilmstrip(Graphics graphics,Rectangle area)
    {
        if(_filmstrip.Length==0)return;
        var height=Math.Max(1,VideoHeight-6);var tileWidth=Math.Max(62,(int)Math.Round(height*16d/9));
        var dragging = FindForm() is RecorderWindow { IsDragResizing: true };
        if (!(dragging && _filmTiles.Length > 0)) EnsureFilmTiles(tileWidth,height);
        var state=graphics.Save();
        graphics.SetClip(new Rectangle(area.Left,RulerHeight+3,area.Width,height),System.Drawing.Drawing2D.CombineMode.Intersect);
        using var trackEdge = WindowTheme.Round(new RectangleF(area.Left, RulerHeight + 3, area.Width, height), 5);
        graphics.SetClip(trackEdge, System.Drawing.Drawing2D.CombineMode.Intersect);
        var offset=(int)Math.Round(8*(1-_filmOpacity));
        using var attributes=new ImageAttributes();attributes.SetColorMatrix(new ColorMatrix{Matrix33=(float)_filmOpacity});
        for(var x=area.Left;x<area.Right;x+=tileWidth)
        {
            var seconds=TimeAt(x);var image=_filmTiles[Math.Clamp((int)(seconds/Math.Max(.001,_duration)*_filmTiles.Length),0,_filmTiles.Length-1)];
            if(_filmOpacity>=1 && image.Width==tileWidth && image.Height==height)graphics.DrawImageUnscaled(image,x,RulerHeight+3);
            else if(_filmOpacity>=1)graphics.DrawImage(image,new Rectangle(x,RulerHeight+3,tileWidth,height),0,0,image.Width,image.Height,GraphicsUnit.Pixel);
            else graphics.DrawImage(image,new Rectangle(x,RulerHeight+3-offset,tileWidth,height),0,0,image.Width,image.Height,GraphicsUnit.Pixel,attributes);
        }
        graphics.Restore(state);
    }
    private void ClearFilmstrip(){_filmMotion.Stop();_filmOpacity=1;foreach(var image in _filmstrip)image.Dispose();foreach(var tile in _filmTiles)tile.Dispose();_filmstrip=_filmTiles=[];_filmTileHeight=0;}
    protected override void Dispose(bool disposing){if(disposing){_filmMotion.Dispose();StopDragFrames();CloseVolumePopup();ClearFilmstrip();_effectIconFont.Dispose();_sourceNameFont.Dispose();}base.Dispose(disposing);}
}
