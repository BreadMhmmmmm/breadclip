using InstantReplay.Poc.Encoding;
namespace InstantReplay.Tray;
// Shares the existing rounded animated pop-down shell and validated recording profiles.
internal sealed class RecordingQualityPicker : UserControl
{
    private readonly Font _title=new(UiFonts.Family,11,FontStyle.Bold),_detail=new(UiFonts.Family,9);
    private RecordingQuality? _selected;
    private readonly Dictionary<RecordingQuality, RoundedButton> _setupRows = [];
    internal void SelectQuality(RecordingQuality? quality)
    {
        _selected = quality;
        foreach (var (preset, row) in _setupRows) row.Emphasized = preset == quality;
        Invalidate(true);
    }
    internal RecordingQualityPicker(IEnumerable<RecordingQuality> choices,RecordingQuality? selected,Action<RecordingQuality> choose, bool embedded = false)
    {
        _selected = selected;
        Name="RecordingQualityPicker";Size=new(392,440);
        var body=new SmoothPanel{Dock=DockStyle.Fill,Padding=Padding.Empty};var stack=new SectionStack{Padding=Padding.Empty};var section=new FormSection(embedded ? "" : "Recording quality"){Margin=Padding.Empty,DrawSurface=false};
        var rowHeight = embedded ? 44 : 60;
        foreach(var quality in choices)
        {
            var profile=quality.Profile();var name=quality.Label().Split('·')[0].Trim();
            var button=new RoundedButton(profile.Height+"p · "+name){Name="RecordingQuality"+quality,AutoSize=false,Height=rowHeight,Width=320,MinimumSize=Size.Empty,ScaleOnPress=false,Outlined=true}.WithIcon("\uE7F4",true);
            button.AccessibleName=$"{profile.Height}p, {name}, {profile.Bitrate/1_000_000} megabits per second at 60 FPS";
            button.IconPainter=(g,b,c)=>
            {
                var text=embedded && _selected == quality ? WindowTheme.Readable(WindowTheme.AccentSelected) : WindowTheme.Text;AppIcons.Draw(g,"\uE7F4",new(12,(rowHeight-26)/2,26,26),text);
                WindowTheme.DrawText(g,$"{profile.Height}p · {name}",_title,new(50,embedded?3:8,Math.Max(1,b.Width-84),24),text,TextFormatFlags.VerticalCenter);
                var detail=profile.Height==1080?$"{profile.Bitrate/1_000_000} Mb/s · up to {quality.MaximumFrameRate()} FPS":$"{(quality==RecordingQuality.Compact?"Smaller files":"Higher resolution")} · up to {quality.MaximumFrameRate()} FPS";
                WindowTheme.DrawText(g,detail,_detail,new(50,embedded?24:32,Math.Max(1,b.Width-84),19),embedded && _selected == quality ? text : WindowTheme.Secondary,TextFormatFlags.VerticalCenter);
                if(_selected==quality)AppIcons.Draw(g,"\uE73E",new(b.Right-28,(rowHeight-20)/2,20,20),text);
            };
            if (embedded) { _setupRows.Add(quality, button); button.Emphasized = selected == quality; }
            button.Click+=(_,_)=>choose(quality);
            var row=new GlassPanel{Size=new(320,rowHeight),MinimumSize=new(0,rowHeight),Margin=embedded ? new(2,2,2,2) : new(2,4,2,4),Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top};
            button.Dock=DockStyle.Fill;row.Controls.Add(button);section.Full(row);
        }
        stack.Controls.Add(section);
        if (embedded) { Controls.Add(stack); body.Dispose(); }
        else { body.Controls.Add(stack); Controls.Add(body); }
        WindowTheme.Apply(this);
        BackColor=body.BackColor=stack.BackColor=WindowTheme.Surface;section.BlendSurroundWithParent=true; stack.Padding=new Padding(2,0,2,3);
    }
    protected override void Dispose(bool disposing){base.Dispose(disposing);if(disposing){_title.Dispose();_detail.Dispose();}}
}
