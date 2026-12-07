using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Diagnostics;

namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private VideoFilter _chosenFilter=VideoFilter.Mono;
    private readonly List<FilterPresetButton> _filterTiles=[];
    private readonly ModernSlider _filterStrength=new(){Name="FilterStrength",Minimum=0,Maximum=100,Value=70,Width=170,AutoSize=false,Height=28,AccessibleName="Selected filter strength",AccentTint=StudioVideo};
    private readonly Label _filterRange=Copy("Drag a filter range, or apply to the full clip.");
    private CancellationTokenSource? _filterThumbnailCancel;
    private readonly GlassLayout _styleGrid=new(){Name="StylePresets",Width=340,Height=204,ColumnCount=3,RowCount=3,Margin=new(0,0,0,6)};
    private Control[] _filterRangeControls=[];
    private static string FilterName(VideoFilter filter)=>filter==VideoFilter.SoftFilm?"Soft Film":filter.ToString();
    private void BuildFilterControls()
    {
        _tools.Controls.Add(Heading("Filters"));
        for(var i=0;i<3;i++){_styleGrid.ColumnStyles.Add(new(SizeType.Percent,100/3f));_styleGrid.RowStyles.Add(new(SizeType.Percent,100/3f));}
        // Tiles keep the picture's proportions at every pane width.
        _styleGrid.SizeChanged+=(_,_)=>{var height=Math.Max(150,(int)(_styleGrid.Width/3d*.6)*3);if(_styleGrid.Height!=height)_styleGrid.Height=height;};
        var filters=Enum.GetValues<VideoFilter>();
        for(var i=0;i<filters.Length;i++)
        {
            var filter=filters[i];var tile=new FilterPresetButton(filter,FilterName(filter))
            {Name="Filter"+filter,Dock=DockStyle.Fill,Margin=new(i%3==0?0:4,4,i%3==2?0:4,4)};
            tile.Click+=(_,_)=>ChooseFilter(filter,true);_filterTiles.Add(tile);_styleGrid.Controls.Add(tile,i%3,i/3);
        }
        _tools.Controls.Add(_styleGrid);
        _tools.Controls.Add(SliderRow("Strength",_filterStrength));
        var full=new RoundedButton("Use on full clip"){Name="FilterFullClip"};var remove=new RoundedButton("Remove range"){Name="RemoveFilterRange"};
        _filterRangeControls=[_filterRange,Pair(full,remove)];
        full.Click+=(_,_)=>
        {
            if(!CanEditCreator())return;
            if(_filters.Length>0&&MessageBox.Show(FindForm(),"Replace the filter ranges with one full-clip filter?","Apply to full clip",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            FlushHistory();if(TryEffects(_zoomRegions,_speedSections,[new(0,_preview.Duration.TotalSeconds,_chosenFilter,_filterStrength.Value/100d)])){_selectedFilter=0;SyncSelectedMotionFields();}FlushHistory();
        };
        remove.Click+=(_,_)=>{if(_selectedFilter>=0)ChangeTimelineEffect(3,_selectedFilter,null);};
        _filterStrength.ValueChanged+=(_,_)=>
        {
            if(_syncingMotionFields||_selectedFilter<0||_selectedFilter>=_filters.Length)return;
            var values=_filters.ToArray();values[_selectedFilter]=values[_selectedFilter] with{Strength=_filterStrength.Value/100d};TryEffects(_zoomRegions,_speedSections,values);
        };
        _preview.MediaLoaded+=()=>_ = LoadFilterThumbnailsAsync();
        _preview.MediaReleased+=()=>{_filterThumbnailCancel?.Cancel();};
    }
    private void ChooseFilter(VideoFilter filter,bool quick)
    {
        _chosenFilter=filter;
        if(_selectedFilter>=0&&_selectedFilter<_filters.Length)
        {var values=_filters.ToArray();values[_selectedFilter]=values[_selectedFilter] with{Filter=filter};TryEffects(_zoomRegions,_speedSections,values);}
        else if(quick&&_filters.Length==0&&CanEditCreator())
        {
            FlushHistory();TryEffects(_zoomRegions,_speedSections,filter==VideoFilter.Original?[]:[new(0,_preview.Duration.TotalSeconds,filter,_filterStrength.Value/100d)]);
            if(_filters.Length>0)_selectedFilter=0;SyncSelectedMotionFields();FlushHistory();
        }
        else{foreach(var button in _filterTiles)button.Selected=button.Filter==filter;_filterRange.Text=$"{FilterName(filter)} ready. Drag a range on the Filters track.";}
        SyncGuidedTools();
    }
    private async Task LoadFilterThumbnailsAsync()
    {
        _filterThumbnailCancel?.Cancel();_filterThumbnailCancel?.Dispose();var cancel=_filterThumbnailCancel=new();var path=_preview.LoadedPath;if(path is null)return;
        try
        {
            var thumbnail=await Task.Run(()=>ClipMediaAnalysis.Thumbnail(path,cancel.Token,320),cancel.Token);
            if(IsDisposed||cancel.IsCancellationRequested||_preview.LoadedPath!=path)return;
            foreach(var tile in _filterTiles)tile.SetThumbnail(thumbnail);
            var duration=_preview.Duration.TotalSeconds;
            var frames=await Task.Run(()=>Enumerable.Range(0,6).Select(i=>ClipMediaAnalysis.Thumbnail(path,cancel.Token,160,duration*i/6)).ToArray(),cancel.Token);
            if(!IsDisposed&&!cancel.IsCancellationRequested&&_preview.LoadedPath==path){Timeline.SetFilmstrip(frames);SetOnVideoFilm(frames);}
        }
        catch(OperationCanceledException){}
        catch(Exception error){if(!IsDisposed&&!cancel.IsCancellationRequested)_context.ReportUiError("filter_thumbnail_failed",error);}
    }
}
