namespace InstantReplay.Tray;

// How big the file will be, read at a glance: the size, its limit, and how much of it is used.
internal sealed class ShareOutputSummary : GlassPanel
{
    private long? _bytes;
    private double _fraction,_shown;
    private bool _estimated,_limited=true;
    private string _profile="",_limit="";
    private Color _tint=WindowTheme.Accent;
    private readonly Font _valueFont=new(UiFonts.Family,25,FontStyle.Bold);
    private readonly UiMotion _motion=new();
    internal ShareOutputSummary(){Name="ShareOutputSummary";AccessibleRole=AccessibleRole.StaticText;}
    internal void SetSizeEstimate(long? bytes,long maximum,bool estimated=true)
    {
        _bytes=bytes;_estimated=estimated;
        var next=bytes is {} value&&maximum>0?Math.Clamp(value/(double)maximum,0,1):0;
        if(next!=_fraction)
        {
            _fraction=next;var from=_shown;
            if(Visible&&IsHandleCreated&&UiMotion.Enabled)_motion.Start(260,t=>{_shown=from+(next-from)*t;Invalidate();},interactive:true);
            else{_motion.Stop();_shown=next;}
        }
        UpdateDescription();Invalidate();
    }
    internal void SetProfile(string profile,string limit,Color tint,bool limited)
    {
        if(_profile==profile&&_limit==limit&&_tint==tint&&_limited==limited)return;
        _profile=profile;_limit=limit;_tint=tint;_limited=limited;UpdateDescription();Invalidate();
    }
    private string SizeText=>_bytes is {} bytes?$"{bytes/1_000_000d:0.#} MB":"—";
    private void UpdateDescription()=>AccessibleName=$"File size {(_estimated?"about ":"")}{SizeText} {_limit}. {_profile}";
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var graphics=e.Graphics;graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var scale=DeviceDpi/96f;int Px(int value)=>(int)Math.Round(value*scale);
        const TextFormatFlags flags=TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding;
        var width=Math.Max(1,Width-Px(2));var line=_valueFont.Height;
        var text=(_estimated&&_bytes is not null?"≈ ":"")+SizeText;
        WindowTheme.DrawText(graphics,text,_valueFont,new(0,0,width,line),WindowTheme.Text,flags|TextFormatFlags.VerticalCenter);
        var used=TextRenderer.MeasureText(text,_valueFont,Size.Empty,TextFormatFlags.NoPadding).Width+Px(10);
        WindowTheme.DrawText(graphics,_limit,Font,new(used,0,Math.Max(1,width-used),line-Px(6)),WindowTheme.Secondary,flags|TextFormatFlags.Bottom|TextFormatFlags.Right);
        var below=line+Px(6);
        if(_limited)
        {
            var track=new RectangleF(0,below,width,8*scale);
            using(var shape=WindowTheme.Round(track,4*scale))using(var muted=new SolidBrush(WindowTheme.Blend(WindowTheme.Raised,WindowTheme.BorderHover,.7)))graphics.FillPath(muted,shape);
            if(_shown>0)
            {
                track.Width=Math.Max(8*scale,(float)(width*_shown));
                using var shape=WindowTheme.Round(track,4*scale);using var fill=new SolidBrush(EditorTrackColors.OnSurface(_tint));graphics.FillPath(fill,shape);
            }
            below+=Px(16);
        }
        WindowTheme.DrawText(graphics,_profile,Font,new(0,below,width,Font.Height+2),WindowTheme.Secondary,flags|TextFormatFlags.VerticalCenter);
    }
    protected override void Dispose(bool disposing){if(disposing){_motion.Dispose();_valueFont.Dispose();}base.Dispose(disposing);}
}
