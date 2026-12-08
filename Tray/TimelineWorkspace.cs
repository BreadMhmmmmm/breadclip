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
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    private TimelineSplitStage? _splitStage;
    private readonly Control _preview,_deck;
    private Control? _inspector;
    private bool _inspectorExpanded=true,_inspectorRight;
    internal Control Deck => _deck;
    internal int PreviewHeight=>_preview.Height;
    internal void ConfigureInspector(Control inspector,bool expanded,bool right)
    {
        _inspector=inspector;_inspectorExpanded=expanded;_inspectorRight=right;
        if(inspector.Parent!=this)Controls.Add(inspector);
        inspector.Dock=DockStyle.None;inspector.BringToFront();_paneGrip.BringToFront();
        EndPaneMotion();PerformLayout();
    }
    // The pane edge follows the pointer, then a spring carries it open or shut.
    // Only its stage moves; the real controls are laid out once, at rest.
    private readonly UiSpring _pane;
    private readonly PaneGrip _paneGrip;
    private double? _paneWidth;
    private TaskCompletionSource? _paneDone;
    private bool _paneActive;
    private double PaneScale=>DeviceDpi/96d;
    private int PaneGap=>(int)Math.Round(14*PaneScale);
    internal int OpenPaneWidth=>Math.Max(0,Math.Min((int)Math.Round(PreviewEditor.PaneWidth(Width/PaneScale)*PaneScale),Width-PaneGap-180));
    internal int ClosedPaneWidth=>Math.Min(OpenPaneWidth,(int)Math.Round(EditorToolRail.WidthFor((int)Math.Round(OpenPaneWidth/PaneScale))*PaneScale));
    private int RestingPaneWidth=>_restingOpen?OpenPaneWidth:ClosedPaneWidth;
    private double PaneWidth=>_paneWidth??RestingPaneWidth;
    private double PaneFraction=>_inspector is null?0:OpenPaneWidth<=ClosedPaneWidth?_inspectorExpanded?1:0:Math.Clamp((PaneWidth-ClosedPaneWidth)/(OpenPaneWidth-ClosedPaneWidth),0,1);
    internal bool PaneMoving=>_paneActive;
    internal Task PaneMotion=>_paneDone?.Task??Task.CompletedTask;
    internal event Action? PaneDragStarted;
    internal event Action<bool,double>? PaneReleased;
    internal event Action? PaneToggled;
    internal event Action? PaneRested;
    // The layout on the real controls, which changes only when the pane is at rest.
    private bool _restingOpen=true;
    private PaneStage? _stage;
    private (EditorToolRail Rail,Control Tools)? _paneParts;
    private Rectangle PaneRow=>RectangleToScreen(new Rectangle(0,0,Width,Math.Max(1,_preview.Height)));
    internal PaneStage? Stage=>_stage;
    internal Control DeckHost => _deck;
    internal void SetPaneParts(EditorToolRail rail,Control tools)=>_paneParts=(rail,tools);
    internal void PrepareStage()
    {
        if(IsDisposed||!Visible||FindForm() is not{Visible:true} owner)return;
        _stage??=new PaneStage();_stage.Prepare(owner,PaneRow);
    }
    // Pictures what is on screen now. Everything after this happens on the stage.
    internal void RaiseStage(bool toolChanged=false)
    {
        if(_stage is{Up:true} up){if(_paneParts is{} moved){if(toolChanged)up.PictureTools(moved.Tools);up.PictureRail(moved.Rail,moved.Tools);}return;}
        if(!UiMotion.Enabled||_paneParts is not{} parts||FindForm() is not{Visible:true} owner)return;
        _stage??=new PaneStage{Grip=_paneGrip.Bar};_stage.Grip=_paneGrip.Bar;
        _stage.Raise(owner,PaneRow,Preview,parts.Tools,parts.Rail,_inspectorRight,OpenPaneWidth,ClosedPaneWidth,PaneGap,PaneWidth);
    }
    private ClipPreview? Preview=>_preview.Controls.OfType<ClipPreview>().FirstOrDefault();
    internal Task SpringInspector(bool expanded,double? velocity=null,bool toolChanged=false)
    {
        var from=PaneWidth;_paneWidth=from;_inspectorExpanded=expanded;_paneGrip.Describe(expanded);
        _paneDone??=new(TaskCreationOptions.RunContinuationsAsynchronously);var done=_paneDone.Task;
        RaiseStage(toolChanged);
        if(!_pane.Running)_pane.Place(from);
        _paneActive=true;
        _pane.To(expanded?OpenPaneWidth:ClosedPaneWidth,velocity,.36,velocity is{} speed&&Math.Abs(speed)>400?.86:1);
        return done;
    }
    private void MovePane(double width)
    {
        _paneWidth=width;if(_stage is not{Up:true} stage)return;
        stage.SyncBounds(PaneRow);
        stage.Grip=_paneGrip.Bar;stage.Move(width);
    }
    private Rectangle? PictureBoundsInWorkspace(ClipPreview? preview)
    {
        if (preview is null) return null;
        var host = preview.Controls.Find("VideoSurface", true).FirstOrDefault();
        if (host is null || !host.IsHandleCreated) return null;
        var picture = preview.DisplayedPictureBounds;
        if (picture.Width <= 1 || picture.Height <= 1) return null;
        return RectangleToClient(host.RectangleToScreen(picture));
    }
    private void SyncStageSettled(PaneStage stage)
    {
        stage.Grip = _paneGrip.Bar;
        stage.SyncSettled(PaneRow, _preview.Bounds, PictureBoundsInWorkspace(Preview), _paneGrip.Bounds, RestingPaneWidth);
    }
    private void PaneSettled()
    {
        EndPaneMotion(hold:true);_=LowerStageAsync();
    }
    // A new movement may start while the last one is being handed over; the stage then simply stays.
    private async Task LowerStageAsync()
    {
        var request=++_lowering;
        if(_stage is{Up:true} stage)
        {
            await stage.SettledAsync(()=>Preview, ()=>SyncStageSettled(stage));
            if(IsDisposed||request!=_lowering||_paneActive)return;
            if(Environment.GetEnvironmentVariable("PANE_TRACE")=="1")
                Console.WriteLine($"pane-trace: stage={stage.Bounds} row={PaneRow} shown={stage.Shown:F1} rest={RestingPaneWidth} preview={_preview.Bounds} grip={_paneGrip.Bounds} pic={PictureBoundsInWorkspace(Preview)}");
            stage.Lower();
        }
        var done=_paneDone;_paneDone=null;done?.TrySetResult();
    }
    // The real controls take their new places and paint while the stage still covers them.
    private bool _endingPane;private int _lowering;
    private void EndPaneMotion(bool hold=false)
    {
        if(_endingPane)return;_endingPane=true;
        try
        {
            _pane.Settle();_paneWidth=null;_paneActive=false;_restingOpen=_inspectorExpanded;
            PaneRested?.Invoke();PerformLayout();
            if(_stage is{Up:true} stage)
            {
                if(IsHandleCreated)RedrawWindow(Handle,0,0,0x0181);
                stage.Watch(Preview);SyncStageSettled(stage);stage.Draw();if(!hold)stage.Lower();
            }
        }
        finally{_endingPane=false;}
    }
    private void DragPane(double width)
    {
        // Catching a moving pane ends that movement here; the release starts a new one.
        _paneActive=true;
        _pane.Set(Math.Max(ClosedPaneWidth,UiSpring.Rubber(width,ClosedPaneWidth,OpenPaneWidth,Math.Max(1,OpenPaneWidth-ClosedPaneWidth)/2d)));
    }
    private readonly WaveformTimeline _timeline;
    private IReadOnlyDictionary<string,Rectangle>? _previousTracks;
    private readonly TimelineResizeGrip _grip;
    private double? _manualHeight;
    private double _automaticHeight=252;
    private bool _layout,_layoutAgain;
    private readonly UiTransition _trackTransition = new();
    private int _trackVersion, _previousSplit;
    private Rectangle? _previousPage;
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
        _pane=new(0,MovePane,PaneSettled,.5);
        _grip=new TimelineResizeGrip(this);_paneGrip=new PaneGrip(this);Controls.AddRange([preview,deck,_grip,_paneGrip,_trackTransition]);_grip.BringToFront();
    }
    protected override void OnPaintBackground(PaintEventArgs args)=>WindowTheme.ClearCanvas(args.Graphics,WindowTheme.TimelineBackground);
    internal void PrepareTrackChange()
    {
        _pane.Settle();
        _previousPage=_timeline.ChangingPage is{} turn?RectangleToClient(turn.Page.RectangleToScreen(turn.Page.ClientRectangle)):null;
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
        // From top to bottom. The height alone says whether a row stays, arrives or leaves.
        static int Rank(string key)=>key=="ruler"?0:key=="video"?1:key.StartsWith("effect-",StringComparison.Ordinal)?2:3;
        var rows=before.Keys.Union(after.Keys).OrderBy(Rank).ThenBy(key=>Rank(key)==2?int.Parse(key[7..]):after.TryGetValue(key,out var place)?place.Y:-1).Select(key=>
        {
            var first=before.GetValueOrDefault(key);var last=after.GetValueOrDefault(key);
            if(!before.ContainsKey(key))first=new(last.X,last.Y,last.Width,0);
            if(!after.ContainsKey(key))last=new(first.X,first.Y,first.Width,0);
            return new ToolDisclosureItem(key,first,last,0,0);
        }).ToArray();
        var page=_timeline.ChangingPage is{} turn&&_previousPage is{} old?new PageTurn(old,RectangleToClient(turn.Page.RectangleToScreen(turn.Page.ClientRectangle)),turn.Direction):null;
        var viewport=RectangleToClient(_timeline.Parent!.RectangleToScreen(_timeline.Parent.ClientRectangle));
        TimelinePreview? resize=null;
        var preview=_preview.Controls.OfType<ClipPreview>().FirstOrDefault();
        if(preview is not null&&_previousPicture.Width>0&&_previousPicture.Height>0)
        {
            var host=preview.Controls.Find("VideoSurface",true).Single();var controls=preview.Controls.Find("PreviewTransport",true).Single();
            resize=new(_previousPicture,_previousVideo,RectangleToClient(host.RectangleToScreen(host.ClientRectangle)),_previousControls,RectangleToClient(controls.RectangleToScreen(controls.ClientRectangle)),new Rectangle(0,_previousSplit-_grip.Height,Width,_grip.Height),
                preview.CaptureTransport(this).Where(pair=>_previousTransport?.ContainsKey(pair.Key)==true).Select(pair=>new TransportMotion(pair.Key,_previousTransport![pair.Key],pair.Value)).ToArray(),preview.BackColor,_previousPreviewFrame,_preview.Bounds);
        }
        await _trackTransition.RevealAsync(this,version,new(_previousSplit,_deck.Top,Height,Tracks:rows,TrackViewport:viewport,Preview:resize,Cursor:new(_previousCursor,_timeline.CursorBounds(this)),Page:page,EmptyRow:_timeline.PaintEmptyRow));
        if(!_trackTransition.CoversNativeVideo&&!_timeline.AnalyzingAudio)_timeline.RevealFilmstrip();
    }
    private int _rowLayoutHeight;
    protected override void OnSizeChanged(EventArgs e)
    {if(_paneActive&&!_endingPane)PaneSettled();if(Height!=_rowLayoutHeight){_rowLayoutHeight=Height;_timeline?.ReleaseRowHeights();}base.OnSizeChanged(e);}
    protected override void OnVisibleChanged(EventArgs e)
    { if(!Visible){_trackTransition.Cancel();if(_paneActive&&!_endingPane)PaneSettled();}else if(_stage is null&&IsHandleCreated)System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,PrepareStage);base.OnVisibleChanged(e); }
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
        // The same limit applies open and shut, so moving the pane never moves the timeline.
        var previewMinimum=(_inspector is null?240:300)*DeviceDpi/96;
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
            for (var pass = 0; pass < 3; pass++)
            {
                _layoutAgain=false;
                var scale=DeviceDpi/96d;var grip=GripHeight;
                // Every audio track shows without scrolling unless that would take half the window.
                var bottom=ClampHeight((int)Math.Round(_manualHeight*scale??Math.Min(_automaticHeight*scale,Height*.48)));
                var top=Math.Max(0,Height-grip-bottom);
                var previewBox=new Rectangle(0,0,Width,top);
                if(_inspector is{} inspector)
                {
                    var gap=PaneGap;
                    // Keep the upper row filled, including when the tools collapse.
                    // Letterboxing belongs to the video surface, not the workspace.
                    var paneWidth=RestingPaneWidth;
                    var previewWidth=Math.Max(1,Width-paneWidth-gap);
                    var previewX=_inspectorRight?0:Width-previewWidth;
                    var paneX=_inspectorRight?Width-paneWidth:0;
                    inspector.SetBounds(paneX,0,paneWidth,top);
                    _paneGrip.SetBounds(_inspectorRight?paneX-gap:paneWidth,0,gap,top);
                    previewBox=new Rectangle(previewX,0,previewWidth,top);
                    bottom=Math.Max(0,Height-top-grip);
                }
                SetSplitBounds(previewBox,new(0,top,Width,grip),new(0,top+grip,Width,bottom));
                if(!_layoutAgain)break;
            }
        }
        finally{_layout=false;_layoutAgain=false;}
        base.OnLayout(e);
        // Moving child HWNDs can copy their previous pixels into the new deck.
        // Repaint the whole split on this frame, including the vacated grip.
        if(IsHandleCreated&&!_trackTransition.CoversNativeVideo&&FindForm() is not RecorderWindow{EditorLayoutCovered:true}&&!(beforeGrip==_grip.Bounds&&beforeDeck==_deck.Bounds)&&(beforePreview!=_preview.Bounds||beforeGrip!=_grip.Bounds||beforeDeck!=_deck.Bounds))
            RedrawWindow(Handle,0,0,FindForm() is RecorderWindow { IsDragResizing: true } ? 0x0081u : 0x0185u); // Invalidate/erase/update every child HWND now.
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
    protected override void Dispose(bool disposing){if(disposing){_splitStage?.Dispose();_stage?.Dispose();_pane.Dispose();_paneDone?.TrySetResult();}base.Dispose(disposing);}

    // Pull the pane's edge, flick it, or click it.
    private sealed class PaneGrip:Control
    {
        private readonly TimelineWorkspace _owner;
        private readonly PointerSpeed _speed=new();
        private readonly UiSpring _size;
        private int _startX;private double _startWidth,_target;
        private bool _pressed,_hover,_pending;private UiFrameClock? _frames;
        internal bool Dragging{get;private set;}
        internal PaneGrip(TimelineWorkspace owner)
        {
            _owner=owner;Name="ResizeEditorPane";Cursor=Cursors.SizeWE;TabStop=true;AccessibleRole=AccessibleRole.Grip;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            _size=new(44,_=>{Invalidate();if(_owner._stage is{Up:true} stage){stage.Grip=Bar;stage.Move(stage.Shown);}});Describe(true);
        }
        internal void Describe(bool expanded){AccessibleName=expanded?"Hide editing tools":"Show editing tools";AccessibleDescription="Drag or click to hide or show the editing tools.";}
        private double Direction=>_owner._inspectorRight?-1:1;
        internal (double Length,Color Color) Bar=>(_size.Value,_pressed||Focused?WindowTheme.Text:_hover?WindowTheme.TimelineSecondary:WindowTheme.Blend(WindowTheme.TimelineBackground,WindowTheme.TimelineSecondary,.55));
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);if(e.Button!=MouseButtons.Left||_owner._inspector is null||!Enabled)return;
            _pressed=true;Dragging=false;_startX=Cursor.Position.X;_startWidth=_owner.PaneWidth;_speed.Begin(_startX,0);Capture=true;
            _size.To(72,response:.25);Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);if(!_pressed)return;
            var x=PointToScreen(e.Location).X;_speed.Add(x,0);
            if(!Dragging){if(Math.Abs(x-_startX)<4)return;Dragging=true;_startX=x;_startWidth=_owner.PaneWidth;_owner.PaneDragStarted?.Invoke();}
            _target=_startWidth+(x-_startX)*Direction;_pending=true;
            if(_frames is null){_frames=UiFrameClock.Current;_frames.Subscribe(Follow,interactive:true,highRefresh:true);}
        }
        private void Follow(){if(!_pending)return;_pending=false;_owner.DragPane(_target);}
        private void StopFrames(){var frames=_frames;_frames=null;frames?.Unsubscribe(Follow);}
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);if(e.Button!=MouseButtons.Left||!_pressed)return;
            var dragged=Dragging;Follow();End();Capture=false;
            if(!dragged){_owner.PaneToggled?.Invoke();return;}
            var velocity=_speed.Read().X*Direction;var rest=_owner.PaneWidth+UiSpring.Project(velocity);
            _owner.PaneReleased?.Invoke(rest>(_owner.OpenPaneWidth+_owner.ClosedPaneWidth)/2d,velocity);
        }
        private void End(){StopFrames();_pressed=Dragging=false;_size.To(_hover?72:44);Invalidate();}
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);if(Capture||!_pressed)return;
            var dragged=Dragging;End();if(dragged)_owner.PaneReleased?.Invoke(_owner.PaneFraction>.5,0);
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);_hover=true;_size.To(72);}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);_hover=false;if(!_pressed)_size.To(44);}
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
        protected override bool IsInputKey(Keys keys)=>(keys&Keys.KeyCode) is Keys.Left or Keys.Right||base.IsInputKey(keys);
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            var open=e.KeyCode==(_owner._inspectorRight?Keys.Left:Keys.Right);var close=e.KeyCode==(_owner._inspectorRight?Keys.Right:Keys.Left);
            if(e.KeyCode==Keys.Enter||open&&!_owner._inspectorExpanded||close&&_owner._inspectorExpanded){e.Handled=true;_owner.PaneToggled?.Invoke();}
        }
        protected override void OnPaintBackground(PaintEventArgs e)=>WindowTheme.ClearCanvas(e.Graphics,WindowTheme.TimelineBackground);
        protected override void OnPaint(PaintEventArgs e)
        {
            var scale=DeviceDpi/96f;var length=(float)Math.Min(Height,_size.Value*scale);
            e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var gap=Math.Min(Width,_owner.PaneGap);var left=_owner._inspectorRight?Width-gap:0;
            using var bar=WindowTheme.Round(new RectangleF(left+gap/2f-2*scale,(Height-length)/2f,4*scale,length),(int)(2*scale));
            using var fill=new SolidBrush(Bar.Color);
            e.Graphics.FillPath(fill,bar);
        }
        protected override void Dispose(bool disposing){if(disposing){StopFrames();_size.Dispose();}base.Dispose(disposing);}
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
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            _resizePending = false;
            _lastY = PointToScreen(e.Location).Y;
            _targetHeight = _startHeight = _owner.TimelineHeight;
            _startWasManual = _owner.ManuallySized;
            _dragging = true;
            Capture = true;
            Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging) return;
            var y = PointToScreen(e.Location).Y;
            if (y == _lastY && _owner._splitStage is not { Up: true }) return;
            if (_owner._splitStage is not { Up: true } && UiMotion.Enabled && _owner.Visible && _owner.IsHandleCreated && _owner.FindForm() is { Visible: true } form)
            {
                _owner._splitStage ??= new TimelineSplitStage();
                _owner._splitStage.Raise(form, _owner.RectangleToScreen(_owner.ClientRectangle), _owner.Preview, _owner._inspector, _owner._deck,
                    _owner._inspectorRight, _owner.RestingPaneWidth, _owner.PaneGap, _owner.GripHeight, _owner._paneGrip.Bar, _targetHeight);
                if (!Capture) Capture = true;
            }
            _targetHeight = _owner.ClampHeight(_targetHeight + _lastY - y);
            _lastY = y;
            _resizePending = true;
            if (_frames is null) { _frames = UiFrameClock.Current; _frames.Subscribe(ApplyResize, interactive: true, highRefresh: true); }
        }
        private void ApplyResize()
        {
            if (!_dragging || !_resizePending) return;
            _resizePending = false;
            if (_owner._splitStage is { Up: true } stage) stage.Move(_targetHeight);
            else _owner.ResizeTimeline(_targetHeight);
        }
        private void StopFrames(){var frames=_frames;_frames=null;frames?.Unsubscribe(ApplyResize);}
        private void FinishStage(int height, bool restoreAuto = false)
        {
            if (restoreAuto) _owner.ResetSize();
            else _owner.ResizeTimeline(height);
            if (_owner._splitStage is { Up: true } stage)
            {
                if (_owner.IsHandleCreated) RedrawWindow(_owner.Handle, 0, 0, 0x0185);
                DwmFlush();
                stage.Lower();
            }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            StopFrames();
            _dragging = false;
            Capture = false;
            FinishStage(_targetHeight);
            Invalidate();
            _owner.SizeCommitted?.Invoke();
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture)
            {
                StopFrames();
                if (_dragging) { _dragging = false; FinishStage(_targetHeight); }
            }
            base.OnMouseCaptureChanged(e);
            Invalidate();
        }
        protected override void OnDoubleClick(EventArgs e){base.OnDoubleClick(e);_owner.ResetSize();}
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);_hover=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);_hover=false;Invalidate();}
        protected override bool IsInputKey(Keys keys)=>(keys&Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Home or Keys.Escape||base.IsInputKey(keys);
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if(e.KeyCode is Keys.Up or Keys.Down){_owner.ResizeTimeline(_owner.TimelineHeight+(e.KeyCode==Keys.Up?1:-1)*(e.Shift?48:16)*DeviceDpi/96);e.Handled=true;}
            else if(e.KeyCode==Keys.Home){_owner.ResetSize();e.Handled=true;}
            else if(e.KeyCode==Keys.Escape&&_dragging){StopFrames();_dragging=false;Capture=false;FinishStage(_startHeight,restoreAuto:!_startWasManual);e.Handled=true;}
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
    private readonly Control _tags,_zoom;
    internal TimelineControlsBar(Control tags,Control zoom)
    {Name="TimelineControls";Dock=DockStyle.Top;Height=42;_tags=tags;_zoom=zoom;BackColor=WindowTheme.TimelineSurface;Controls.AddRange([tags,zoom]);}
    internal void ApplyUiScale()
    {
        Height=UiScale.Px(42,32);
        var pillH=UiScale.Px(30,24);
        var pillFont=UiScale.Font(9.5f,minPt:7.5f);
        var margin=new Padding(0,UiScale.Px(6,4),UiScale.Px(6,4),0);
        foreach(var button in _tags.Controls.OfType<RoundedButton>())
        {
            button.Font=pillFont;
            button.Size=new(TextRenderer.MeasureText(button.Text,pillFont,Size.Empty,TextFormatFlags.NoPadding).Width+UiScale.Px(48,42),pillH);
            button.Margin=margin;
            button.Invalidate();
        }
        foreach(var button in _zoom.Controls.OfType<RoundedButton>()){button.Size=new(UiScale.Px(32,26),pillH);button.Margin=new(0,UiScale.Px(6,4),UiScale.Px(2,1),0);}
        PerformLayout();
    }
    protected override void OnPaintBackground(PaintEventArgs e)=>WindowTheme.ClearCanvas(e.Graphics,WindowTheme.TimelineSurface);
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);if(_zoom is null)return;
        var zoom=_zoom.Controls.Cast<Control>().Sum(c=>c.Width+c.Margin.Horizontal)+UiScale.Px(14,10);
        _tags.SetBounds(0,0,Math.Max(1,Width-zoom),UiScale.Px(40,30));_zoom.SetBounds(Math.Max(0,Width-zoom),0,zoom,UiScale.Px(40,30));
    }
}
