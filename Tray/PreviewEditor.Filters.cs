using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Diagnostics;

namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private VideoFilter _chosenFilter=VideoFilter.Mono;
    private readonly List<FilterPresetButton> _filterTiles=[];
    private readonly ModernSlider _filterStrength=new(){Name="FilterStrength",Minimum=0,Maximum=100,Value=70,Width=170,AutoSize=false,Height=28,AccessibleName="Selected filter strength",AccentTint=StudioVideo};
    private readonly Label _filterStrengthValue=Copy("70%"),_filterRange=Copy("Drag a filter range, or apply to the full clip.");
    private CancellationTokenSource? _filterThumbnailCancel;
    private readonly GlassLayout _styleGrid=new(){Name="StylePresets",Width=340,Height=94,ColumnCount=3,RowCount=2,Margin=new(0,0,0,6)};
    private readonly ModernComboBox _filterPicker=new(){Name="FilterLook",Width=320,FormattingEnabled=true,AccessibleName="Video filter look"};
    private bool _allStyles,_syncingFilterPicker;
    private static string FilterName(VideoFilter filter)=>filter==VideoFilter.SoftFilm?"Soft Film":filter.ToString();
    private void BuildFilterControls()
    {
        _tools.Controls.Add(Heading("Filters"));
        foreach(var weight in new[]{34,33,33})_styleGrid.ColumnStyles.Add(new(SizeType.Percent,weight));
        _styleGrid.RowStyles.Add(new(SizeType.Absolute,94));_styleGrid.RowStyles.Add(new(SizeType.Absolute,0));
        var quick=new[]{VideoFilter.Original,VideoFilter.Mono,VideoFilter.Cinema,VideoFilter.Golden,VideoFilter.Frost,VideoFilter.Neon};
        for(var i=0;i<quick.Length;i++)
        {
            var filter=quick[i];var tile=new FilterPresetButton(filter,FilterName(filter))
            {Name="Filter"+filter,QuickApply=true,BareThumbnail=true,Dock=DockStyle.Fill,Margin=new(0,i<3?0:8,i%3==2?0:7,0),Visible=i<3};
            tile.Click+=(_,_)=>ChooseFilter(filter,true);_filterTiles.Add(tile);_styleGrid.Controls.Add(tile,i%3,i/3);
        }
        _tools.Controls.Add(_styleGrid);
        _filterPicker.Items.AddRange(Enum.GetValues<VideoFilter>().Cast<object>().ToArray());
        _filterPicker.Format+=(_,e)=>{if(e.ListItem is VideoFilter filter)e.Value=FilterName(filter);};
        _filterPicker.SelectedIndexChanged+=(_,_)=>{if(!_syncingFilterPicker&&_filterPicker.SelectedItem is VideoFilter filter)ChooseFilter(filter,true);};
        _tools.Controls.Add(_filterPicker);
        _filterStrengthValue.Margin=new(4,4,0,0);_tools.Controls.Add(Row(new GlassLabel{Text="Strength",AutoSize=true,Margin=new(3,4,6,0)},_filterStrength,_filterStrengthValue));_tools.Controls.Add(_filterRange);
        var full=new RoundedButton("Apply to full clip"){Name="FilterFullClip",Borderless=true};var remove=new RoundedButton("Remove range"){Name="RemoveFilterRange",Borderless=true};
        _tools.Controls.Add(Row(full,remove));
        full.Click+=(_,_)=>
        {
            if(!CanEditCreator())return;
            if(_filters.Length>0&&MessageBox.Show(FindForm(),"Replace the filter ranges with one full-clip filter?","Apply to full clip",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            FlushHistory();if(TryEffects(_zoomRegions,_speedSections,[new(0,_preview.Duration.TotalSeconds,_chosenFilter,_filterStrength.Value/100d)])){_selectedFilter=0;SyncSelectedMotionFields();}FlushHistory();
        };
        remove.Click+=(_,_)=>{if(_selectedFilter>=0)ChangeTimelineEffect(3,_selectedFilter,null);};
        _filterStrength.ValueChanged+=(_,_)=>
        {
            _filterStrengthValue.Text=$"{_filterStrength.Value}%";if(_syncingMotionFields||_selectedFilter<0||_selectedFilter>=_filters.Length)return;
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
            if(!IsDisposed&&!cancel.IsCancellationRequested&&_preview.LoadedPath==path)Timeline.SetFilmstrip(frames);
        }
        catch(OperationCanceledException){}
        catch(Exception error){if(!IsDisposed&&!cancel.IsCancellationRequested)_context.ReportUiError("filter_thumbnail_failed",error);}
    }
}
