using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

// Reserve the scrollbar gutter before it is needed, so adding tracks cannot
// steal horizontal pixels for a frame when the native scrollbar appears.
internal sealed class TimelineViewport:SmoothPanel
{
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index,uint dpi);
    private bool _reserving;
    protected override void OnPaintBackground(PaintEventArgs args)=>WindowTheme.ClearCanvas(args.Graphics,WindowTheme.TimelineBackground);
    protected override void OnLayout(LayoutEventArgs args)
    {
        base.OnLayout(args);
        if(_reserving)return;
        var reserve=VerticalScroll.Visible?0:GetSystemMetricsForDpi(2,(uint)DeviceDpi);
        if(Padding.Right==reserve)return;
        _reserving=true;
        try{Padding=new Padding(0,0,reserve,0);base.OnLayout(args);}
        finally{_reserving=false;}
    }
}

// Own the vertical split between the video and timeline. Resizing never changes edits.
internal sealed class TimelineWorkspace:GlassPanel
{
    [DllImport("user32.dll")] private static extern bool RedrawWindow(nint window,nint rectangle,nint region,uint flags);
    [DllImport("user32.dll")] private static extern nint BeginDeferWindowPos(int count);
    [DllImport("user32.dll")] private static extern nint DeferWindowPos(nint batch,nint window,nint after,int x,int y,int width,int height,uint flags);
    [DllImport("user32.dll")] private static extern bool EndDeferWindowPos(nint batch);
    private readonly Control _preview,_deck;
    private Control? _inspector;
    private bool _inspectorExpanded=true,_inspectorRight;
    internal Control Deck => _deck;
    internal int PreviewHeight=>_preview.Height;
    internal void ConfigureInspector(Control inspector,bool expanded,bool right)
    {
        _inspector=inspector;_inspectorExpanded=expanded;_inspectorRight=right;
        if(inspector.Parent!=this)Controls.Add(inspector);
        inspector.Dock=DockStyle.None;inspector.BringToFront();
        PerformLayout();
    }
    private readonly WaveformTimeline _timeline;
    private IReadOnlyDictionary<string,Rectangle>? _previousTracks;
    private readonly TimelineResizeGrip _grip;
    private double? _manualHeight;
    private double _automaticHeight=252;
    private bool _layout,_layoutAgain;
    private readonly UiTransition _trackTransition = new();
    private int _trackVersion, _previousSplit;
    private bool _revealingInitialAudio;
    private CursorGeometry _previousCursor;
    private Rectangle _previousVideo,_previousControls,_previousPicture;
    private Rectangle _previousPreviewFrame;
    private IReadOnlyDictionary<Control,Rectangle>? _previousTransport;
    internal Task TrackTransition=>_trackTransition.Completion;
    internal int TimelineHeight=>_deck.Height;
    internal bool ManuallySized=>_manualHeight.HasValue;
    internal double? SavedHeight => _manualHeight;
    internal event Action? SizeCommitted;
    internal void RestoreHeight(double? height)
    {
        _manualHeight = height is >= 150 and <= 4000 ? height : null;
        PerformLayout();
    }
    internal TimelineWorkspace(Control preview,Control deck,WaveformTimeline timeline)
    {
        Name="TimelineWorkspace";Dock=DockStyle.Fill;Margin=Padding.Empty;BackColor=WindowTheme.TimelineBackground;
        _preview=preview;_deck=deck;_timeline=timeline;preview.Dock=deck.Dock=DockStyle.None;
        _grip=new TimelineResizeGrip(this);Controls.AddRange([preview,deck,_grip,_trackTransition]);_grip.BringToFront();
    }
    protected override void OnPaintBackground(PaintEventArgs args)=>WindowTheme.ClearCanvas(args.Graphics,WindowTheme.TimelineBackground);
    internal void PrepareTrackChange()
    {
        _revealingInitialAudio = _timeline.AnalyzingAudio;
        _previousPreviewFrame=_preview.Bounds;
        _timeline.FreezeRowHeights();
        _previousCursor=_trackTransition.TimelineCursorBounds??_timeline.CursorBounds(this);
        var preview=_preview.Controls.OfType<ClipPreview>().FirstOrDefault();
        if(preview is not null)
        {
            _previousTransport=preview.CaptureTransport(this);
            var host=preview.Controls.Find("VideoSurface",true).Single();
            _previousVideo=RectangleToClient(host.RectangleToScreen(host.ClientRectangle));
            _previousControls=RectangleToClient(preview.Controls.Find("PreviewTransport",true).Single().RectangleToScreen(preview.Controls.Find("PreviewTransport",true).Single().ClientRectangle));
            var picture=preview.DisplayedPictureBounds;picture.Offset(_previousVideo.Location);_previousPicture=picture;
        }
        if(_trackTransition.CoversNativeVideo&&_trackTransition.TimelinePreviewBounds is{} current)
        {
            _previousVideo=current.BeforeVideo;_previousControls=current.BeforeControls;_previousPicture=current.Picture;
            if(current.Transport is{} parts)_previousTransport=parts.ToDictionary(part=>part.Target,part=>part.Before);
        }
        _previousSplit = (int)Math.Round(_trackTransition.TimelineSplit??_deck.Top);
        _previousTracks = _trackTransition.ToolBounds??_timeline.CaptureTrackBounds(this);
        _trackVersion = _trackTransition.Prepare(this, kind: NavigationMotion.Timeline,cursor:_previousCursor);
    }
    internal async void FinishTrackChange()
    {
        var version = _trackVersion; _trackVersion = 0;
        if (version == 0){if(!_timeline.AnalyzingAudio)_timeline.RevealFilmstrip();return;}
        var after=_timeline.CaptureTrackBounds(this);var before=_previousTracks??after;
        var rows=before.Keys.Union(after.Keys).Select(key=>
        {
            var first=before.GetValueOrDefault(key);var last=after.GetValueOrDefault(key);
            if(!before.ContainsKey(key))
            {
                var origin = _revealingInitialAudio && key.StartsWith("audio-", StringComparison.Ordinal)
                    ? after["video"].Bottom : last.Y + 18;
                first = new(last.X,origin,last.Width,0);
            }
            if(!after.ContainsKey(key))last=new(first.X,first.Y+18,first.Width,0);
            return new ToolDisclosureItem(key,first,last,0,0,Fade:first.Height==0);
        }).ToArray();
        var viewport=RectangleToClient(_timeline.Parent!.RectangleToScreen(_timeline.Parent.ClientRectangle));
        TimelinePreview? resize=null;
        var preview=_preview.Controls.OfType<ClipPreview>().FirstOrDefault();
        if(preview is not null&&_previousPicture.Width>0&&_previousPicture.Height>0)
        {
            var host=preview.Controls.Find("VideoSurface",true).Single();var controls=preview.Controls.Find("PreviewTransport",true).Single();
            resize=new(_previousPicture,_previousVideo,RectangleToClient(host.RectangleToScreen(host.ClientRectangle)),_previousControls,RectangleToClient(controls.RectangleToScreen(controls.ClientRectangle)),new Rectangle(0,_previousSplit-_grip.Height,Width,_grip.Height),
                preview.CaptureTransport(this).Where(pair=>_previousTransport?.ContainsKey(pair.Key)==true).Select(pair=>new TransportMotion(pair.Key,_previousTransport![pair.Key],pair.Value)).ToArray(),preview.BackColor,_previousPreviewFrame,_preview.Bounds);
        }
        await _trackTransition.RevealAsync(this,version,new(_previousSplit,_deck.Top,Height,Tracks:rows,TrackViewport:viewport,Preview:resize,Cursor:new(_previousCursor,_timeline.CursorBounds(this))));
        if(!_trackTransition.CoversNativeVideo&&!_timeline.AnalyzingAudio)_timeline.RevealFilmstrip();
    }
    private int _rowLayoutHeight;
    protected override void OnSizeChanged(EventArgs e)
    {if(Height!=_rowLayoutHeight){_rowLayoutHeight=Height;_timeline?.ReleaseRowHeights();}base.OnSizeChanged(e);}
    protected override void OnVisibleChanged(EventArgs e)
    { if(!Visible)_trackTransition.Cancel();base.OnVisibleChanged(e); }
    internal void SetAutomaticHeight(int pixels)
    {
        var height=pixels*96d/DeviceDpi;if(Math.Abs(height-_automaticHeight)<.01)return;_automaticHeight=height;
        if(_layout)_layoutAgain=true;else PerformLayout();
    }
    private int GripHeight=>Math.Min(Height,(int)Math.Round(16*DeviceDpi/96d));
    private int ClampHeight(int pixels)
    {
        var available=Math.Max(0,Height-GripHeight);
        var minimum=Math.Min(available,150*DeviceDpi/96);
        // Preserve a useful playback area in compact windows. The lane viewport
        // already scrolls vertically, so it can give up height before the video.
        var previewMinimum=(_inspectorExpanded&&_inspector is not null?420:240)*DeviceDpi/96;
        var maximum=available-Math.Min(previewMinimum,available-minimum);
        return Math.Clamp(pixels,minimum,maximum);
    }
    internal void ResizeTimeline(int pixels){_timeline.ReleaseRowHeights();_manualHeight=ClampHeight(pixels)*96d/DeviceDpi;PerformLayout();}
    internal void ResetSize(){_timeline.ReleaseRowHeights();_manualHeight=null;PerformLayout();SizeCommitted?.Invoke();}
    protected override void OnLayout(LayoutEventArgs e)
    {
        if(_layout||_grip is null)return;_layout=true;
        var beforePreview=_preview.Bounds;var beforeGrip=_grip.Bounds;var beforeDeck=_deck.Bounds;
        try
        {
            var scale=DeviceDpi/96d;var grip=GripHeight;
            var bottom=ClampHeight((int)Math.Round((_manualHeight??_automaticHeight)*scale));
            var top=Math.Max(0,Height-grip-bottom);
            var previewBox=new Rectangle(0,0,Width,top);
            if(_inspector is{} inspector)
            {
                var gap=(int)Math.Round(14*scale);
                // Keep the upper row filled, including when the tools collapse.
                // Letterboxing belongs to the video surface, not the workspace.
                var paneWidth=_inspectorExpanded
                    ? Math.Max((int)Math.Round(PreviewEditor.ExpandedWidth*scale),(int)Math.Round((Width-gap)*.35))
                    : (int)Math.Round(PreviewEditor.CollapsedWidth*scale);
                paneWidth=Math.Min(paneWidth,Math.Max(0,Width-gap-180));
                var previewWidth=Math.Max(1,Width-paneWidth-gap);
                var previewX=_inspectorRight?0:Width-previewWidth;
                var paneX=_inspectorRight?Width-paneWidth:0;
                inspector.SetBounds(paneX,0,paneWidth,top);
                previewBox=new Rectangle(previewX,0,previewWidth,top);
                bottom=Math.Max(0,Height-top-grip);
            }
            SetSplitBounds(previewBox,new(0,top,Width,grip),new(0,top+grip,Width,bottom));
        }
        finally{_layout=false;}
        base.OnLayout(e);
        if(_layoutAgain){_layoutAgain=false;PerformLayout();}
        // Moving child HWNDs can copy their previous pixels into the new deck.
        // Repaint the whole split on this frame, including the vacated grip.
        if(IsHandleCreated&&!_trackTransition.CoversNativeVideo&&FindForm() is not RecorderWindow{EditorLayoutCovered:true}&&(beforePreview!=_preview.Bounds||beforeGrip!=_grip.Bounds||beforeDeck!=_deck.Bounds))
            RedrawWindow(Handle,0,0,0x0185); // Invalidate/erase/update every child HWND now.
    }
    private void SetSplitBounds(Rectangle preview,Rectangle grip,Rectangle deck)
    {
        var controls=new[]{_preview,(Control)_grip,_deck};var bounds=new[]{preview,grip,deck};
        if(controls.Select((control,index)=>control.Bounds==bounds[index]).All(equal=>equal))return;
        if(controls.All(c=>c.IsHandleCreated))
        {
            // Commit the three HWNDs together without Windows copying their old
            // client pixels. WinForms receives WM_WINDOWPOSCHANGED as usual.
            var batch=BeginDeferWindowPos(3);
            for(var i=0;i<3&&batch!=0;i++)
            {var r=bounds[i];batch=DeferWindowPos(batch,controls[i].Handle,0,r.X,r.Y,r.Width,r.Height,0x011C);}
            if(batch!=0&&EndDeferWindowPos(batch))return;
        }
        for(var i=0;i<3;i++)controls[i].Bounds=bounds[i];
    }
    private sealed class TimelineResizeGrip:Control
    {
        private readonly TimelineWorkspace _owner;

