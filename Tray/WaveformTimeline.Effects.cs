using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

// Before and After are how much further each edge can be pulled, for a sound that has only so much audio.
internal sealed record TimelineEffect(double Start,double End,string Label,double Before=double.MaxValue,double After=double.MaxValue);

internal sealed partial class WaveformTimeline
{
    private readonly Font _effectIconFont=new("Segoe Fluent Icons",11);
    private readonly TimelineEffect[][] _effects=[[],[],[],[],[],[]];
    private bool _showZoom,_showSpeed,_showFilters,_showSounds,_showText,_showBlur;
    // From the top: zoom, speed, filters, text, blur, sound effects.
    private static readonly int[] Lanes=[1,2,3,5,6,4];
    // Sounds, words and hidden areas may share the same moment.
    private static bool Overlaps(int lane)=>lane>=4;
    private static string LaneName(int lane)=>lane switch{1=>"Zoom",2=>"Speed",4=>"Sound effects",5=>"Text",6=>"Blur",_=>"Filters"};
    private int _selectedMotion,_selectedEffect=-1,_motionDrag,_motionIndex=-1,_dragLane;
    private double _motionAnchor,_gapStart,_gapEnd;
    private TimelineEffect[]? _beforeDrag;
    private TimelineEffect? _newEffect;
    private int AudioTop=>ZoomTop+MotionRows*MotionHeight;
    private int ZoomTop=>RulerHeight+(_videoVisible?VideoHeight:0);
    internal event Action? MotionEditStarted;
    internal event Action<int,int,TimelineEffect?>? EffectEdited;
    internal event Action<int,int>? EffectSelected;
    internal event Action<int,int>? ZoomFocusNudged;
    internal event Action? EffectSelectionCleared;
    internal event Action<int,int,Point>? EffectMenuRequested;
    internal bool MotionHeld=>_motionDrag!=0;
    internal (int Lane,int Index) SelectedMotion=>(_selectedMotion,_selectedEffect);
    internal bool HasMotionSelection=>_selectedMotion!=0||_motionDrag!=0;
    internal void SetEffects(IReadOnlyList<TimelineEffect> zoom,IReadOnlyList<TimelineEffect> speed,IReadOnlyList<TimelineEffect> filters)
    {
        _effects[0]=zoom.ToArray();_effects[1]=speed.ToArray();_effects[2]=filters.ToArray();
        if(_selectedMotion>0&&_selectedEffect>=_effects[_selectedMotion-1].Length)ClearMotionSelection();Invalidate();
    }
    internal event Action<string,double>? SoundDropped;
    internal void SetSoundEffects(IReadOnlyList<TimelineEffect> sounds){_effects[3]=sounds.ToArray();Invalidate();}
    internal void SetOverlays(IReadOnlyList<TimelineEffect> texts,IReadOnlyList<TimelineEffect> blurs)
    {
        _effects[4]=texts.ToArray();_effects[5]=blurs.ToArray();
        if(_selectedMotion>=5&&_selectedEffect>=_effects[_selectedMotion-1].Length)ClearMotionSelection();Invalidate();
    }
    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);e.Effect=SoundId(e.Data) is not null?DragDropEffects.Copy:DragDropEffects.None;
    }
    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        e.Effect=SoundId(e.Data) is not null&&_showSounds&&MotionLane(PointToClient(new(e.X,e.Y)).Y)==4?DragDropEffects.Copy:DragDropEffects.None;
    }
    protected override void OnDragDrop(DragEventArgs e)
    {
        base.OnDragDrop(e);
        if(!_showSounds||MotionLane(PointToClient(new(e.X,e.Y)).Y)!=4)return;
        if(SoundId(e.Data) is {} id)
            SoundDropped?.Invoke(id,SnapMotion(TimeAt(PointToClient(new(e.X,e.Y)).X)));
    }
    // Where a carried sound would land, or nothing when it is not over the sounds track.
    internal double? SoundTimeAt(Point screen)
    {
        var at=PointToClient(screen);
        return _showSounds&&Visible&&ClientRectangle.Contains(at)&&MotionLane(at.Y)==4?SnapMotion(TimeAt(at.X)):null;
    }
    private static string? SoundId(IDataObject? data)
    {
        var text=data?.GetData(DataFormats.UnicodeText) as string;
        return text is not null&&text.StartsWith("BreadClip.Sound/",StringComparison.Ordinal)&&Guid.TryParseExact(text[16..],"N",out _)?text[16..]:null;
    }
    internal bool Shown(int lane)=>lane switch{1=>_showZoom,2=>_showSpeed,3=>_showFilters,5=>_showText,6=>_showBlur,_=>_showSounds};
    private int LaneTop(int lane)=>ZoomTop+Lanes.TakeWhile(l=>l!=lane).Count(Shown)*MotionHeight;
    private int MotionLane(int y)=>Lanes.FirstOrDefault(l=>Shown(l)&&y>=LaneTop(l)&&y<LaneTop(l)+MotionHeight);
    private double FrameSeconds=>1/Math.Clamp(double.IsFinite(FrameRate)?FrameRate:30,1,240);
    private double SnapMotion(double seconds)=>Math.Clamp(Math.Round(seconds/FrameSeconds)*FrameSeconds,0,_duration);
    // Where each part of a block is. A block too small to hold keeps its true length,
    // and gets its handles, name and delete button outside it.
    private readonly record struct BlockShape(RectangleF Body,RectangleF Hold,RectangleF Left,RectangleF Right,RectangleF Label,RectangleF Delete,bool Small);
    private enum BlockPart{None,Body,Left,Right,Delete}
    private bool _hoverDeleteEffect;
    private int _hoverLane,_hoverEffect=-1;
    private float BlockScale=>DeviceDpi/96f;
    internal double ShortestBlock=>Math.Max(FrameSeconds,InstantReplay.Poc.Encoding.VideoEdit.ShortestEffect);
    private BlockShape Shape(int lane,TimelineEffect r,bool selected)
    {
        var s=BlockScale;var top=LaneTop(lane)+6f;var height=MotionHeight-12f;
        if(lane>=5){var(level,levels)=Level(lane,r);if(levels>1){var each=(height+2*s)/levels;top+=level*each;height=each-2*s;}}
        float x=X(r.Start),width=Math.Max(3*s,X(r.End)-x);
        var body=new RectangleF(x,top,width,height);var small=width<60*s;var cross=Math.Min(18*s,height);var crossTop=top+(height-cross)/2;
        if(!small)
        {
            // A long block that runs out of view keeps its name and delete button in view.
            var shownLeft=Math.Max(x,LabelWidth);var shownRight=Math.Min(x+width,PaintSize.Width-RightInset);
            var delete=new RectangleF(shownRight-cross-16*s,crossTop,cross,cross);
            return new(body,body,new(x-5*s,top,17*s,height),new(x+width-12*s,top,17*s,height),RectangleF.FromLTRB(shownLeft+16*s,top,Math.Max(shownLeft+17*s,delete.Left-4*s),top+height),delete,false);
        }
        var half=Math.Max(width/2,12*s);var middle=x+width/2;var hold=new RectangleF(middle-half,top,half*2,height);
        var left=new RectangleF(hold.Left-16*s,top,16*s,height);var right=new RectangleF(hold.Right,top,16*s,height);
        var words=TextRenderer.MeasureText(r.Label,Font,Size.Empty,TextFormatFlags.NoPadding).Width+6*s;
        var beside=selected?right.Right+6*s:body.Right+8*s;
        if(beside+words+cross+6*s>PaintSize.Width-RightInset)beside=(selected?left.Left-6*s:body.Left-8*s)-words-cross-4*s;
        return new(body,hold,left,right,new(beside,top,words,height),new(beside+words+2*s,crossTop,cross,cross),true);
    }
    // Words or blurs that share a moment stand above each other in their row, up to three deep.
    private (int Level,int Levels) Level(int lane,TimelineEffect block)
    {
        var blocks=_effects[lane-1];if(blocks.Length<2)return(0,1);
        var ends=new double[3];var own=0;var levels=1;
        for(var i=0;i<blocks.Length;i++)
        {
            var at=Array.FindIndex(ends,end=>end<=blocks[i].Start+1e-6);if(at<0)at=2;
            ends[at]=Math.Max(ends[at],blocks[i].End);levels=Math.Max(levels,at+1);if(ReferenceEquals(blocks[i],block))own=at;
        }
        return(own,levels);
    }
    private bool ShowsDelete(int lane,int index)=>_selectedMotion==lane&&_selectedEffect==index||_hoverLane==lane&&_hoverEffect==index;
    private (int Index,BlockPart Part) BlockAt(int lane,Point at)
    {
        if(lane==0)return(-1,BlockPart.None);
        var effects=_effects[lane-1];var selected=_selectedMotion==lane&&_selectedEffect<effects.Length?_selectedEffect:-1;
        // The chosen block and the one under the pointer come first, so their outside parts can be reached.
        foreach(var index in new[]{selected,_hoverLane==lane&&_hoverEffect<effects.Length?_hoverEffect:-1})
            if(index>=0&&Shape(lane,effects[index],index==selected).Delete.Contains(at))return(index,BlockPart.Delete);
        if(selected>=0)
        {
            var shape=Shape(lane,effects[selected],true);
            if(shape.Small){if(shape.Hold.Contains(at))return(selected,BlockPart.Body);if(shape.Left.Contains(at))return(selected,BlockPart.Left);if(shape.Right.Contains(at))return(selected,BlockPart.Right);}
        }
        var best=-1;var near=float.MaxValue;
        for(var i=0;i<effects.Length;i++)
        {
            var shape=Shape(lane,effects[i],i==selected);var gap=Math.Max(0,Math.Max(shape.Body.Left-at.X,at.X-shape.Body.Right));
            if((shape.Hold.Contains(at)||!shape.Small&&(shape.Left.Contains(at)||shape.Right.Contains(at)))&&gap<=near){near=gap;best=i;}
        }
        if(best<0)return(-1,BlockPart.None);
        var found=Shape(lane,effects[best],best==selected);
        return(best,found.Small?BlockPart.Body:found.Left.Contains(at)?BlockPart.Left:found.Right.Contains(at)?BlockPart.Right:BlockPart.Body);
    }
    private void HoverBlock(int lane,int index,bool delete)
    {
        if(index<0)lane=0;if(_hoverLane==lane&&_hoverEffect==index&&_hoverDeleteEffect==delete)return;
        var old=_hoverLane;_hoverLane=lane;_hoverEffect=index;_hoverDeleteEffect=delete;InvalidateLane(old);if(lane!=old)InvalidateLane(lane);
    }
    private void InvalidateLane(int lane){if(lane>0&&Shown(lane))Invalidate(new Rectangle(LabelWidth,LaneTop(lane),Math.Max(1,Width-LabelWidth),MotionHeight));}
    internal void DeleteSelectedMotion()
    {
        if(_selectedMotion==0||_selectedEffect<0)return;
        var(lane,index)=(_selectedMotion,_selectedEffect);MotionEditStarted?.Invoke();HoverBlock(0,-1,false);EffectEdited?.Invoke(lane,index,null);ClearMotionSelection();Invalidate();
    }
    internal void SelectMotion(int lane,int index,bool quiet=false)
    {
        if(lane is <1 or >6||index < -1||index>=_effects[lane-1].Length)return;
        _selectedMotion=lane;_selectedEffect=index;_hoverDeleteEffect=false;if(!quiet)EffectSelected?.Invoke(lane,index);
        AccessibilityNotifyClients(AccessibleEvents.Selection,-1);Invalidate();
    }
    internal void ClearMotionSelection(){var hadSelection=_selectedMotion!=0;_selectedMotion=0;_selectedEffect=-1;_hoverDeleteEffect=false;if(hadSelection)EffectSelectionCleared?.Invoke();}
    private int _motionPressX;
    private bool _motionMoved;
    private double? _snapLine;
    private double _magnetHead;
    private TimelineEffect? _soundGhost;
    // A carried sound shows its real length where it would land.
    internal void ShowSoundGhost(TimelineEffect? ghost){if(_soundGhost==ghost)return;_soundGhost=ghost;InvalidateLane(4);}
    private bool BeginMotionDrag(MouseEventArgs e)
    {
        var lane=MotionLane(e.Y);if(lane==0){ClearMotionSelection();return false;}
        var(index,part)=BlockAt(lane,e.Location);
        if(part==BlockPart.Delete){SelectMotion(lane,index,true);DeleteSelectedMotion();return true;}
        _drag=0;_dragLane=lane;_motionPressX=e.X;_motionMoved=false;_snapLine=null;_motionAnchor=Math.Clamp(TimeAt(e.X),0,_duration);_newEffect=null;_motionIndex=index;_magnetHead=_position;
        var ranges=_effects[lane-1];
        _motionDrag=index<0?4:part==BlockPart.Left?2:part==BlockPart.Right?3:1;
        if(index>=0)SelectMotion(lane,index);else ClearMotionSelection();
        MotionEditStarted?.Invoke();_beforeDrag=ranges.ToArray();
        if(index<0)
        {
            _motionAnchor=SnapMotion(_motionAnchor);
            _gapStart=ranges.Where(r=>r.End<=_motionAnchor).Select(r=>r.End).DefaultIfEmpty(0).Max();
            _gapEnd=ranges.Where(r=>r.Start>=_motionAnchor).Select(r=>r.Start).DefaultIfEmpty(_duration).Min();
            if(Overlaps(lane)){_gapStart=0;_gapEnd=_duration;}
        }
        Capture=true;return true;
    }
    // Edges rest on the playhead, the trim, a marker or another block when they come close. Alt moves freely.
    private double? Magnet(params double[] edges)
    {
        if((ModifierKeys&Keys.Alt)!=0)return null;
        var reach=6*BlockScale*SecondsPerPixel;double? shift=null;_snapLine=null;
        var targets=new List<double>{_magnetHead,_start,_end};targets.AddRange(_markers.Select(m=>m.Seconds));
        foreach(var lane in Lanes)if(Shown(lane))for(var i=0;i<_effects[lane-1].Length;i++)if(lane!=_dragLane||i!=_motionIndex){targets.Add(_effects[lane-1][i].Start);targets.Add(_effects[lane-1][i].End);}
        foreach(var edge in edges)foreach(var target in targets)
            if(Math.Abs(target-edge)<=reach&&(shift is null||Math.Abs(target-edge)<Math.Abs(shift.Value))){shift=target-edge;_snapLine=target;}
        return shift;
    }
    private bool MoveMotionDrag(MouseEventArgs e)
    {
        if(_motionDrag==0)
        {
            var lane=MotionLane(e.Y);if(lane==0||e.X<LabelWidth){HoverBlock(0,-1,false);return false;}
            var(index,part)=BlockAt(lane,e.Location);HoverBlock(lane,index,part==BlockPart.Delete);
            Cursor=part switch{BlockPart.Delete=>Cursors.Hand,BlockPart.Left or BlockPart.Right=>Cursors.SizeWE,BlockPart.Body=>Cursors.SizeAll,_=>lane==4?Cursors.Default:Cursors.Cross};return true;
        }
        // A click chooses a block. Only a real pull changes it.
        if(!_motionMoved){if(Math.Abs(e.X-_motionPressX)<3*BlockScale)return true;_motionMoved=true;}
        var time=TimeAt(e.X);var ranges=_effects[_dragLane-1];var snapped=_snapLine;_snapLine=null;double? show=null;
        if(_motionDrag==4)
        {
            if(_dragLane==4){Position=TimeSpan.FromSeconds(time);SeekRequested?.Invoke(Position);return true;}
            time=SnapMotion(time);if(Magnet(time) is{} shift)time+=shift;
            var start=Math.Clamp(Math.Min(_motionAnchor,time),_gapStart,_gapEnd);var end=Math.Clamp(Math.Max(_motionAnchor,time),_gapStart,_gapEnd);
            _newEffect=end-start>=ShortestBlock-1e-7?new(start,end,Length(end-start)):null;
        }
        else
        {
            var original=_beforeDrag![_motionIndex];var r=ranges[_motionIndex];var by=time-_motionAnchor;
            var lower=Overlaps(_dragLane)?0:_motionIndex>0?ranges[_motionIndex-1].End:0;var upper=Overlaps(_dragLane)?_duration:_motionIndex+1<ranges.Length?ranges[_motionIndex+1].Start:_duration;
            if(_motionDrag==1)
            {
                var length=original.End-original.Start;var start=SnapMotion(original.Start+by);if(Magnet(start,start+length) is{} shift)start+=shift;
                start=Math.Clamp(start,lower,Math.Max(lower,upper-length));r=r with{Start=start,End=start+length};show=start;
            }
            else if(_motionDrag==2)
            {
                var start=SnapMotion(original.Start+by);if(Magnet(start) is{} shift)start+=shift;
                lower=Math.Max(lower,original.Start-original.Before);r=r with{Start=Math.Clamp(start,lower,Math.Max(lower,r.End-ShortestBlock))};show=r.Start;
            }
            else
            {
                var end=SnapMotion(original.End+by);if(Magnet(end) is{} shift)end+=shift;
                upper=Math.Min(upper,original.End+original.After);r=r with{End=Math.Clamp(end,Math.Min(upper,r.Start+ShortestBlock),upper)};show=r.End;
            }
            if(_snapLine is{} line&&Math.Abs(line-r.Start)>1e-6&&Math.Abs(line-r.End)>1e-6)_snapLine=null;
            if(r==ranges[_motionIndex]&&snapped==_snapLine)return true;
            ranges[_motionIndex]=r;
        }
        Cursor=_motionDrag==1?Cursors.SizeAll:Cursors.SizeWE;
        if(snapped==_snapLine)InvalidateLane(_dragLane);else Invalidate();
        // The video shows the frame at the edge being placed.
        if(show is{} frame)EdgeShown?.Invoke(TimeSpan.FromSeconds(Math.Clamp(frame,0,_duration)));
        return true;
    }
    internal event Action<TimeSpan>? EdgeShown;
    private static string Length(double seconds)=>seconds<1?$"{seconds*1000:0} ms":$"{seconds:0.0#} s";
    private void EndMotionDrag()
    {
        if(_motionDrag==0)return;
        var lane=_dragLane;var index=_motionDrag==4?-1:_motionIndex;var value=index<0?_newEffect:_effects[lane-1][index];var clicked=!_motionMoved;
        var changed=value is not null&&(index<0||value!=_beforeDrag![index]);
        _effects[lane-1]=_beforeDrag!;_beforeDrag=null;_motionDrag=0;_newEffect=null;_snapLine=null;
        if(index<0&&clicked){Position=TimeSpan.FromSeconds(_motionAnchor);SeekRequested?.Invoke(Position);Invalidate();return;}
        if(changed)EffectEdited?.Invoke(lane,index,value);
        // The editor already chose the right one of several that start together.
        if(changed&&lane>=5&&_selectedMotion==lane&&_selectedEffect>=0){SelectMotion(lane,_selectedEffect);Invalidate();return;}
        if(value is not null)
        {
            // Sounds can start together, so prefer the one that was held.
            var effects=_effects[lane-1];var at=index>=0&&index<effects.Length&&Math.Abs(effects[index].Start-value.Start)<.001?index:Array.FindIndex(effects,r=>Math.Abs(r.Start-value.Start)<.001);
            if(at>=0)SelectMotion(lane,at);
        }
        Invalidate();
    }
    private void CancelMotionDrag()
    {if(_beforeDrag is not null&&_dragLane>0)_effects[_dragLane-1]=_beforeDrag;_beforeDrag=null;_motionDrag=0;_newEffect=null;_snapLine=null;Invalidate();}
    private void PaintMotion(Graphics g,Rectangle area)
    {
        foreach(var lane in Lanes)
        {
            if(!Shown(lane))continue;var top=LaneTop(lane);var colour=EditorTrackColors.TimelineMotion(lane);
            using var background=new SolidBrush(WindowTheme.Blend(WindowTheme.TimelineSurface,colour,.035));g.FillRectangle(background,area.Left,top+2,area.Width,MotionHeight-4);
            using var rule=new Pen(WindowTheme.TimelineBorder);g.DrawLine(rule,area.Left,top+MotionHeight-1,area.Right,top+MotionHeight-1);
            for(var i=0;i<_effects[lane-1].Length;i++)if(!(_selectedMotion==lane&&_selectedEffect==i))Draw(_effects[lane-1][i],false,false,_hoverLane==lane&&_hoverEffect==i);
            if(_selectedMotion==lane&&_selectedEffect>=0&&_selectedEffect<_effects[lane-1].Length)Draw(_effects[lane-1][_selectedEffect],true,false,_hoverLane==lane&&_hoverEffect==_selectedEffect);
            if(_dragLane==lane&&_newEffect is{} ghost)Draw(ghost,false,true,false);
            if(lane==4&&_soundGhost is{} carried)Draw(carried,false,true,true);
            if(_effects[lane-1].Length==0&&!(_dragLane==lane&&_newEffect is not null)&&!(lane==4&&_soundGhost is not null))WindowTheme.DrawText(g,lane switch{1=>"Drag across the moment to zoom in",2=>"Drag across the moment to change its speed",4=>"Drag a sound here",5=>"Drag across the moment to add text",6=>"Drag a box on the video to hide something",_=>"Drag across the moment to add a filter"},Font,new(area.Left+10,top,Math.Max(1,area.Width-20),MotionHeight),WindowTheme.TimelineMuted,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis,transparentSurface:true);
            void Draw(TimelineEffect r,bool selected,bool ghost,bool hover)
            {
                if(X(r.End)<area.Left-200||X(r.Start)>area.Right+200)return;
                var s=BlockScale;var shape=Shape(lane,r,selected);var body=shape.Body;
                using(var face=WindowTheme.Round(body,Math.Min(8*s,body.Width/2)))
                {
                    using var fill=new SolidBrush(WindowTheme.Blend(WindowTheme.TimelineSurface,colour,shape.Small?selected||hover?1:.8:selected?.46:hover?.36:ghost?.3:.26));g.FillPath(fill,face);
                    if(selected&&!shape.Small){using var edge=new Pen(colour,2*s);g.DrawPath(edge,face);}
                }
                if(selected||hover&&!shape.Small)
                {
                    // Solid ends to pull. On a small block they sit outside it.
                    var width=10*s;var left=shape.Small?new RectangleF(shape.Left.Right-width-2*s,body.Top,width,body.Height):new(body.Left,body.Top,width,body.Height);
                    var right=shape.Small?new RectangleF(shape.Right.Left+2*s,body.Top,width,body.Height):new(body.Right-width,body.Top,width,body.Height);
                    var strength=selected?1:.6;using var cap=new SolidBrush(WindowTheme.Blend(WindowTheme.TimelineSurface,colour,strength));using var mark=new Pen(WindowTheme.Readable(colour),1.6f*s){StartCap=LineCap.Round,EndCap=LineCap.Round};
                    foreach(var box in new[]{left,right})
                    {
                        using var end=WindowTheme.Round(box,4*s);g.FillPath(cap,end);
                        if(selected)g.DrawLine(mark,box.Left+box.Width/2,box.Top+box.Height*.34f,box.Left+box.Width/2,box.Bottom-box.Height*.34f);
                    }
                    if(shape.Small){using var join=new Pen(WindowTheme.Blend(WindowTheme.TimelineSurface,colour,.6),1.5f*s);g.DrawLine(join,left.Right,body.Top+body.Height/2,body.Left,body.Top+body.Height/2);g.DrawLine(join,body.Right,body.Top+body.Height/2,right.Left,body.Top+body.Height/2);}
                }
                if(shape.Label.Height>=12*s)WindowTheme.DrawText(g,r.Label,Font,Rectangle.Round(shape.Label),WindowTheme.TimelineText,(shape.Small?TextFormatFlags.Left:TextFormatFlags.Left|TextFormatFlags.EndEllipsis)|TextFormatFlags.VerticalCenter,transparentSurface:true);
                if(ghost||!(selected||hover)||_motionDrag!=0)return;
                var del=shape.Delete;var hot=hover&&_hoverDeleteEffect;
                using var badge=new SolidBrush(hot?Color.FromArgb(235,229,72,77):WindowTheme.Blend(WindowTheme.TimelineSurface,WindowTheme.TimelineText,.2));g.FillEllipse(badge,del);
                var pad=del.Width*.32f;using var cross=new Pen(hot?Color.White:WindowTheme.TimelineText,1.6f*s){StartCap=LineCap.Round,EndCap=LineCap.Round};
                g.DrawLine(cross,del.Left+pad,del.Top+pad,del.Right-pad,del.Bottom-pad);g.DrawLine(cross,del.Right-pad,del.Top+pad,del.Left+pad,del.Bottom-pad);
            }
        }
        if(_snapLine is{} line){using var guide=new Pen(WindowTheme.TimelineText,1.5f*BlockScale){DashStyle=DashStyle.Dash};g.DrawLine(guide,X(line),RulerHeight,X(line),PaintSize.Height-6);}
    }
    private void PaintMotionLabels(Graphics g)
    {
        foreach(var lane in Lanes)if(Shown(lane))
        {var top=LaneTop(lane);WindowTheme.DrawText(g,lane==1?"\uE8A3":lane==2?"\uE917":lane==4?"\uE8D6":lane==5?"\uE8D2":lane==6?"\uED1A":"\uE71C",_effectIconFont,new(12,top,24,MotionHeight),EditorTrackColors.TimelineMotion(lane),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter,transparentSurface:true);WindowTheme.DrawText(g,LaneName(lane),Font,new(42,top,LabelWidth-50,MotionHeight),WindowTheme.TimelineText,TextFormatFlags.VerticalCenter,transparentSurface:true);}
    }
    private bool MotionKey(KeyEventArgs e)
    {
        var effects=Lanes.Where(Shown).SelectMany(l=>Enumerable.Range(0,_effects[l-1].Length).Select(i=>(Lane:l,Index:i))).ToArray();
        if(_selectedMotion==1&&_selectedEffect>=0&&e.Control&&e.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down)
        {ZoomFocusNudged?.Invoke(e.KeyCode==Keys.Left?-1:e.KeyCode==Keys.Right?1:0,e.KeyCode==Keys.Up?-1:e.KeyCode==Keys.Down?1:0);}
        else if(e.KeyCode is Keys.Up or Keys.Down&&effects.Length>0)
        {var at=Array.FindIndex(effects,v=>v.Lane==_selectedMotion&&v.Index==_selectedEffect);var next=effects[(at+(e.KeyCode==Keys.Down?1:effects.Length-1)+effects.Length)%effects.Length];SelectMotion(next.Lane,next.Index);}
        else if(e.KeyCode==Keys.Escape&&_selectedMotion!=0){ClearMotionSelection();Invalidate();}
        else if(_selectedMotion!=0&&_selectedEffect>=0&&e.KeyCode is Keys.Delete or Keys.Back&&_selectedMotion!=0&&_selectedEffect>=0)DeleteSelectedMotion();
        else if(_selectedMotion!=0&&_selectedEffect>=0&&e.KeyCode is Keys.Left or Keys.Right)
        {
            MotionEditStarted?.Invoke();var ranges=_effects[_selectedMotion-1];var r=ranges[_selectedEffect];var lower=Overlaps(_selectedMotion)||_selectedEffect==0?0:ranges[_selectedEffect-1].End;var upper=Overlaps(_selectedMotion)||_selectedEffect+1==ranges.Length?_duration:ranges[_selectedEffect+1].Start;
            var start=Math.Clamp(r.Start+(e.Shift?1:FrameSeconds)*(e.KeyCode==Keys.Left?-1:1),lower,Math.Max(lower,upper-r.End+r.Start));EffectEdited?.Invoke(_selectedMotion,_selectedEffect,r with{Start=start,End=start+r.End-r.Start});
        }
        else return false;e.Handled=e.SuppressKeyPress=true;return true;
    }
    private int MotionChildrenCount=>Lanes.Where(Shown).Sum(l=>_effects[l-1].Length);
    private AccessibleObject? MotionChild(int index,AccessibleObject parent)
    {
        if(index<0)return null;foreach(var lane in Lanes)if(Shown(lane)){if(index<_effects[lane-1].Length)return new MotionAccessibility(this,parent,lane,index);index-=_effects[lane-1].Length;}return null;
    }
    private sealed class MotionAccessibility(WaveformTimeline owner,AccessibleObject parent,int lane,int index):AccessibleObject
    {
        public override AccessibleObject? Parent=>parent;
        public override AccessibleRole Role=>AccessibleRole.PushButton;
        public override string? Name{get=>index>=owner._effects[lane-1].Length?"Removed effect":$"{(lane==4?"Sound effect":lane==3?"Filter":LaneName(lane))} {owner._effects[lane-1][index].Start:0.00} to {owner._effects[lane-1][index].End:0.00} seconds, {owner._effects[lane-1][index].Label}";set{}}
        public override string DefaultAction=>"Select effect";
        public override void DoDefaultAction(){if(index>=owner._effects[lane-1].Length)return;owner.Focus();owner.SelectMotion(lane,index);}
    }
}
