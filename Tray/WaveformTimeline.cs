using System.Drawing.Drawing2D;
using InstantReplay.Poc.Diagnostics;

namespace InstantReplay.Tray;

internal sealed partial class WaveformTimeline : Control
{
    private IReadOnlyList<AudioWaveform> _tracks = [];
    private double _start, _end, _viewStart;
    private TimeSpan _durationTime, _positionTime;
    // Frame lookup uses the original 100 ns timestamps. Seconds are for drawing only.
    private double _duration=>_durationTime.TotalSeconds;
    private double _position=>_positionTime.TotalSeconds;
    private int _zoom = 1;
    private int _drag;
    private int _wheelDelta;
    private long[] _frameTimes = [];
    private IReadOnlyList<ClipMarker> _markers = [];
    internal void SetMarkers(IReadOnlyList<ClipMarker> markers) { _markers = markers; Invalidate(); }
    private string _message = "Select a clip to inspect its audio";
    private const int LabelWidth = 188, RightInset = 18, RulerHeight = 28, MinimumVideoHeight = 48, MinimumMotionHeight = 42, MinimumAudioHeight = 72;
    private readonly Dictionary<int, double> _gains = [];
    private readonly Dictionary<int,double> _audibleGains=[];
    private readonly List<(TrackBar Slider, Label Level, RoundedButton Mute)> _levels = [];
    private readonly Font _sourceNameFont = new(UiFonts.Family, 9, FontStyle.Bold);
    internal IReadOnlyDictionary<int, double> TrackGains => new Dictionary<int, double>(_gains);
    internal Color VolumeColor(Control slider)
    {
        var index=_levels.FindIndex(level=>level.Slider==slider);
        return index>=0&&index<_tracks.Count?EditorTrackColors.TimelineSource(_tracks[index].Name):WindowTheme.TimelineAccent;
    }
    internal void SetTrackGain(int stream, double gain)
    {
        InstantReplay.Poc.Audio.AudioMixSettings.ValidateGain(gain);
        for (var i = 0; i < _tracks.Count; i++)
            if (_tracks[i].Stream == stream) { _levels[i].Slider.Value = (int)Math.Round(gain * 100); return; }
    }
    internal void ToggleTrackMute(int stream)
    {
        for (var i = 0; i < _tracks.Count; i++)
            if (_tracks[i].Stream == stream) { SetTrackGain(stream,_gains.GetValueOrDefault(stream,1)>0?0:_audibleGains.GetValueOrDefault(stream,1)); return; }
    }
    private int _reservedAudioRows = 3;
    private bool _analyzingAudio = true;
    internal bool AnalyzingAudio=>_analyzingAudio;
    internal void ReserveAudioRows(int count, bool exact = false) { _reservedAudioRows=Math.Clamp(count,exact ? 0 : 3,8); TracksChanged?.Invoke(); }
    private int NoAudioReserve => !_analyzingAudio && _audioVisible && _tracks.Count == 0 && _message.Length > 0 ? 28 : 0;
    internal int PreferredHeight => Math.Max(ContentHeight,RulerHeight+MinimumVideoHeight+MotionRows*MinimumMotionHeight+(_audioVisible?Math.Max(_reservedAudioRows*MinimumAudioHeight,NoAudioReserve):0)+8);
    private int AudioRows=>_audioVisible?(_analyzingAudio?_reservedAudioRows:_tracks.Count>0?(_audioExpanded?_tracks.Count:1):0):0;
    private int MotionRows=>(_showZoom?1:0)+(_showSpeed?1:0)+(_showFilters?1:0)+(_showSounds?1:0)+(_showText?1:0)+(_showBlur?1:0);
    private int VisibleRows=>1+MotionRows+AudioRows;
    private int MinimumContentHeight=>RulerHeight+MinimumVideoHeight+MotionRows*MinimumMotionHeight+AudioRows*MinimumAudioHeight+8+NoAudioReserve;
    internal int ContentHeight=>MinimumContentHeight+(_stableRowExtra??0)*VisibleRows+(_stableRowExtra is null?0:_stableVideoRemainder);
    private Size? _paintSize;
    private (double Before,double After,double Progress)? _rulerTransition;
    private Size PaintSize=>_paintSize??ClientSize;
    private int ExtraHeight=>Math.Max(0,PaintSize.Height-MinimumContentHeight);
    private int? _stableRowExtra;
    private int _stableVideoRemainder;
    internal void FreezeRowHeights(){if(_stableRowExtra is not null)return;_stableRowExtra=ExtraHeight/VisibleRows;_stableVideoRemainder=ExtraHeight%VisibleRows;}
    internal void ReleaseRowHeights(){_stableRowExtra=null;LayoutLevels();Invalidate();}
    private int ExtraPerRow=>_stableRowExtra??ExtraHeight/VisibleRows;
    private int VideoHeight=>MinimumVideoHeight+ExtraPerRow+(_stableRowExtra is null?ExtraHeight%VisibleRows:_stableVideoRemainder);
    private int MotionHeight=>MinimumMotionHeight+ExtraPerRow;
    internal IReadOnlyDictionary<string,Rectangle> CaptureTrackBounds(Control root)
    {
        var at=root.PointToClient(PointToScreen(Point.Empty));var result=new Dictionary<string,Rectangle>();
        void Add(string key,int top,int height)=>result[key]=new(at.X,at.Y+top,Width,height);
        Add("ruler",0,RulerHeight);Add("video",RulerHeight,VideoHeight);
        foreach(var lane in Lanes)if(Shown(lane))Add("effect-"+lane,LaneTop(lane),MotionHeight);
        for(var i=0;!_analyzingAudio&&i<AudioRows;i++)Add(_audioExpanded&&i<_tracks.Count?"audio-"+_tracks[i].Stream:"audio-row-"+i,AudioTop+i*LaneHeight,LaneHeight);
        return result;
    }
    internal event Action<int, double>? TrackGainChanged;
    internal event Action? TracksChanged;
    internal event Action? TracksChanging;
    internal event Action<int>? VerticalScrollRequested;
    internal event Action<TimeSpan>? SeekRequested;
    internal event Action<TimeSpan, TimeSpan>? TrimChanged;
    internal event Action? TrimDragFinished;
    internal event Action? ViewChanged;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal double FrameRate { get; set; } = 30;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal double Gain { get; set; } = 1;
    internal int TrackCount => _tracks.Count;
    internal TimeSpan Duration => _durationTime;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int Zoom
    {
        get => _zoom;
        set { StopView(); _zoom = Math.Clamp(value, 1, MaximumZoom); _viewStart = Math.Clamp(_position - VisibleSeconds / 2, 0, Math.Max(0, _duration - VisibleSeconds)); ViewChanged?.Invoke(); Invalidate(); }
    }
    private double VisibleSeconds => _visibleNow ?? (_duration <= 0 ? 1 : _duration / _zoom);
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal double ViewFraction
    {
        get => _duration <= VisibleSeconds ? 0 : _viewStart / (_duration - VisibleSeconds);
        set { _viewStart = Math.Clamp(value, 0, 1) * Math.Max(0, _duration - VisibleSeconds); Invalidate(); }
    }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal TimeSpan Position
    {
        get => _positionTime;
        set
        {
            var previous = X(_position);
            _positionTime = TimeSpan.FromTicks(Math.Clamp(value.Ticks, TimeSpan.FromSeconds(_start).Ticks, Math.Max(TimeSpan.FromSeconds(_start).Ticks, TimeSpan.FromSeconds(_end).Ticks)));
            if (_position < _viewStart || _position > _viewStart + VisibleSeconds)
            {
                _viewStart = Math.Clamp(_position - VisibleSeconds / 2, 0, Math.Max(0, _duration - VisibleSeconds));
                ViewChanged?.Invoke();
                Invalidate();
                return;
            }
            var current = X(_position);
            if (Math.Abs(current - previous) < .01f) return;
            Invalidate(Rectangle.Intersect(ClientRectangle,
                Rectangle.FromLTRB((int)Math.Floor(Math.Min(previous, current)) - 11, 0,
                    (int)Math.Ceiling(Math.Max(previous, current)) + 11, Height)));
        }
    }
    internal WaveformTimeline()
    {
        AllowDrop=true;Dock = DockStyle.Fill; TabStop = true; Name = "WaveformTimeline"; AccessibleName = "Audio waveform and trim timeline";
        AccessibleRole = AccessibleRole.Slider;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        BackColor = WindowTheme.TimelineSurface; ForeColor = WindowTheme.TimelineText;
        Controls.Add(_audioGroupButton);_audioGroupButton.Click+=(_,_)=>{TracksChanging?.Invoke();_audioExpanded=!_audioExpanded;LayoutLevels();TracksChanged?.Invoke();Invalidate();};
    }
    internal void ApplyThemePalette()
    {
        BackColor=WindowTheme.TimelineSurface;ForeColor=WindowTheme.TimelineText;
        foreach(Control child in Controls)
        {
            child.BackColor=WindowTheme.TimelineSurface;
            if(child is Label)child.ForeColor=WindowTheme.TimelineText;
            if(child is RoundedButton button){button.CanvasColor=WindowTheme.TimelineSurface;button.SurfaceOwner=this;}
        }
        for(var index=0;index<_levels.Count&&index<_tracks.Count;index++)
        {
            _levels[index].Slider.ForeColor=EditorTrackColors.TimelineSource(_tracks[index].Name);
            _levels[index].Mute.AccentTint=EditorTrackColors.TimelineSource(_tracks[index].Name);
        }
    }
    protected override void OnPaintBackground(PaintEventArgs args) => WindowTheme.ClearCanvas(args.Graphics, BackColor);
    internal void Loading(TimeSpan duration)
    {
        StopView(); ClearMotionSelection(); _filmPresented=false;ReleaseRowHeights();ClearFilmstrip(); _wheelDelta = 0; _frameTimes = []; _durationTime = duration>TimeSpan.Zero?duration:TimeSpan.Zero; _positionTime=TimeSpan.Zero; _start = _viewStart = 0; _end = _duration; _zoom = 1;
        _analyzingAudio = true; _tracks = []; ClearLevels(); _message = "Analyzing audio…"; Invalidate(); ViewChanged?.Invoke(); TracksChanged?.Invoke();
    }
    internal void SetData(ClipWaveforms data)
    {
        // Background analysis must not put a static transition cover over playing video.
        if (!_analyzingAudio || data.Tracks.Count > 0) TracksChanging?.Invoke();
        _durationTime = data.Metadata.Duration; FrameRate = data.Metadata.FrameRate;
        _analyzingAudio = false; _tracks = data.Tracks; _audioExpanded=data.Tracks.Count>1; _message = data.Tracks.Count == 0 ? "This clip has no audio track" : "";
        _frameTimes = data.VideoFrames?.ToArray() ?? [];
        BuildLevels(); TracksChanged?.Invoke();
        _end = Math.Min(_end == 0 ? _duration : _end, _duration); Invalidate();
    }
    internal void Message(string message) { _message = message; Invalidate(); }
    internal void SetTrim(TimeSpan start, TimeSpan end)
    { _start = Math.Clamp(start.TotalSeconds, 0, _duration); _end = Math.Clamp(end.TotalSeconds, _start, _duration); Position=Position; Invalidate(); }
    internal void Clear() { StopView(); ClearMotionSelection(); _filmPresented=false;ReleaseRowHeights();ClearFilmstrip(); _effects[0]=[];_effects[1]=[];_effects[2]=[];_effects[3]=[]; _markers = []; _wheelDelta = 0; _frameTimes = []; _durationTime=_positionTime=TimeSpan.Zero; _start = _end = _viewStart = 0; _analyzingAudio = true; _tracks = []; ClearLevels(); _message = "Select a clip to inspect its audio"; Invalidate(); TracksChanged?.Invoke(); }
    private void ClearLevels()
    {
        CloseVolumePopup();
        foreach (var (slider, level, mute) in _levels) { slider.Dispose(); level.Dispose(); mute.Dispose(); }
        _levels.Clear(); _gains.Clear(); _audibleGains.Clear(); _waveGeometry.Clear();
    }
    private int LaneHeight=>MinimumAudioHeight+ExtraPerRow;
    private void BuildLevels()
    {
        ClearLevels();
        foreach (var track in _tracks)
        {
            _gains[track.Stream] = track.DefaultGain; _audibleGains[track.Stream]=track.DefaultGain>0?track.DefaultGain:1;
            var slider = new ModernSlider { Minimum = 0, Maximum = InstantReplay.Poc.Audio.AudioMixSettings.MaximumPercent, Value = (int)Math.Round(track.DefaultGain * 100),
                AutoSize = false, TickStyle = TickStyle.None, Height = 22, Width = 115, BackColor = WindowTheme.TimelineSurface, TimelineSurface = true,
                AccessibleName = $"{track.Name} clip volume", Name = $"TrackGain-{track.Stream}" };
            var level = new GlassLabel { Text = $"{slider.Value}%", AutoSize = false, Width = 45, Height = 22,
                ForeColor = WindowTheme.TimelineText, BackColor = WindowTheme.TimelineSurface, TextAlign = ContentAlignment.MiddleRight };
            slider.ForeColor = EditorTrackColors.TimelineSource(track.Name);
            var mute = new RoundedButton($"{track.Name} volume")
                .WithIcon(slider.Value == 0 ? "\uE74F" : "\uE767", true);
            mute.MinimumSize = Size.Empty; mute.Size = new Size(22,22);
            slider.ValueChanged += (_, _) =>
            {
                if (slider.Value > 0) { _audibleGains[track.Stream]=slider.Value/100d; }
                _gains[track.Stream] = slider.Value / 100.0; ForgetWave(track.Stream); level.Text = $"{slider.Value}%";
                mute.Text = $"{track.Name} volume · {slider.Value}%";
                SyncVolumePopup(track.Stream, slider.Value);
                mute.UpdateIcon(slider.Value == 0 ? "\uE74F" : "\uE767");
                TrackGainChanged?.Invoke(track.Stream, _gains[track.Stream]); Invalidate();
            };
            mute.Borderless = true; mute.AccentTint = EditorTrackColors.TimelineSource(track.Name); mute.SurfaceOwner = this;
            mute.Name = $"TrackVolume-{track.Stream}";
            mute.IconPainter=(graphics,bounds,color)=>AppIcons.DrawVolume(graphics,bounds,color,slider.Value/100d);
            mute.Click += (_, _) => ToggleTrackMute(track.Stream);
            Controls.AddRange([slider, level, mute]); _levels.Add((slider, level, mute));
        }
        LayoutLevels();
    }
    private void LayoutLevels()
    {
        CloseVolumePopup();
        for(var i=0;i<_levels.Count;i++)
        {
            _levels[i].Slider.Visible=_audioVisible&&_audioExpanded;
            _levels[i].Level.Visible=false;
            _levels[i].Mute.Visible=_audioVisible&&_audioExpanded;
            var rowTop=AudioTop+i*LaneHeight;
            _levels[i].Mute.SetBounds(18,rowTop+LaneHeight-29,22,22);
            _levels[i].Slider.SetBounds(48,rowTop+LaneHeight-28,LabelWidth-64,20);
        }
        if(_audioGroupButton is not null)
        {
            _audioGroupButton.Visible=_audioVisible&&_tracks.Count>0;_audioGroupButton.Text=$"Audio · {_tracks.Count}";
            _audioGroupButton.WithIcon(_audioExpanded?"\uE70D":"\uE76C");_audioGroupButton.MinimumSize=Size.Empty;
            _audioGroupButton.SetBounds(4,0,LabelWidth-15,RulerHeight);
            _audioGroupButton.AccessibleDescription=(_audioExpanded?"Collapse":"Expand")+" Game, microphone and Discord tracks. Drag a source slider to adjust volume.";
        }
    }
    protected override void OnResize(EventArgs args) { base.OnResize(args); LayoutLevels(); }
    private float X(double seconds) => LabelWidth + (float)((seconds - _viewStart) / VisibleSeconds * Math.Max(1, PaintSize.Width - LabelWidth - RightInset));
    private double SecondsPerPixel => VisibleSeconds / Math.Max(1, PaintSize.Width - LabelWidth - RightInset);
    private double TimeAt(int x) => Math.Clamp(_viewStart + (x - LabelWidth) * SecondsPerPixel, 0, _duration);
    protected override void OnPaint(PaintEventArgs args)
    {
        base.OnPaint(args); var drawing = args.Graphics; drawing.SmoothingMode = SmoothingMode.AntiAlias; drawing.PixelOffsetMode=PixelOffsetMode.Default;
        drawing.SetClip(args.ClipRectangle, CombineMode.Intersect);
        PaintAudioRailSurface(drawing);
        var area = new Rectangle(LabelWidth, 0, Math.Max(1, PaintSize.Width - LabelWidth - RightInset), PaintSize.Height);
        using var grid = new Pen(WindowTheme.TimelineBorder);
        using var primary = new SolidBrush(WindowTheme.TimelineAccent);
        if (!_audioGroupButton.Visible) WindowTheme.DrawText(drawing, "TIMELINE", Font, new Rectangle(14, 5, LabelWidth - 20, 22), WindowTheme.TimelineMuted, TextFormatFlags.Left,transparentSurface:true);
        PaintRuler(drawing,area);
        var state = drawing.Save(); drawing.SetClip(area, CombineMode.Intersect);
        if(_videoVisible)PaintFilmstrip(drawing,area);
        var selection = RectangleF.FromLTRB(Math.Max(area.Left, X(_start)), RulerHeight + 3, Math.Min(area.Right, X(_end)), RulerHeight + VideoHeight - 3);
        if (_videoVisible&&selection.Width > 0)
        {
            using var selected = new SolidBrush(Color.FromArgb(30, EditorTrackColors.Video));
            using var outline = new Pen(EditorTrackColors.Video, 2);
            using var trackEdge = WindowTheme.Round(selection, 5);
            drawing.FillPath(selected, trackEdge);
            drawing.DrawPath(outline, trackEdge);
        }
        using var handle = new SolidBrush(EditorTrackColors.Video);
        foreach (var marker in _videoVisible?_markers:[])
        {
            var x = X(marker.Seconds);
            drawing.FillPolygon(primary, [new PointF(x - 4, RulerHeight), new PointF(x + 4, RulerHeight), new PointF(x, RulerHeight + 7)]);
        }
        PaintAudio(drawing,area);
        PaintMotion(drawing,area);
        using var outside = new SolidBrush(Color.FromArgb(145, WindowTheme.TimelineBackground));
        if (X(_start) > area.Left) drawing.FillRectangle(outside, area.Left, RulerHeight, Math.Min(area.Width, X(_start) - area.Left), PaintSize.Height - RulerHeight);
        if (X(_end) < area.Right) drawing.FillRectangle(outside, Math.Max(area.Left, X(_end)), RulerHeight, area.Right - Math.Max(area.Left, X(_end)), PaintSize.Height - RulerHeight);
        drawing.Restore(state);
        if (!(_paintWithoutCursor || SuppressCursor) && X(_position) >= area.Left && X(_position) <= area.Right)
            PaintCursor(drawing, new CursorGeometry(X(_position), 0, Math.Min(PaintSize.Height - 4, AudioTop + AudioRows * LaneHeight + 4)));
        if (_videoVisible)
        {
            var handles = drawing.Save();
            drawing.SetClip(area, CombineMode.Intersect);
            foreach (var edge in new[] { X(_start), X(_end) })
            {
                var x = Math.Clamp(edge - 3, area.Left, Math.Max(area.Left, area.Right - 6));
                if (edge >= area.Left && edge <= area.Right)
                    drawing.FillRectangle(handle, x, RulerHeight + 3, 6, VideoHeight - 6);
            }
            drawing.Restore(handles);
        }
        PaintMotionLabels(drawing);
        if(_videoVisible)WindowTheme.DrawText(drawing,"Video",Font,new(12,RulerHeight+(VideoHeight-24)/2,LabelWidth-20,24),EditorTrackColors.OnSurface(EditorTrackColors.Video),TextFormatFlags.Left,transparentSurface:true);
        PaintAudioLabels(drawing);
        if (_audioVisible&&_message.Length > 0) WindowTheme.DrawText(drawing, _message, Font,
            new Rectangle(LabelWidth + 14, AudioTop + 4, Math.Max(1, area.Width - 28), 50), WindowTheme.TimelineMuted, TextFormatFlags.WordBreak,transparentSurface:true);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(drawing, Rectangle.Inflate(new Rectangle(Point.Empty,PaintSize), -2, -2), WindowTheme.TimelineMuted, BackColor);
    }
    private double RulerStep(int width) => Math.Max(0.01, NiceTickStep(VisibleSeconds / Math.Max(1, (width - LabelWidth - RightInset) / 90d)));