        private int _lastY,_targetHeight,_startHeight;
        private bool _dragging,_hover,_startWasManual,_resizePending;
        private UiFrameClock? _frames;
        internal TimelineResizeGrip(TimelineWorkspace owner)
        {
            _owner=owner;Name="ResizeTimeline";Cursor=Cursors.HSplit;TabStop=true;AccessibleName="Resize timeline";AccessibleRole=AccessibleRole.Grip;
            AccessibleDescription="Drag up to enlarge. Arrow keys resize; double-click resets.";
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            AccessibleDescription = "Drag to resize timeline";
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;Focus();_resizePending=false;_lastY=PointToScreen(e.Location).Y;_targetHeight=_startHeight=_owner.TimelineHeight;_startWasManual=_owner.ManuallySized;_dragging=true;Capture=true;Invalidate();}
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);if(!_dragging)return;
            var y=PointToScreen(e.Location).Y;_targetHeight=_owner.ClampHeight(_targetHeight+_lastY-y);_lastY=y;_resizePending=true;
            if(_frames is null){_frames=UiFrameClock.Current;_frames.Subscribe(ApplyResize);}
        }
        private void ApplyResize(){if(!_dragging||!_resizePending)return;_resizePending=false;_owner.ResizeTimeline(_targetHeight);}
        private void StopFrames(){var frames=_frames;_frames=null;frames?.Unsubscribe(ApplyResize);}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);if(e.Button==MouseButtons.Left){ApplyResize();StopFrames();_dragging=false;Capture=false;Invalidate();_owner.SizeCommitted?.Invoke();}}
        protected override void OnMouseCaptureChanged(EventArgs e){if(!Capture){StopFrames();_dragging=false;}base.OnMouseCaptureChanged(e);Invalidate();}
        protected override void OnDoubleClick(EventArgs e){base.OnDoubleClick(e);_owner.ResetSize();}
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);_hover=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);_hover=false;Invalidate();}
        protected override bool IsInputKey(Keys keys)=>(keys&Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Home or Keys.Escape||base.IsInputKey(keys);
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if(e.KeyCode is Keys.Up or Keys.Down){_owner.ResizeTimeline(_owner.TimelineHeight+(e.KeyCode==Keys.Up?1:-1)*(e.Shift?48:16)*DeviceDpi/96);e.Handled=true;}
            else if(e.KeyCode==Keys.Home){_owner.ResetSize();e.Handled=true;}
            else if(e.KeyCode==Keys.Escape&&_dragging){StopFrames();if(_startWasManual)_owner.ResizeTimeline(_startHeight);else _owner.ResetSize();_dragging=false;Capture=false;e.Handled=true;}
            base.OnKeyDown(e);
        }
        protected override void OnPaintBackground(PaintEventArgs e)=>WindowTheme.ClearCanvas(e.Graphics,WindowTheme.TimelineBackground);
        protected override void OnPaint(PaintEventArgs e)
        {
            using var pen=new Pen(_dragging||Focused?WindowTheme.TimelineAccent:_hover?WindowTheme.TimelineSecondary:WindowTheme.TimelineBorder,2){StartCap=System.Drawing.Drawing2D.LineCap.Round,EndCap=System.Drawing.Drawing2D.LineCap.Round};
            e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.DrawLine(pen,Width/2-20,Height/2,Width/2+20,Height/2);
        }
        protected override void Dispose(bool disposing){if(disposing){StopFrames();}base.Dispose(disposing);}
    }
}

