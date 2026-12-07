using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private bool _syncingMotionFields;
    private int _motionToolRequest;
    private void BuildMotionTimeline()
    {
        Timeline.MotionEditStarted+=()=>{var view=Timeline.ViewFraction;_preview.Pause();Timeline.ViewFraction=view;FlushHistory();};
        Timeline.EffectEdited+=(lane,index,effect)=>ChangeTimelineEffect(lane,index,effect);Timeline.EffectMenuRequested+=ShowBlockMenu;Timeline.EdgeShown+=time=>ShowEdge(time.TotalSeconds);
        Timeline.EffectSelectionCleared+=()=>{_preview.PickFocus=false;_selectedZoom=_selectedFilter=_selectedSound=-1;_speedList.ClearSelected();SyncSelectedMotionFields();};
        Timeline.ZoomFocusNudged+=(x,y)=>
        {
            if(_selectedZoom<0||_selectedZoom>=_zoomRegions.Length||!CanEditCreator())return;
            FlushHistory();var values=_zoomRegions.ToArray();var selected=values[_selectedZoom];
            values[_selectedZoom]=selected with{X=Math.Clamp(selected.X+x*.02,0,1),Y=Math.Clamp(selected.Y+y*.02,0,1)};
            TryEffects(values,_speedSections,_filters);FlushHistory();
        };
        Timeline.EffectSelected+=(lane,index)=>
        {
            _preview.Pause();_preview.PickFocus=lane==1;
            // One block is chosen at a time.
            if(lane!=1)_selectedZoom=-1;if(lane!=2)_speedList.ClearSelected();if(lane!=3)_selectedFilter=-1;if(lane!=4)_selectedSound=-1;
            if(lane==4){SelectSound(index);SyncSelectedMotionFields();if(!Timeline.MotionHeld)_ = FocusMotionToolAsync(4);return;}
            if(lane==1)_selectedZoom=index;else if(lane==2)_speedList.SelectedIndex=index;else _selectedFilter=index;
            var range=lane==1&&index>=0&&index<_zoomRegions.Length?(_zoomRegions[index].Start,_zoomRegions[index].End):
                lane==2&&index>=0&&index<_speedSections.Length?(_speedSections[index].Start,_speedSections[index].End):
                lane==3&&index>=0&&index<_filters.Length?(_filters[index].Start,_filters[index].End):(0d,0d);
            if(!Timeline.MotionHeld&&range.Item2>range.Item1&&(_preview.Position.TotalSeconds<range.Item1-1e-6||_preview.Position.TotalSeconds>range.Item2+1e-6))
            {var view=Timeline.ViewFraction;_preview.Seek(TimeSpan.FromSeconds((range.Item1+range.Item2)/2));Timeline.ViewFraction=view;}
            SyncSelectedMotionFields();if(!Timeline.MotionHeld)_ = FocusMotionToolAsync(lane);
        };
        _speedRate.SelectedIndexChanged+=(_,_)=>
        {
            if(_syncingMotionFields||_speedList.SelectedIndex<0)return;
            var values=_speedSections.ToArray();values[_speedList.SelectedIndex]=values[_speedList.SelectedIndex] with{Rate=(double)(_speedRate.SelectedItem??.5)};TryEffects(_zoomRegions,values,_filters);
        };
    }
    private async Task FocusMotionToolAsync(int lane)
    {
        var request=++_motionToolRequest;
        var index=lane==4?4:lane-1;
        await FocusTrackToolAsync(index,request);
    }
    private void SyncMotionTracks()
    {
        Timeline.SetEffects(_zoomRegions.Select(r=>new TimelineEffect(r.Start,r.End,$"{r.Zoom*100:0}%")).ToArray(),
            _speedSections.Select(r=>new TimelineEffect(r.Start,r.End,$"{r.Rate:0.##}×")).ToArray(),
            _filters.Select(r=>new TimelineEffect(r.Start,r.End,FilterName(r.Filter))).ToArray());
    }
    private void ChangeTimelineEffect(int lane,int index,TimelineEffect? effect,bool keepOpen=false)
    {
        if(!CanEditCreator())return;
        if(lane==4){ChangeSound(index,effect,keepOpen);return;}
        if(!keepOpen)FlushHistory();
        T[] Change<T>(T[] values,Func<T,T> change,Func<T> create)
        {
            if(index<0)return effect is null?values:values.Append(create()).ToArray();
            if(index>=values.Length)return values;
            if(effect is null)return values.Where((_,i)=>i!=index).ToArray();
            var result=values.ToArray();result[index]=change(result[index]);return result;
        }
        var zoom=_zoomRegions;var speed=_speedSections;var filters=_filters;
        if(lane==1)zoom=Change(zoom,r=>r with{Start=effect!.Start,End=effect.End},()=>new(effect!.Start,effect.End,_motionZoom.Value/100d,SmoothIn:_newSmoothIn,SmoothOut:_newSmoothOut)).OrderBy(r=>r.Start).ToArray();
        else if(lane==2)speed=Change(speed,r=>r with{Start=effect!.Start,End=effect.End},()=>new(effect!.Start,effect.End,(double)(_speedRate.SelectedItem??.5))).OrderBy(r=>r.Start).ToArray();
        else filters=Change(filters,r=>r with{Start=effect!.Start,End=effect.End},()=>new(effect!.Start,effect.End,_chosenFilter==VideoFilter.Original?VideoFilter.Mono:_chosenFilter,_filterStrength.Value/100d)).OrderBy(r=>r.Start).ToArray();
        TryEffects(zoom,speed,filters);if(!keepOpen)FlushHistory();
    }
    private void SyncSelectedMotionFields()
    {
        if(_syncingMotionFields)return;_syncingMotionFields=true;
        try
        {
            if(_selectedZoom>=0&&_selectedZoom<_zoomRegions.Length)
            {
                var r=_zoomRegions[_selectedZoom];_motionZoom.Value=(int)Math.Round(r.Zoom*100);_newSmoothIn=r.SmoothIn;_newSmoothOut=r.SmoothOut;
                _zoomIn.Value=(decimal)r.Start;_zoomOut.Value=(decimal)r.End;_zoomRange.Text=$"Zoomed in for {Span(r.End-r.Start)}. Move the frame on the video.";
            }
            else _zoomRange.Text="Move the frame on the video, or add a zoom here.";
            _motionZoom.AccessibleDescription=_zoomRange.Text+". Ctrl plus arrows on the selected timeline range moves focus.";
            _smoothIn.Checked=_newSmoothIn;_smoothOut.Checked=_newSmoothOut;
            if(_speedList.SelectedIndex is var speed&&speed>=0&&speed<_speedSections.Length)
            {var r=_speedSections[speed];_speedIn.Value=(decimal)r.Start;_speedOut.Value=(decimal)r.End;_speedRate.SelectedItem=r.Rate;_speedRange.Text=r.Rate==1?$"{Span(r.End-r.Start)} at normal speed.":$"{Span(r.End-r.Start)} now lasts {Span((r.End-r.Start)/r.Rate)}. Voices keep their pitch.";}
            else _speedRange.Text="Choose a speed for the moment at the playhead.";
            if(SelectedBlock(4) is var sound&&sound>=0)_soundIn.Value=(decimal)_soundEffects[sound].Start;
            if(_selectedFilter>=0&&_selectedFilter<_filters.Length)
            {var r=_filters[_selectedFilter];_chosenFilter=r.Filter;_filterStrength.Value=(int)Math.Round(r.Strength*100);_filterRange.Text=$"Selected range  {r.Start:0.00}–{r.End:0.00} s";}
            else _filterRange.Text="Drag a filter range, or apply to the full clip.";
            foreach(var tile in _filterTiles)tile.Selected=tile.Filter==_chosenFilter;
            SyncMotionActions();
        }
        finally{_syncingMotionFields=false;}
    }
    private static string Span(double seconds)=>seconds<1?$"{seconds*1000:0} ms":$"{seconds:0.0#} s";
}