    private void PaintRuler(Graphics drawing,Rectangle area)
    {
        var before=_rulerTransition?.Before??RulerStep(PaintSize.Width);
        var after=_rulerTransition?.After??before;
        var progress=_rulerTransition?.Progress??1;
        var interval=Math.Min(before,after);
        var format=interval<0.1?@"m\:ss\.fff":interval<1?@"m\:ss\.ff":@"mm\:ss";
        for(var time=Math.Ceiling(_viewStart/interval)*interval;time<=_viewStart+VisibleSeconds+interval*.001;time+=interval)
        {
            var inBefore=Math.Abs(time/before-Math.Round(time/before))<.0001;
            var inAfter=Math.Abs(time/after-Math.Round(time/after))<.0001;
            var opacity=inBefore&&inAfter?1:inBefore?1-progress:progress;
            if(opacity<=0)continue;
            var x=X(time);
            using var grid=new Pen(Color.FromArgb((int)(255*opacity),WindowTheme.TimelineBorder));
            drawing.DrawLine(grid,x,RulerHeight,x,PaintSize.Height-6);
            var left=Math.Clamp((int)x-24,area.Left,Math.Max(area.Left,PaintSize.Width-60));
            WindowTheme.DrawText(drawing,TimeSpan.FromSeconds(time).ToString(format),Font,new(left,2,60,22),Color.FromArgb((int)(255*opacity),WindowTheme.TimelineSecondary),TextFormatFlags.HorizontalCenter|TextFormatFlags.EndEllipsis,transparentSurface:true);
        }
    }