internal sealed class TimelineControlsBar:GlassPanel
{
    private readonly Control _tags;
    internal TimelineControlsBar(Control tags)
    {Name="TimelineControls";Dock=DockStyle.Top;Height=46;_tags=tags;BackColor=WindowTheme.TimelineSurface;Controls.Add(tags);}
    internal void ApplyUiScale()
    {
        Height=UiScale.Px(46,34);
        var pillH=UiScale.Px(34,26);
        var pillFont=UiScale.Font(9.5f,minPt:7.5f);
        var margin=new Padding(0,UiScale.Px(2,1),UiScale.Px(4,3),0);
        foreach(var button in _tags.Controls.OfType<RoundedButton>())
        {
            button.Font=pillFont;
            var baseW=button.Name=="ShowSoundEffectsTracks"?156:100;
            var minW=button.Name=="ShowSoundEffectsTracks"?138:90;
            var measured=TextRenderer.MeasureText(button.Text,pillFont).Width+UiScale.Px(44,38);
            var targetW=UiScale.Scale>=0.99f?UiScale.Px(baseW,minW):Math.Max(UiScale.Px(baseW,minW),measured);
            button.Size=new(targetW,pillH);
            button.Margin=margin;
            button.Invalidate();
        }
        PerformLayout();
    }
    protected override void OnPaintBackground(PaintEventArgs e)=>WindowTheme.ClearCanvas(e.Graphics,WindowTheme.TimelineSurface);
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);if(_tags is not null)_tags.SetBounds(0,0,Math.Max(1,Width),UiScale.Px(40,30));
    }
}
