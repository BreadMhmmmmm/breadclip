namespace InstantReplay.Tray;

internal sealed class ShareOutputSummary : GlassPanel
{
    private long? _bytes;
    private double? _sizeFraction;
    private bool _estimated;
    private string _profile="";
    private readonly Font _valueFont=new(UiFonts.Family,10,FontStyle.Bold);
    internal ShareOutputSummary(){Name="ShareOutputSummary";AccessibleRole=AccessibleRole.StaticText;}
    internal void SetSizeEstimate(long? bytes,long maximum,bool estimated=true)
    {
        _bytes=bytes;_estimated=estimated;
        _sizeFraction=bytes is {} value&&maximum>0?Math.Clamp(value/(double)maximum,0,1):null;
        UpdateDescription();Invalidate();
    }
    internal void SetProfile(string profile)
    {
        if(_profile==profile)return;
        _profile=profile;UpdateDescription();Invalidate();
    }
    private string SizeText=>_bytes is {} bytes?$"{(_estimated?"≈ ":"")}{bytes/1_000_000d:0.#} MB":"— MB";
    private void UpdateDescription()=>AccessibleName=$"File size {SizeText}. {_profile}";
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var graphics=e.Graphics;
        var scale=DeviceDpi/96f;
        int Px(int value)=>(int)Math.Round(value*scale);
        using var edge=new Pen(WindowTheme.BorderHover);
        graphics.DrawLine(edge,0,Px(5),0,Height-Px(5));
        var left=Px(12);var width=Math.Max(1,Width-left-Px(3));
        var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
        if(Width<Px(180))
        {
            WindowTheme.DrawText(graphics,"File size",Font,new(left,0,width,Px(17)),WindowTheme.Secondary,flags);
            WindowTheme.DrawText(graphics,SizeText,_valueFont,new(left,Px(16),width,Px(20)),WindowTheme.Text,flags);
            WindowTheme.DrawText(graphics,_profile,Font,new(left,Px(35),width,Px(17)),WindowTheme.Secondary,flags);
        }
        else
        {
            WindowTheme.DrawText(graphics,"File size",Font,new(left,Px(2),width/2,Px(22)),WindowTheme.Secondary,flags);
            WindowTheme.DrawText(graphics,SizeText,_valueFont,new(left+width/2,Px(2),width-width/2,Px(22)),WindowTheme.Text,flags|TextFormatFlags.Right);
            WindowTheme.DrawText(graphics,_profile,Font,new(left,Px(25),width,Px(19)),WindowTheme.Secondary,flags);
        }
        var trackBounds=new Rectangle(left,Height-Px(9),width,Px(5));
        using var track=WindowTheme.Round(trackBounds,Px(2));
        using var muted=new SolidBrush(WindowTheme.Border);graphics.FillPath(muted,track);
        if(_sizeFraction is >0 and {} fraction)
        {
            trackBounds.Width=Math.Max(1,(int)Math.Round(width*fraction));
            using var bar=WindowTheme.Round(trackBounds,Px(2));
            using var active=new SolidBrush(EditorTrackColors.OnSurface(Color.FromArgb(166,194,146)));
            graphics.FillPath(active,bar);
        }
    }
    protected override void Dispose(bool disposing){if(disposing)_valueFont.Dispose();base.Dispose(disposing);}
}