    // Render native timeline geometry into an immutable transition viewport.
    // No HWND resize, layout, scroll or edit state is changed by this paint.
    internal void PaintAtSize(Graphics graphics,Size size,int? startWidth=null,int? endWidth=null,double progress=1,bool hideCursor=false)
    {
        var cursorBefore=_paintWithoutCursor;_paintWithoutCursor=hideCursor;
        var previous=_paintSize;var rulerBefore=_rulerTransition;var state=graphics.Save();_paintSize=size;
        if(startWidth is{} first&&endWidth is{} last)_rulerTransition=(RulerStep(first),RulerStep(last),progress);
        try
        {
            graphics.SetClip(new Rectangle(Point.Empty,size),CombineMode.Intersect);
            OnPaint(new PaintEventArgs(graphics,new Rectangle(Point.Empty,size)));
            foreach(var button in Controls.OfType<RoundedButton>().Where(button=>button.Visible))
            {
                var index=_levels.FindIndex(level=>level.Mute==button);
                var location=index<0?button.Location:new Point(button.Left,AudioTop+index*LaneHeight+LaneHeight-29);
                var child=graphics.Save();graphics.TranslateTransform(location.X,location.Y);button.PaintRotatingIcon(graphics,0);graphics.Restore(child);
            }
            for(var index=0;index<_levels.Count;index++)
            {
                var slider=_levels[index].Slider;
                if(!slider.Visible)continue;
                using var image=new Bitmap(slider.Width,slider.Height);
                slider.DrawToBitmap(image,slider.ClientRectangle);
                graphics.DrawImageUnscaled(image,slider.Left,AudioTop+index*LaneHeight+LaneHeight-28);
            }
        }
        finally{_paintSize=previous;_rulerTransition=rulerBefore;_paintWithoutCursor=cursorBefore;graphics.Restore(state);}
    }
    private bool _paintWithoutCursor;
    internal bool SuppressCursor;
    internal CursorGeometry CursorBounds(Control root)
    {var origin=root.PointToClient(PointToScreen(Point.Empty));return new(origin.X+X(_position),origin.Y,origin.Y+Math.Min(Height-4,AudioTop+AudioRows*LaneHeight+4),origin.X+LabelWidth-10,origin.X+Width-RightInset+10);}
    internal static void PaintCursor(Graphics drawing,CursorGeometry cursor)
    {
        var x=cursor.X;var top=cursor.Top;
        using(var shadow=new Pen(Color.FromArgb(WindowTheme.Light?16:110,Color.Black),5){StartCap=LineCap.Round,EndCap=LineCap.Round})drawing.DrawLine(shadow,x,top+RulerHeight-4,x,cursor.Bottom);
        using(var line=new Pen(WindowTheme.TimelinePlayhead,2.5f){StartCap=LineCap.Round,EndCap=LineCap.Round})drawing.DrawLine(line,x,top+RulerHeight-4,x,cursor.Bottom);
        using(var thumb=WindowTheme.Round(new RectangleF(x-8,top+2,16,19),4)){using var fill=new SolidBrush(WindowTheme.TimelineAccent);drawing.FillPath(fill,thumb);}
        using(var fill=new SolidBrush(WindowTheme.TimelineAccent))drawing.FillPolygon(fill,[new PointF(x-5,top+19),new PointF(x+5,top+19),new PointF(x,top+25)]);
        using(var grip=new Pen(WindowTheme.TimelineText,1.2f)){drawing.DrawLine(grip,x-2,top+7,x-2,top+15);drawing.DrawLine(grip,x+2,top+7,x+2,top+15);}
    }
    private int _trimGrabX;
    private double _trimGrabTime;
    private int TrimHandleAt(Point point)
    {
        if (!_videoVisible || point.X < LabelWidth || point.Y < RulerHeight || point.Y >= RulerHeight + VideoHeight) return 0;
        var start = Math.Abs(point.X - X(_start));
        var end = Math.Abs(point.X - X(_end));
        return Math.Min(start, end) <= 14 * DeviceDpi / 96f ? start <= end ? 1 : 2 : 0;
    }
    protected override void OnMouseDown(MouseEventArgs args)
    {
        base.OnMouseDown(args); if (_duration <= 0 || args.X < LabelWidth || args.Button is not (MouseButtons.Left or MouseButtons.Right)) return;
        Focus(); SettleView();
        if (args.Button == MouseButtons.Right)
        {
            var lane = MotionLane(args.Y); var (index, _) = BlockAt(lane, args.Location); if (index < 0 || _motionDrag != 0 || _drag != 0) return;
            SelectMotion(lane, index); EffectMenuRequested?.Invoke(lane, index, args.Location); return;
        }
        var handle = TrimHandleAt(args.Location);
        if (handle == 0 && BeginMotionDrag(args)) return;
        _drag = handle == 0 ? 3 : handle;
        Capture = true;
        if (handle == 0) DragAt(args.X);
        else
        {
            _trimGrabX = args.X;
            _trimGrabTime = handle == 1 ? _start : _end;
        }
    }
    protected override void OnMouseMove(MouseEventArgs args)
    {
        base.OnMouseMove(args);
        if (_drag == 0 && MoveMotionDrag(args)) return;
        var handle = _duration > 0 && TrimHandleAt(args.Location) != 0;
        Cursor = _drag is 1 or 2 || handle || Math.Abs(args.X-X(_position))<9 ? Cursors.SizeWE : args.X >= LabelWidth && _duration > 0 ? Cursors.Cross : Cursors.Default;
        if (Capture && _drag != 0) QueueDrag(args.X);
    }
    protected override void OnMouseDoubleClick(MouseEventArgs args)
    {
        base.OnMouseDoubleClick(args); if (args.Button != MouseButtons.Left || args.X < LabelWidth) return;
        var lane = MotionLane(args.Y); var (index, part) = BlockAt(lane, args.Location); if (index < 0 || part == BlockPart.Delete) return;
        CancelMotionDrag(); Capture = false; ShowCloseUp(lane, index);
    }
    protected override void OnMouseLeave(EventArgs args) { HoverBlock(0, -1, false); if (!Capture) Cursor = Cursors.Default; Invalidate(); base.OnMouseLeave(args); }
    protected override void OnMouseCaptureChanged(EventArgs args) { if (!Capture) { StopDragFrames(); if (_drag is 1 or 2) TrimDragFinished?.Invoke(); _drag = 0; CancelMotionDrag(); Cursor = Cursors.Default; } base.OnMouseCaptureChanged(args); }
    protected override void OnMouseUp(MouseEventArgs args) { base.OnMouseUp(args); if (args.Button != MouseButtons.Left) return; if(_drag!=0)_pendingDragX=args.X; ApplyDrag(); StopDragFrames(); EndMotionDrag(); Capture = false; _drag = 0; }
    private UiFrameClock? _dragFrames;
    private int? _pendingDragX;
    private void QueueDrag(int x)
    {
        _pendingDragX=x;
        if(_dragFrames is null){_dragFrames=UiFrameClock.Current;_dragFrames.Subscribe(ApplyDrag, interactive: true, highRefresh: _drag is 1 or 2);}
    }
    private void ApplyDrag(){var x=_pendingDragX;_pendingDragX=null;if(x is{} target&&Capture&&_drag!=0)DragAt(target);}
    private void StopDragFrames(){var frames=_dragFrames;_dragFrames=null;frames?.Unsubscribe(ApplyDrag);_pendingDragX=null;}
    private void DragAt(int x)
    {
        var previousStart = _start; var previousEnd = _end;
        var time = _drag is 1 or 2 ? Math.Clamp(_trimGrabTime + (x - _trimGrabX) * SecondsPerPixel, 0, _duration) : TimeAt(x);
        if (_drag == 1) _start = Math.Min(time, Math.Max(0, _end - .1));
        else if (_drag == 2) _end = Math.Max(time, Math.Min(_duration, _start + .1));
        else { Position=TimeSpan.FromSeconds(time); SeekRequested?.Invoke(Position); }
        if (_drag is not (1 or 2) || (_start == previousStart && _end == previousEnd)) return;
        var from = X(_drag == 1 ? previousStart : previousEnd);
        var to = X(_drag == 1 ? _start : _end);
        Position = TimeSpan.FromSeconds(_drag == 1 ? _start : _end);
        TrimChanged?.Invoke(TimeSpan.FromSeconds(_start), TimeSpan.FromSeconds(_end));
        SeekRequested?.Invoke(Position);
        Invalidate(Rectangle.Intersect(ClientRectangle,
            Rectangle.FromLTRB((int)Math.Floor(Math.Min(from, to)) - 11, 0,
                (int)Math.Ceiling(Math.Max(from, to)) + 11, Height)));
    }
    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keyData);
    internal static readonly int[] ZoomLevels = [1, 2, 4, 8, 16, 32, 64, 128, 256, 512, 1024];
    // Close enough to see single frames, whatever the clip's length.
    private int MaximumZoom => ZoomLevels.LastOrDefault(level => level == 1 || level <= 64 && _duration / level >= .05 || _duration / level >= .5, 1);
    private readonly UiMotion _viewMotion = new();
    private double? _visibleNow;
    private double _viewTarget;
    private void StopView() { _viewMotion.Stop(); _visibleNow = null; }
    private void SettleView() { if (_visibleNow is null) return; StopView(); _viewStart = _viewTarget; ViewChanged?.Invoke(); Invalidate(); }
    // Glide to another view. The time under the pointer stays under it all the way.
    private void GlideTo(int zoom, double start)
    {
        var fromVisible = VisibleSeconds; var fromStart = _viewStart; StopView(); _zoom = zoom;
        var toVisible = _duration / zoom; var toStart = _viewTarget = Math.Clamp(start, 0, Math.Max(0, _duration - toVisible));
        if (!Visible || !UiMotion.Enabled) { _viewStart = toStart; ViewChanged?.Invoke(); Invalidate(); return; }
        _visibleNow = fromVisible;
        _viewMotion.Start(260, t =>
        {
            var visible = fromVisible * Math.Pow(toVisible / fromVisible, t); var part = Math.Abs(toVisible - fromVisible) < 1e-9 ? t : (visible - fromVisible) / (toVisible - fromVisible);
            _visibleNow = visible; _viewStart = fromStart + (toStart - fromStart) * part; ViewChanged?.Invoke(); Invalidate();
        }, () => { _visibleNow = null; _viewStart = toStart; ViewChanged?.Invoke(); Invalidate(); }, t => 1 - Math.Pow(1 - t, 3), interactive: true);
    }
    internal bool WholeClipShown => _zoom == 1;
    internal bool CanZoomIn => _zoom < MaximumZoom;
    internal void ZoomIn() => StepZoom(1);
    internal void ZoomOut() => StepZoom(-1);
    internal void ShowWholeClip() { if (_duration > 0 && _zoom != 1) GlideTo(1, 0); }
    // Bring one block up to a size that is easy to work with.
    internal void ShowCloseUp(int lane, int index, bool onlyIfSmall = false)
    {
        if (_duration <= 0 || lane is < 1 or > 6 || index < 0 || index >= _effects[lane - 1].Length) return;
        var block = _effects[lane - 1][index]; var length = Math.Max(1e-4, block.End - block.Start); var visibleNow = _duration / _zoom;
        if (onlyIfSmall && length / visibleNow * Math.Max(1, Width - LabelWidth - RightInset) >= 90 * BlockScale) return;
        var zoom = ZoomLevels.LastOrDefault(level => level <= MaximumZoom && _duration / level >= length * 2.5, 1);
        GlideTo(zoom, (block.Start + block.End) / 2 - _duration / zoom / 2);
    }

    private void StepZoom(int direction, double? anchorSeconds = null, int? anchorX = null)
    {
        if (_duration <= 0 || direction == 0) return;
        var currentIndex = Array.IndexOf(ZoomLevels, _zoom);
        if (currentIndex < 0) currentIndex = Array.FindIndex(ZoomLevels, z => z >= _zoom);
        if (currentIndex < 0) currentIndex = ZoomLevels.Length - 1;
        var nextZoom = ZoomLevels[Math.Clamp(currentIndex + (direction > 0 ? 1 : -1), 0, ZoomLevels.Length - 1)];
        if (nextZoom == _zoom || nextZoom > MaximumZoom) return;
        var anchor = anchorSeconds ?? _position;
        var visible = _duration / nextZoom;
        GlideTo(nextZoom, anchorX is { } x && x >= LabelWidth ? anchor - (x - LabelWidth) * visible / Math.Max(1, PaintSize.Width - LabelWidth - RightInset) : anchor - visible / 2);
    }

    protected override void OnMouseWheel(MouseEventArgs args)
    {
        if (args is HandledMouseEventArgs handled) handled.Handled = true;
        if ((ModifierKeys & Keys.Control) != 0 && _duration > 0)
        {
            if (args.Delta != 0)
                StepZoom(args.Delta > 0 ? 1 : -1, args.X >= LabelWidth ? TimeAt(args.X) : _position, args.X >= LabelWidth ? args.X : null);
            return;
        }
        if (args.X < LabelWidth) { VerticalScrollRequested?.Invoke(args.Delta); return; }
        if (_duration <= 0) return;
        _wheelDelta += args.Delta;
        var steps = _wheelDelta / SystemInformation.MouseWheelScrollDelta;
        _wheelDelta %= SystemInformation.MouseWheelScrollDelta;
        if (steps == 0) return;
        StepFrames(-steps);
        SeekRequested?.Invoke(Position);
    }
    private void StepFrames(int steps)
    {
        if (_frameTimes.Length > 0)
        {
            var index = Array.BinarySearch(_frameTimes, Position.Ticks);
            index = index >= 0 ? index + steps : ~index + steps - (steps > 0 ? 1 : 0);
            Position = TimeSpan.FromTicks(_frameTimes[Math.Clamp(index, 0, _frameTimes.Length - 1)]);
        }
        else
        {
            var fps = double.IsFinite(FrameRate) && FrameRate > 0 ? FrameRate : 30;
            Position = TimeSpan.FromSeconds(Math.Clamp(_position + steps / fps, 0, _duration));
        }
    }
    protected override void OnKeyDown(KeyEventArgs args)
    {
        if (args.Control && args.KeyCode is Keys.Oemplus or Keys.Add)
        { StepZoom(1); args.Handled = args.SuppressKeyPress = true; return; }
        if (args.Control && args.KeyCode is Keys.OemMinus or Keys.Subtract)
        { StepZoom(-1); args.Handled = args.SuppressKeyPress = true; return; }
        if (args.Control && args.KeyCode is Keys.D0 or Keys.NumPad0)
        { ShowWholeClip(); args.Handled = args.SuppressKeyPress = true; return; }
        if (MotionKey(args)) return;
        var delta = args.Shift ? 1 : 1 / Math.Max(1, FrameRate);
        var next = args.KeyCode switch { Keys.Left => _position - delta, Keys.Right => _position + delta, Keys.Home => 0, Keys.End => _duration, _ => _position };
        if (args.KeyCode is Keys.Left or Keys.Right or Keys.Home or Keys.End)
        {
            if (!args.Shift && args.KeyCode is Keys.Left or Keys.Right) StepFrames(args.KeyCode == Keys.Left ? -1 : 1);
            else Position = TimeSpan.FromSeconds(Math.Clamp(next, 0, _duration));
            SeekRequested?.Invoke(Position); args.Handled = args.SuppressKeyPress = true;
        }
        base.OnKeyDown(args);
    }
    protected override AccessibleObject CreateAccessibilityInstance() => new TimelineAccessibility(this);
    private sealed class TimelineAccessibility(WaveformTimeline owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleRole Role => AccessibleRole.Slider;
        public override string? Value { get => $"{owner._position:F2} of {owner._duration:F2} seconds. Trim {owner._start:F2} to {owner._end:F2}."; set { } }
        private Control[] Buttons => owner.Controls.Cast<Control>().Where(c=>c.Visible).ToArray();
        public override int GetChildCount() => owner.MotionChildrenCount + Buttons.Length;
        public override AccessibleObject? GetChild(int index)
        {
            if(index<owner.MotionChildrenCount)return owner.MotionChild(index,this);
            var at=index-owner.MotionChildrenCount;var buttons=Buttons;
            return at>=0&&at<buttons.Length?buttons[at].AccessibilityObject:null;
        }
        public override string? Description => "Zoom/speed/filter tracks: Up/Down selects effects; Left/Right moves them; Ctrl plus arrow moves selected zoom focus; Delete removes; Escape deselects. Drag empty track space to add a range. Drag its body to move or edges to resize. Double-click to see it close up. Click or drag to seek. Wheel down advances one frame; wheel up goes back. Arrow keys step one frame; Shift plus arrow steps one second. Drag the video range handles to trim.";
    }
}
