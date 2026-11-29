using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed class CaptionTranscriptPreview:GlassPanel
{
    private IReadOnlyList<CaptionCue> _cues=[];
    internal CaptionTranscriptPreview(){Name="CaptionTranscriptPreview";Width=340;Height=156;AccessibleRole=AccessibleRole.StaticText;}
    internal void SetCues(IReadOnlyList<CaptionCue> cues)
    {
        _cues=cues;
        Height=cues.Count==0?84:Math.Min(3,cues.Count)*48+12;
        AccessibleName=cues.Count==0?"Generate captions to preview the transcript.":string.Join(" ",cues.Take(3).Select(c=>c.Text));
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if(_cues.Count==0){WindowTheme.DrawText(e.Graphics,"Your transcript appears here after generation.",Font,new(8,12,Math.Max(1,Width-16),100),WindowTheme.Secondary,TextFormatFlags.WordBreak);return;}
        for(var i=0;i<Math.Min(3,_cues.Count);i++)
        {
            var cue=_cues[i];var top=i*48;
            using var rule=new Pen(WindowTheme.Border);e.Graphics.DrawLine(rule,8,top+47,Width-8,top+47);
            WindowTheme.DrawText(e.Graphics,TimeSpan.FromSeconds(cue.Start).ToString(@"mm\:ss\.f"),Font,new(8,top,64,46),EditorTrackColors.OnSurface(Color.FromArgb(194,168,224)),TextFormatFlags.VerticalCenter);
            WindowTheme.DrawText(e.Graphics,cue.Text,Font,new(80,top,Math.Max(1,Width-88),46),WindowTheme.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        }
    }
}
