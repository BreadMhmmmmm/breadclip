using InstantReplay.Poc.Diagnostics;

namespace InstantReplay.Tray;

internal sealed partial class WaveformTimeline
{
    private bool _audioExpanded,_audioVisible=true;
    private readonly Dictionary<int, PointF[]> _waveGeometry = [];
    private (int Width, int Height, int Top, double Start, double Duration, double Visible, double Gain, bool Expanded) _waveGeometryKey;
    // Video stays visible; only overlay and audio tracks can be hidden.
    private bool _videoVisible=>true;
    private readonly RoundedButton _audioGroupButton=new("Audio"){Name="TimelineAudioGroup",AccentTint=EditorTrackColors.Audio,Borderless=true,ScaleOnPress=false,AutoSize=false,MinimumSize=Size.Empty};
    internal void SetTrackVisibility(bool zoom,bool speed,bool filters,bool audio,bool sounds=false,bool text=false,bool blur=false)
    {
        if(_showZoom==zoom&&_showSpeed==speed&&_showFilters==filters&&_audioVisible==audio&&_showSounds==sounds&&_showText==text&&_showBlur==blur)return;
        if(!_together)TracksChanging?.Invoke();CancelMotionDrag();_showZoom=zoom;_showSpeed=speed;_showFilters=filters;_audioVisible=audio;_showSounds=sounds;_showText=text;_showBlur=blur;
        if(_selectedMotion>0&&!Shown(_selectedMotion))ClearMotionSelection();
        LayoutLevels();if(!_together)TracksChanged?.Invoke();Invalidate();
    }
    // Opening a tool can change both its settings page and the tracks. They then move as one.
    private bool _together;
    internal (Control Page,int Direction)? ChangingPage{get;private set;}
    internal void ChangeTogether(Control page,int direction,Action change)
    {
        ChangingPage=(page,direction);
        try{TracksChanging?.Invoke();_together=true;try{change();}finally{_together=false;}TracksChanged?.Invoke();}
        finally{ChangingPage=null;}
    }
    // One line of the empty space below the rows.
    internal void PaintEmptyRow(Graphics g,int width)
    {
        var size=_paintSize;_paintSize=new(width,Math.Max(Height,200));
        try
        {
            g.TranslateTransform(0,-(RulerHeight+80));WindowTheme.ClearCanvas(g,BackColor);var area=new Rectangle(LabelWidth,0,Math.Max(1,width-LabelWidth-RightInset),PaintSize.Height);PaintRuler(g,area);
            using var outside=new SolidBrush(Color.FromArgb(145,WindowTheme.TimelineBackground));
            if(X(_start)>area.Left)g.FillRectangle(outside,area.Left,RulerHeight,Math.Min(area.Width,X(_start)-area.Left),PaintSize.Height);
            if(X(_end)<area.Right)g.FillRectangle(outside,Math.Max(area.Left,X(_end)),RulerHeight,area.Right-Math.Max(area.Left,X(_end)),PaintSize.Height);
        }
        finally{_paintSize=size;}
    }
    private static double NiceTickStep(double raw)
    {foreach(var step in new[]{.01,.02,.05,.1,.2,.5,1,2,5,10,15,30,60,120,300,600,1800,3600,7200,14400})if(step>=raw)return step;return 28800;}
    private void ForgetWave(int stream)
    {
        if(!_audioExpanded){_waveGeometry.Clear();return;}
        for(var i=0;i<_tracks.Count;i++)if(_tracks[i].Stream==stream)_waveGeometry.Remove(AudioTop+i*LaneHeight);
    }
    internal static string ShortAudioName(string name)=>name.Contains("Microphone")?"Mic":name.Contains("Discord")?"Discord":name.Contains("Gameplay")||name.Contains("System")?"Game":name;
    private void PaintAudio(Graphics g,Rectangle area)
    {
        if(!_audioVisible||_tracks.Count==0)return;
        var key = (area.Width, LaneHeight, AudioTop, _viewStart, _duration, VisibleSeconds, Gain, _audioExpanded);
        if (_waveGeometryKey != key)
        {
            _waveGeometry.Clear();
            _waveGeometryKey = key;
        }
        if(_audioExpanded)for(var i=0;i<_tracks.Count;i++)Draw([_tracks[i]],AudioTop+i*LaneHeight,EditorTrackColors.TimelineSource(_tracks[i].Name));
        else Draw(_tracks,AudioTop,EditorTrackColors.Audio);
        void Draw(IReadOnlyList<AudioWaveform> tracks,int top,Color colour)
        {
            var visible = Rectangle.Intersect(new Rectangle(area.Left, top, area.Width, LaneHeight), Rectangle.Ceiling(g.ClipBounds));
            if (visible.IsEmpty) return;
            var saved = g.Save();
            using var tint=new SolidBrush(Color.FromArgb(WindowTheme.Light?22:19,colour));
            using var shape=WindowTheme.Round(new(area.Left+2,top+3,Math.Max(1,area.Width-4),LaneHeight-6),8);g.FillPath(tint,shape);
            using var rule=new Pen(WindowTheme.TimelineBorder);g.DrawLine(rule,area.Left,top+LaneHeight-1,area.Right,top+LaneHeight-1);
            if (!_waveGeometry.TryGetValue(top, out var points))
            {
                var amplitudes = new float[area.Width];
                for (var pixel = 0; pixel < area.Width; pixel++)
                {
                    var peak = 0f;
                    foreach (var track in tracks)
                    {
                        var first = (int)((_viewStart + pixel / (double)area.Width * VisibleSeconds) / Math.Max(.001, _duration) * track.Peaks.Length);
                        var last = (int)((_viewStart + (pixel + 1) / (double)area.Width * VisibleSeconds) / Math.Max(.001, _duration) * track.Peaks.Length);
                        var gain = (float)_gains.GetValueOrDefault(track.Stream, 1);
                        for (var bin = Math.Max(0, first); bin <= Math.Min(track.Peaks.Length - 1, last); bin++)
                            peak = Math.Max(peak, track.Peaks[bin] * gain);
                    }
                    amplitudes[pixel] = Math.Max(.5f, (float)Math.Min(1, peak * Gain) * Math.Max(15, LaneHeight * .34f));
                }
                points = new PointF[amplitudes.Length * 2];
                for (var i = 0; i < amplitudes.Length; i++)
                {
                    var amplitude = (amplitudes[Math.Max(0, i - 1)] + 6 * amplitudes[i] + amplitudes[Math.Min(amplitudes.Length - 1, i + 1)]) / 8;
                    points[i] = new(area.Left + i, top + LaneHeight / 2f - amplitude);
                    points[points.Length - 1 - i] = new(area.Left + i, top + LaneHeight / 2f + amplitude);
                }
                _waveGeometry[top] = points;
            }
            if (points.Length >= 4)
            {
                using var fill = new SolidBrush(Color.FromArgb(190, colour));
                g.FillPolygon(fill, points);
            }
            g.Restore(saved);
        }
    }
    private void PaintAudioLabels(Graphics g)
    {
        if(!_audioVisible||_tracks.Count==0)return;
        for(var i=0;i<(_audioExpanded?_tracks.Count:1);i++)
        {
            var top=AudioTop+i*LaneHeight;var name=_audioExpanded?ShortAudioName(_tracks[i].Name):"Audio mix";
            var color=_audioExpanded?EditorTrackColors.TimelineSource(_tracks[i].Name):EditorTrackColors.Audio;
            using var stripe=new Pen(color,3){StartCap=System.Drawing.Drawing2D.LineCap.Round,EndCap=System.Drawing.Drawing2D.LineCap.Round};
            g.DrawLine(stripe,12,top+16,12,top+LaneHeight-16);
            var glyph=name=="Mic"?"\uE1D6":name=="Discord"?"\uE95E":"\uE990";
            if(name=="Discord")DiscordBrand.DrawTrackIcon(g,new(20,top+8,24,22));
            else AppIcons.Draw(g,glyph,new(20,top+8,24,22),color);
            WindowTheme.DrawText(g,name,_sourceNameFont,new(52,top+9,LabelWidth-66,18),WindowTheme.TimelineText,TextFormatFlags.EndEllipsis,transparentSurface:true);
            WindowTheme.DrawText(g,_audioExpanded?$"{_gains.GetValueOrDefault(_tracks[i].Stream,1)*100:0}%":$"{_tracks.Count} sources",Font,
                new(52,top+27,LabelWidth-66,15),color,TextFormatFlags.EndEllipsis,transparentSurface:true);
        }
    }
    internal void PaintAudioRailSurface(Graphics g)
    {
        WindowTheme.ClearCanvas(g,BackColor);
        if(!_audioVisible||_tracks.Count==0)return;
        for(var i=0;i<(_audioExpanded?_tracks.Count:1);i++)
        {
            var color=_audioExpanded?EditorTrackColors.TimelineSource(_tracks[i].Name):EditorTrackColors.Audio;
            using var fill=new SolidBrush(Color.FromArgb(WindowTheme.Light?22:19,color));
            using var shape=WindowTheme.Round(new(5,AudioTop+i*LaneHeight+3,LabelWidth-10,LaneHeight-6),8);g.FillPath(fill,shape);
        }
    }

}
