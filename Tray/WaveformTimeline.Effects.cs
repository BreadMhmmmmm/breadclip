using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

internal sealed record TimelineEffect(double Start,double End,string Label);

internal sealed partial class WaveformTimeline
{
    private readonly Font _effectIconFont=new("Segoe Fluent Icons",11);
    private readonly TimelineEffect[][] _effects=[[],[],[],[]];
    private bool _showZoom,_showSpeed,_showFilters,_showSounds;
    private int _selectedMotion,_selectedEffect=-1,_motionDrag,_motionIndex=-1,_dragLane;
    private double _motionAnchor,_gapStart,_gapEnd;
    private TimelineEffect[]? _beforeDrag;
    private TimelineEffect? _newEffect;
    private int SoundTop=>FilterTop+(Shown(3)?MotionHeight:0);
    private int AudioTop=>SoundTop+(Shown(4)?MotionHeight:0);
    private int ZoomTop=>RulerHeight+(_videoVisible?VideoHeight:0);
    private int SpeedTop=>ZoomTop+(Shown(1)?MotionHeight:0);
    private int FilterTop=>SpeedTop+(Shown(2)?MotionHeight:0);
    internal event Action? MotionEditStarted;
    internal event Action<int,int,TimelineEffect?>? EffectEdited;
    internal event Action<int,int>? EffectSelected;
    internal event Action<int,int>? ZoomFocusNudged;
    internal event Action? EffectSelectionCleared;
    internal bool HasMotionSelection=>_selectedMotion!=0||_motionDrag!=0;
    internal void SetEffects(IReadOnlyList<TimelineEffect> zoom,IReadOnlyList<TimelineEffect> speed,IReadOnlyList<TimelineEffect> filters)
    {
        _effects[0]=zoom.ToArray();_effects[1]=speed.ToArray();_effects[2]=filters.ToArray();
        if(_selectedMotion>0&&_selectedEffect>=_effects[_selectedMotion-1].Length)ClearMotionSelection();Invalidate();
    }
    internal event Action<string,double>? SoundDropped;
    internal void SetSoundEffects(IReadOnlyList<TimelineEffect> sounds){_effects[3]=sounds.ToArray();Invalidate();}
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
    private bool Shown(int lane)=>lane==1?_showZoom:lane==2?_showSpeed:lane==3?_showFilters:_showSounds;
    private int LaneTop(int lane)=>lane==1?ZoomTop:lane==2?SpeedTop:lane==3?FilterTop:SoundTop;
    private int MotionLane(int y)=>Enumerable.Range(1,4).FirstOrDefault(l=>Shown(l)&&y>=LaneTop(l)&&y<LaneTop(l)+MotionHeight);
    private double FrameSeconds=>1/Math.Clamp(double.IsFinite(FrameRate)?FrameRate:30,1,240);
    private double SnapMotion(double seconds)=>Math.Clamp(Math.Round(seconds/FrameSeconds)*FrameSeconds,0,_duration);
    private bool _hoverDeleteEffect;
    private int EffectHit(int lane,int x)=>Array.FindLastIndex(_effects[lane-1],r=>x>=X(r.Start)-5&&x<=X(r.End)+5);
    private RectangleF EffectDeleteBounds(int lane, TimelineEffect r)
    {
        var top = LaneTop(lane);
        var bounds = new RectangleF(X(r.Start), top + 8, Math.Max(2, X(r.End) - X(r.Start)), MotionHeight - 16);
        var size = Math.Min(18f, Math.Max(14f, bounds.Height - 6f));
        var y = bounds.Top + (bounds.Height - size) / 2f;
        var x = bounds.Width >= size + 24f
            ? bounds.Right - size - 8f
            : Math.Min(PaintSize.Width - RightInset - size - 2f, bounds.Right + 4f);
        return new RectangleF(x, y, size, size);
    }
    private bool HitSelectedDelete(Point location) =>
        _selectedMotion is >= 1 and <= 4 && _selectedEffect >= 0 && _selectedEffect < _effects[_selectedMotion - 1].Length &&
        EffectDeleteBounds(_selectedMotion, _effects[_selectedMotion - 1][_selectedEffect]).Contains(location);
    internal void SelectMotion(int lane,int index)
    {
        if(lane is <1 or >4||index < -1||index>=_effects[lane-1].Length)return;
        _selectedMotion=lane;_selectedEffect=index;_hoverDeleteEffect=false;EffectSelected?.Invoke(lane,index);
        AccessibilityNotifyClients(AccessibleEvents.Selection,-1);Invalidate();
    }
    internal void ClearMotionSelection(){var hadSelection=_selectedMotion!=0;_selectedMotion=0;_selectedEffect=-1;_hoverDeleteEffect=false;if(hadSelection)EffectSelectionCleared?.Invoke();}
    private bool BeginMotionDrag(MouseEventArgs e)
    {
        if(HitSelectedDelete(e.Location))
        {
            MotionEditStarted?.Invoke();
            EffectEdited?.Invoke(_selectedMotion,_selectedEffect,null);
            ClearMotionSelection();
            Invalidate();
            return true;
        }
        var lane=MotionLane(e.Y);if(lane==0){ClearMotionSelection();return false;}
        if(lane==4&&EffectHit(lane,e.X)<0){ClearMotionSelection();return true;}
        _drag=0;_dragLane=lane;_motionAnchor=SnapMotion(TimeAt(e.X));_newEffect=null;
        _motionIndex=EffectHit(lane,e.X);var ranges=_effects[lane-1];
        if(_motionIndex>=0)SelectMotion(lane,_motionIndex);else ClearMotionSelection();
        MotionEditStarted?.Invoke();_beforeDrag=ranges.ToArray();
        if(_motionIndex>=0)
        {
            var r=ranges[_motionIndex];_motionDrag=Math.Abs(e.X-X(r.Start))<=8?2:Math.Abs(e.X-X(r.End))<=8?3:1;
        }
        else
        {
            _motionDrag=4;_gapStart=ranges.Where(r=>r.End<=_motionAnchor).Select(r=>r.End).DefaultIfEmpty(0).Max();
            _gapEnd=ranges.Where(r=>r.Start>=_motionAnchor).Select(r=>r.Start).DefaultIfEmpty(_duration).Min();
        }
        Capture=true;return true;
    }
    private bool MoveMotionDrag(MouseEventArgs e)
    {
        if(_motionDrag==0)
        {
            var overDelete=HitSelectedDelete(e.Location);
            if(_hoverDeleteEffect!=overDelete){_hoverDeleteEffect=overDelete;Invalidate();}
            if(overDelete){Cursor=Cursors.Hand;return true;}
            var lane=MotionLane(e.Y);if(lane==0)return false;Cursor=EffectHit(lane,e.X)>=0?Cursors.SizeWE:Cursors.Cross;return true;
        }
        var time=SnapMotion(TimeAt(e.X));var ranges=_effects[_dragLane-1];
        if(_motionDrag==4)
        {
            var start=Math.Clamp(Math.Min(_motionAnchor,time),_gapStart,_gapEnd);var end=Math.Clamp(Math.Max(_motionAnchor,time),_gapStart,_gapEnd);
            _newEffect=end-start>=.1-1e-7?new(start,end,"New range"):null;
        }
        else
        {
            var original=_beforeDrag![_motionIndex];var r=ranges[_motionIndex];
            var lower=_dragLane==4?0:_motionIndex>0?ranges[_motionIndex-1].End:0;var upper=_dragLane==4?_duration:_motionIndex+1<ranges.Length?ranges[_motionIndex+1].Start:_duration;
            if(_motionDrag==1){var length=original.End-original.Start;var start=Math.Clamp(original.Start+time-_motionAnchor,lower,Math.Max(lower,upper-length));r=r with{Start=start,End=start+length};}
            else if(_motionDrag==2)r=r with{Start=Math.Clamp(time,lower,Math.Max(lower,r.End-.1))};
            else r=r with{End=Math.Clamp(time,Math.Min(upper,r.Start+.1),upper)};
            ranges[_motionIndex]=r;
        }
        Cursor=Cursors.SizeWE;Invalidate();return true;
    }
    private void EndMotionDrag()
    {
        if(_motionDrag==0)return;
        var lane=_dragLane;var index=_motionDrag==4?-1:_motionIndex;var value=index<0?_newEffect:_effects[lane-1][index];
        var changed=value is not null&&(index<0||value!=_beforeDrag![index]);
        _effects[lane-1]=_beforeDrag!;_beforeDrag=null;_motionDrag=0;_newEffect=null;
        if(changed)EffectEdited?.Invoke(lane,index,value);
        if(value is not null){var at=Array.FindIndex(_effects[lane-1],r=>Math.Abs(r.Start-value.Start)<.001);if(at>=0)SelectMotion(lane,at);}Invalidate();
    }
    private void CancelMotionDrag()
    {if(_beforeDrag is not null&&_dragLane>0)_effects[_dragLane-1]=_beforeDrag;_beforeDrag=null;_motionDrag=0;_newEffect=null;Invalidate();}
    private void PaintMotion(Graphics g,Rectangle area)
    {
        for(var lane=1;lane<=4;lane++)
        {
            if(!Shown(lane))continue;var top=LaneTop(lane);var colour=EditorTrackColors.TimelineMotion(lane);
            using var background=new SolidBrush(WindowTheme.Blend(WindowTheme.TimelineSurface,colour,.035));g.FillRectangle(background,area.Left,top+2,area.Width,MotionHeight-4);
            using var rule=new Pen(WindowTheme.TimelineBorder);g.DrawLine(rule,area.Left,top+MotionHeight-1,area.Right,top+MotionHeight-1);
            for(var i=0;i<_effects[lane-1].Length;i++)Draw(_effects[lane-1][i],_selectedMotion==lane&&_selectedEffect==i,false);
            if(_dragLane==lane&&_newEffect is{} ghost)Draw(ghost,true,true);
            if(_effects[lane-1].Length==0&&!(_dragLane==lane&&_newEffect is not null))WindowTheme.DrawText(g,lane==4?"Drop a sound from Audio · drag to move, drag edges to trim":"Drag to add a range · drag edges to resize",Font,new(area.Left+10,top,Math.Max(1,area.Width-20),MotionHeight),WindowTheme.TimelineMuted,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis,transparentSurface:true);
            void Draw(TimelineEffect r,bool selected,bool ghost)
            {
                var bounds=new RectangleF(X(r.Start),top+8,Math.Max(2,X(r.End)-X(r.Start)),MotionHeight-16);
                using var shape=WindowTheme.Round(bounds,5);using var fill=new SolidBrush(WindowTheme.Blend(WindowTheme.TimelineSurface,colour,ghost ? .1 : selected ? .3 : .14));g.FillPath(fill,shape);
                using var edge=new Pen(selected?colour:WindowTheme.Blend(WindowTheme.TimelineBorder,colour,.55),selected?1.5f:1);g.DrawPath(edge,shape);
                using var grip=new Pen(selected?colour:WindowTheme.Blend(WindowTheme.TimelineSecondary,colour,.5));g.DrawLine(grip,bounds.Left+4,bounds.Top+6,bounds.Left+4,bounds.Bottom-6);g.DrawLine(grip,bounds.Right-4,bounds.Top+6,bounds.Right-4,bounds.Bottom-6);
                var textRect=Rectangle.Round(bounds);
                if(selected&&!ghost)
                {
                    var del=EffectDeleteBounds(lane,r);
                    if(del.Left>=bounds.Left&&del.Right<=bounds.Right)
                        textRect=Rectangle.FromLTRB(textRect.Left,textRect.Top,Math.Max(textRect.Left+1,(int)Math.Floor(del.Left-4)),textRect.Bottom);
                    WindowTheme.DrawText(g,r.Label,Font,textRect,WindowTheme.TimelineText,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis,transparentSurface:true);
                    using var badge=new SolidBrush(_hoverDeleteEffect?Color.FromArgb(245,239,68,68):Color.FromArgb(220,220,53,69));
                    g.FillEllipse(badge,del);
                    var pad=Math.Max(3.5f,del.Width*.28f);
                    using var cross=new Pen(Color.White,1.6f){StartCap=System.Drawing.Drawing2D.LineCap.Round,EndCap=System.Drawing.Drawing2D.LineCap.Round};
                    g.DrawLine(cross,del.Left+pad,del.Top+pad,del.Right-pad,del.Bottom-pad);
                    g.DrawLine(cross,del.Right-pad,del.Top+pad,del.Left+pad,del.Bottom-pad);
                }
                else
                {
                    WindowTheme.DrawText(g,r.Label,Font,textRect,WindowTheme.TimelineText,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis,transparentSurface:true);
                }
            }
        }
    }
    private void PaintMotionLabels(Graphics g)
    {
        for(var lane=1;lane<=4;lane++)if(Shown(lane))
        {var top=LaneTop(lane);WindowTheme.DrawText(g,lane==1?"\uE8A3":lane==2?"\uE917":lane==4?"\uE8D6":"\uE71C",_effectIconFont,new(12,top,24,MotionHeight),EditorTrackColors.TimelineMotion(lane),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter,transparentSurface:true);WindowTheme.DrawText(g,lane==1?"Zoom":lane==2?"Speed":lane==4?"Sound effects":"Filters",Font,new(42,top,LabelWidth-50,MotionHeight),WindowTheme.TimelineText,TextFormatFlags.VerticalCenter,transparentSurface:true);}
    }
    private bool MotionKey(KeyEventArgs e)
    {
        var effects=Enumerable.Range(1,4).Where(Shown).SelectMany(l=>Enumerable.Range(0,_effects[l-1].Length).Select(i=>(Lane:l,Index:i))).ToArray();
        if(_selectedMotion==1&&_selectedEffect>=0&&e.Control&&e.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down)
        {ZoomFocusNudged?.Invoke(e.KeyCode==Keys.Left?-1:e.KeyCode==Keys.Right?1:0,e.KeyCode==Keys.Up?-1:e.KeyCode==Keys.Down?1:0);}
        else if(e.KeyCode is Keys.Up or Keys.Down&&effects.Length>0)
        {var at=Array.FindIndex(effects,v=>v.Lane==_selectedMotion&&v.Index==_selectedEffect);var next=effects[(at+(e.KeyCode==Keys.Down?1:effects.Length-1)+effects.Length)%effects.Length];SelectMotion(next.Lane,next.Index);}
        else if(e.KeyCode==Keys.Escape&&_selectedMotion!=0){ClearMotionSelection();Invalidate();}
        else if(_selectedMotion!=0&&_selectedEffect>=0&&e.KeyCode==Keys.Delete)
        {MotionEditStarted?.Invoke();EffectEdited?.Invoke(_selectedMotion,_selectedEffect,null);ClearMotionSelection();}
        else if(_selectedMotion!=0&&_selectedEffect>=0&&e.KeyCode is Keys.Left or Keys.Right)
        {
            MotionEditStarted?.Invoke();var ranges=_effects[_selectedMotion-1];var r=ranges[_selectedEffect];var lower=_selectedEffect==0?0:ranges[_selectedEffect-1].End;var upper=_selectedEffect+1==ranges.Length?_duration:ranges[_selectedEffect+1].Start;
            var start=Math.Clamp(r.Start+(e.Shift?1:FrameSeconds)*(e.KeyCode==Keys.Left?-1:1),lower,Math.Max(lower,upper-r.End+r.Start));EffectEdited?.Invoke(_selectedMotion,_selectedEffect,r with{Start=start,End=start+r.End-r.Start});
        }
        else return false;e.Handled=e.SuppressKeyPress=true;return true;
    }
    private int MotionChildrenCount=>Enumerable.Range(1,4).Where(Shown).Sum(l=>_effects[l-1].Length);
    private AccessibleObject? MotionChild(int index,AccessibleObject parent)
    {
        if(index<0)return null;for(var lane=1;lane<=4;lane++)if(Shown(lane)){if(index<_effects[lane-1].Length)return new MotionAccessibility(this,parent,lane,index);index-=_effects[lane-1].Length;}return null;
    }
    private sealed class MotionAccessibility(WaveformTimeline owner,AccessibleObject parent,int lane,int index):AccessibleObject
    {
        public override AccessibleObject? Parent=>parent;
        public override AccessibleRole Role=>AccessibleRole.PushButton;
        public override string? Name{get=>index>=owner._effects[lane-1].Length?"Removed effect":$"{(lane==1?"Zoom":lane==2?"Speed":lane==4?"Sound effect":"Filter")} {owner._effects[lane-1][index].Start:0.00} to {owner._effects[lane-1][index].End:0.00} seconds, {owner._effects[lane-1][index].Label}";set{}}
        public override string DefaultAction=>"Select effect";
        public override void DoDefaultAction(){if(index>=owner._effects[lane-1].Length)return;owner.Focus();owner.SelectMotion(lane,index);}
    }
}
