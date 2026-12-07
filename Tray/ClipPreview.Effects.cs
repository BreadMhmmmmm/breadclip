using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;
using WpfMedia=System.Windows.Media;

namespace InstantReplay.Tray;

internal sealed partial class ClipPreview
{
    private IReadOnlyList<ZoomSection> _zoomRanges=[];
    private IReadOnlyList<FilterSection> _filterRanges=[];
    private VideoColourEffect? _colourEffect;
    private FilterColour? _lastColour;
    private bool _pickFocus;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool PickFocus{get=>_pickFocus;set{_pickFocus=value;if(_videoLayers is not null){_videoLayers.Cursor=value?System.Windows.Input.Cursors.Cross:System.Windows.Input.Cursors.Arrow;ApplyFraming(false);}}}
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal double PreviewFrameRate{get=>_previewFrameRate;set=>_previewFrameRate=double.IsFinite(value)&&value>=1?Math.Min(240,value):30;}
    private double _previewFrameRate=30;
    internal event Action<double,double>? FocusPicked;
    internal void ConfigureEffects(IReadOnlyList<ZoomSection> zoom,IReadOnlyList<SpeedSection> speed,IReadOnlyList<FilterSection> filters,AudioProcessing audio)
    {_zoomRanges=zoom;_filterRanges=filters;ConfigureEdits([],speed,audio);UpdateFilter();ApplyFraming(false);}
    private void UpdateFilter()
    {
        if(_media is null)return;
        var region=_filterRanges.FirstOrDefault(r=>Position.TotalSeconds>=r.Start&&Position.TotalSeconds<r.End);
        if(region is null||region.Filter==VideoFilter.Original||region.Strength==0){_media.Effect=null;_lastColour=null;return;}
        _colourEffect ??= new VideoColourEffect();
        var colour=FilterColour.For(region.Filter,region.Strength);
        if(colour!=_lastColour){_colourEffect.Set(colour);_lastColour=colour;}_colourEffect.Wipe=_filterWipe;_media.Effect=_colourEffect;
    }
    private void InitializeVideoEffects()
    {
        if(_videoLayers is null)return;
        _videoLayers.PreviewMouseLeftButtonDown+=(_,args)=>
        {
            // A press on an open tool belongs to that tool.
            if(_onVideo?.Active?.Hit(args.GetPosition(_onVideo))==true)return;
            if(PickFocusAt(args.GetPosition(_videoLayers)))args.Handled=true;
        };
    }
    internal bool PickFocusAt(System.Windows.Point point)
    {
        if(!PickFocus||!_ready||_videoLayers is null||_crop is null||_videoPlane is null||_viewClip is null)return false;
        var video=VideoFraming.Fit(_videoLayers.ActualWidth,_videoLayers.ActualHeight,_crop.VideoWidth,_crop.VideoHeight);
        var inverse=_videoPlane.TransformToAncestor(_videoLayers).Inverse;if(video.IsEmpty||inverse is null)return false;
        var source=inverse.Transform(point);if(!_viewClip.Rect.Contains(source))return false;
        var x=Math.Clamp(((source.X-video.X)/video.Width-Crop.Left)/(Crop.Right-Crop.Left),0,1);
        var y=Math.Clamp(((source.Y-video.Y)/video.Height-Crop.Top)/(Crop.Bottom-Crop.Top),0,1);
        PickFocus=false;Pause();FocusPicked?.Invoke(x,y);return true;
    }
}
