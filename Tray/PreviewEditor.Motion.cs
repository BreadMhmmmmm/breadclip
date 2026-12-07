using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private ZoomSection[] _zoomRegions=[];
    private SpeedSection[] _speedSections=[];
    private FilterSection[] _filters=[];
    private int _selectedZoom=-1,_selectedFilter=-1;
    private readonly ListBox _speedList=ToolList("SpeedSections"),_markerList=ToolList("HighlightMarkers");
    private readonly ModernSlider _motionZoom=new(){Name="MotionZoomAmount",Minimum=100,Maximum=400,Value=160,Width=120,AutoSize=false,Height=28,AccessibleName="Selected zoom amount"};
    private readonly Label _zoomRange=Copy(""),_speedRange=Copy("");
    private readonly ModernCheckBox _smoothIn=new(){Text="Smooth in",AutoSize=true,Checked=true},_smoothOut=new(){Text="Smooth out",AutoSize=true,Checked=true};
    private NavigationSidebar _speedChoices=null!; // Set by BuildCreatorTools.
    private bool _newSmoothIn=true,_newSmoothOut=true;
    private readonly NumericUpDown _speedIn=Seconds("Speed section start"),_speedOut=Seconds("Speed section end");
    private readonly ModernComboBox _speedRate=new(){Width=92,Name="SectionSpeed",AccessibleName="Section playback speed"};
    private readonly ModernCheckBox _duckAudio=new(){Name="DuckGameAudio",Text="Lower game audio during speech",AutoSize=true};
    private readonly ModernCheckBox _limitAudio=new(){Name="LimitClipAudio",Text="Prevent audio clipping",AutoSize=true};
    private readonly NumericUpDown _duckLevel=new ModernNumberBox{Minimum=5,Maximum=100,Value=30,Width=70,AccessibleName="Game volume during speech percent"};
    private readonly Label _effectHint=Copy("Lower game audio during speech; limit loud peaks.");
    private AudioProcessing _defaultProcessing=new();
    private readonly NumericUpDown _markerBefore=new ModernNumberBox{Minimum=.1m,Maximum=3600,Value=5,Width=70,DecimalPlaces=1,AccessibleName="Seconds before highlight"},
        _markerAfter=new ModernNumberBox{Minimum=.1m,Maximum=3600,Value=3,Width=70,DecimalPlaces=1,AccessibleName="Seconds after highlight"};
    private ClipMarker[] _clipMarkers=[];
    private AudioProcessing AudioOptions=>new(_duckAudio.Checked,(double)_duckLevel.Value/100,_limitAudio.Checked);
    internal VideoEdit CurrentEdit=>new(TimeSpan.FromSeconds((double)_start.Value),TimeSpan.FromSeconds((double)_end.Value),_preview.Crop,
        (double)_clipVolume.Value/100,Timeline.TrackGains,Speeds:_speedSections,Processing:AudioOptions,ZoomRanges:_zoomRegions,Filters:_filters,SoundEffects:_soundEffects,Texts:_texts,Blurs:_blurs,DrawText:TextPainter.Picture);
    private static ListBox ToolList(string name)=>new ClipToolList{Name=name,AccessibleName=name,Width=300,Height=70};
    private readonly RoundedButton _removeZoom=new("Remove range"){Name="RemoveZoomRange"},_removeSpeed=new("Remove section"){Name="RemoveSpeedSection"},_removeMarker=new("Remove marker"){Name="RemoveClipMarker"};
    private void BuildCreatorTools()
    {
        _tools.Controls.Add(Heading("Zoom"));
        _zoomRange.Margin=new(3,4,3,4);_tools.Controls.Add(_zoomRange);
        _tools.Controls.Add(SliderRow("Amount",_motionZoom));
        var zoomTimes=Tiles(BlockTime(1,_zoomIn,false,"From","Zoom start"),BlockTime(1,_zoomOut,true,"To","Zoom end"));
        var easeIn=ToggleRow("Glide in",_smoothIn);var easeOut=ToggleRow("Glide out",_smoothOut);
        _blockControls[1].AddRange([zoomTimes,easeIn,easeOut]);_tools.Controls.Add(zoomTimes);_tools.Controls.Add(easeIn);_tools.Controls.Add(easeOut);
        foreach(var row in BlockActions(1,_removeZoom,"Delete zoom"))_tools.Controls.Add(row);
        _removeZoom.Click+=(_,_)=>{if(SelectedBlock(1)>=0){Timeline.SelectMotion(1,_selectedZoom,quiet:true);DeleteSelection();}};
        _motionZoom.ValueChanged+=(_,_)=>{if(!_syncingMotionFields)UpdateZoomOptions();};
        _preview.FocusPicked+=(x,y)=>{if(_selectedZoom<0||_selectedZoom>=_zoomRegions.Length)return;var values=_zoomRegions.ToArray();values[_selectedZoom]=values[_selectedZoom] with{X=x,Y=y};TryEffects(values,_speedSections,_filters);_preview.PickFocus=true;};
        _smoothIn.CheckedChanged+=(_,_)=>{if(_syncingMotionFields)return;_newSmoothIn=_smoothIn.Checked;UpdateZoomOptions();};
        _smoothOut.CheckedChanged+=(_,_)=>{if(_syncingMotionFields)return;_newSmoothOut=_smoothOut.Checked;UpdateZoomOptions();};
        BuildFilterControls();
        _tools.Controls.Add(Heading("Slow motion & speed"));_speedIn.Width=_speedOut.Width=88;
        foreach(var rate in new[]{.25,.5,.75,1d,1.5,2})_speedRate.Items.Add(rate);
        _speedList.SelectedIndexChanged+=(_,_)=>SyncSelectedMotionFields();_speedRate.FormattingEnabled=true;
        _speedRate.Format+=(_,e)=>e.Value=$"{e.ListItem}×";_speedRate.SelectedItem=.5;
        // Six speeds in one bar. Choosing one with nothing selected changes the moment at the playhead.
        var rates=_speedRate.Items.Cast<double>().Select(rate=>new RoundedButton($"{rate:0.##}×"){AccessibleName=$"{rate:0.##} times speed"}).ToArray();
        _speedChoices=StudioChoices("SpeedRateChoices",rates,EditorToolRail.Tint(EditorTool.Speed),index=>{_speedRate.SelectedIndex=index;if(SelectedBlock(2)<0&&!_syncingMotionFields)AddBlock(2);});_speedChoices.Height=54;
        void ShowRate(){var at=_speedRate.SelectedIndex;for(var i=0;i<rates.Length;i++)rates[i].Emphasized=i==at;if(at>=0)_speedChoices.Select(rates[at]);else _speedChoices.ClearSelection();}
        _speedRate.SelectedIndexChanged+=(_,_)=>ShowRate();ShowRate();
        _tools.Controls.Add(_speedRange);_tools.Controls.Add(_speedChoices);
        var speedTimes=Tiles(BlockTime(2,_speedIn,false,"From","Speed section start"),BlockTime(2,_speedOut,true,"To","Speed section end"));
        _blockControls[2].Add(speedTimes);_tools.Controls.Add(speedTimes);
        foreach(var row in BlockActions(2,_removeSpeed,"Delete speed change"))_tools.Controls.Add(row);
        _removeSpeed.Click+=(_,_)=>{if(SelectedBlock(2)>=0){Timeline.SelectMotion(2,_speedList.SelectedIndex,quiet:true);DeleteSelection();}};
        _speedList.Click+=(_,_)=>{if(SelectedBlock(2)>=0)Timeline.SelectMotion(2,_speedList.SelectedIndex);};
        _tools.Controls.Add(_speedList);
        BuildTextControls();BuildBlurControls();BuildMotionTimeline();BuildMarkerTools();
        _duckAudio.AccentTint=_limitAudio.AccentTint=StudioAudio;
        _audioTools.Controls.Add(Heading("Voice & mix protection"));_audioTools.Controls.Add(ToggleRow("Lower the game when someone speaks",_duckAudio));
        _audioTools.Controls.Add(StudioRow(StudioLabel("Game level during speech (%)"),_duckLevel,80,40));_audioTools.Controls.Add(ToggleRow("Prevent clipping",_limitAudio));_audioTools.Controls.Add(_effectHint);
        _duckAudio.CheckedChanged+=(_,_)=>CreatorAudioChanged();_limitAudio.CheckedChanged+=(_,_)=>CreatorAudioChanged();_duckLevel.ValueChanged+=(_,_)=>CreatorAudioChanged();
        foreach(var list in new[]{_speedList,_markerList}){list.BackColor=WindowTheme.Input;list.ForeColor=WindowTheme.Text;}
    }
    private bool CanEditCreator()=>!Busy&&_preview.LoadedPath is not null&&_preview.Duration>TimeSpan.Zero;
    private bool TryEffects(ZoomSection[] zoom,SpeedSection[] speed,FilterSection[] filters)
    {
        if(!CanEditCreator())return false;
        try
        {
            var candidate=CurrentEdit with{ZoomRanges=zoom,Speeds=speed,Filters=filters};candidate.Validate(_preview.Duration,_preview.SourceSize.Width,_preview.SourceSize.Height);
            _zoomRegions=zoom;_speedSections=speed;_filters=filters;SyncMotionLists();ApplyCreatorPreview();RecordEdit();_status.Text="";return true;
        }
        catch(ArgumentException error){_status.Text=error.Message;return false;}
    }
    private void UpdateZoomOptions()
    {
        if(_selectedZoom<0||_selectedZoom>=_zoomRegions.Length)return;
        var values=_zoomRegions.ToArray();values[_selectedZoom]=values[_selectedZoom] with{Zoom=_motionZoom.Value/100d,SmoothIn=_newSmoothIn,SmoothOut=_newSmoothOut};TryEffects(values,_speedSections,_filters);
    }
    private void SyncMotionLists()
    {
        var speedIndex=_speedList.SelectedIndex;_syncingMotionFields=true;
        try{_speedList.Items.Clear();foreach(var r in _speedSections)_speedList.Items.Add($"{r.Start:0.00}–{r.End:0.00}s · {r.Rate:0.##}×");_speedList.SelectedIndex=speedIndex<_speedSections.Length?speedIndex:-1;}
        finally{_syncingMotionFields=false;}
        if(_selectedZoom>=_zoomRegions.Length)_selectedZoom=-1;if(_selectedFilter>=_filters.Length)_selectedFilter=-1;
        SyncMotionTracks();SyncSelectedMotionFields();SyncGuidedTools();
    }
    private void CreatorAudioChanged(){if(_syncing||_applyingHistory)return;ApplyCreatorPreview();RecordEdit();}
    private void ApplyCreatorPreview(){if(_preview.LoadedPath is not null&&_preview.Duration>TimeSpan.Zero)_preview.ConfigureEffects(_zoomRegions,_speedSections,_filters,AudioOptions);}
    private void ResetCreatorTools()
    {
        _soundEffects=[];_selectedSound=-1;_preview.SetSoundEffects([]);Timeline.SetSoundEffects([]);
        _texts=[];_blurs=[];_selectedText=_selectedBlur=-1;ShowOverlays();
        _zoomRegions=[];_speedSections=[];_filters=[];_selectedZoom=_selectedFilter=-1;_preview.PickFocus=false;
        _duckAudio.Checked=_defaultProcessing.DuckGame;_limitAudio.Checked=_defaultProcessing.Limiter;_duckLevel.Value=(decimal)_defaultProcessing.DuckLevel*100;
        _speedList.ClearSelected();_syncingMotionFields=true;
        try{foreach(var field in new[]{_speedIn,_speedOut,_zoomIn,_zoomOut,_soundIn,_textIn,_textOut,_blurIn,_blurOut})field.Maximum=Math.Max(0,(decimal)_preview.Duration.TotalSeconds);_speedIn.Value=0;_speedOut.Value=Math.Min(2,_speedOut.Maximum);}
        finally{_syncingMotionFields=false;}
        SyncMotionLists();ApplyCreatorPreview();
    }
    private void BuildMarkerTools()
    {
        _tools.Controls.Add(Heading("Highlights"));
        _tools.Controls.Add(Copy($"Mark with {_context.Creator.MarkerBinding.Name}. Double-click a marker to jump to it."));
        var add = new RoundedButton("Pin this moment") { Name = "AddClipMarker" }; var trim = new RoundedButton("Trim around pin") { Name = "TrimAroundMarker" };
        add.Emphasized = true;
        _tools.Controls.Add(Pair(add, trim));
        _tools.Controls.Add(StudioRow(StudioLabel("Keep before (seconds)"), _markerBefore, 80, 40)); _tools.Controls.Add(StudioRow(StudioLabel("Keep after (seconds)"), _markerAfter, 80, 40));
        _tools.Controls.Add(_markerList); _tools.Controls.Add(Wide(_removeMarker));
        add.Click += (_, _) => ChangeMarkers(_clipMarkers.Append(new(Math.Round(_preview.Position.TotalSeconds, 3))).OrderBy(m => m.Seconds).ToArray());
        _removeMarker.Click += (_, _) => { if (_markerList.SelectedIndex >= 0) ChangeMarkers(_clipMarkers.Where((_, i) => i != _markerList.SelectedIndex).ToArray()); };
        _markerList.DoubleClick += (_, _) => { if (_markerList.SelectedIndex >= 0) { _preview.Pause(); _preview.Seek(TimeSpan.FromSeconds(_clipMarkers[_markerList.SelectedIndex].Seconds)); } };
        trim.Click += (_, _) =>
        {
            if (!CanEditCreator() || _markerList.SelectedIndex < 0) return;
            var time = (decimal)_clipMarkers[_markerList.SelectedIndex].Seconds; _start.Value = Math.Max(0, time - _markerBefore.Value); _end.Value = Math.Min(_end.Maximum, time + _markerAfter.Value);
            _preview.Pause(); _preview.Seek(TimeSpan.FromSeconds((double)_start.Value));
        };
    }
    private void LoadCreatorClip()
    {
        if (_preview.LoadedPath is not { } path) return;
        try { var layout=ClipAudioLayout.Read(path); _defaultProcessing = layout?.Processing ?? new(); _sourceMasterGain=layout?.MasterGain??1; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        { _sourceMasterGain=1; _defaultProcessing = new(); _context.ReportUiError("clip_processing_metadata_failed", error); }
        var syncing = _syncing; _syncing = true; try { ResetCreatorTools(); _clipVolume.Value=(decimal)_sourceMasterGain*100; _preview.SetEditVolume(_sourceMasterGain); Timeline.Gain=_sourceMasterGain; } finally { _syncing = syncing; }
        _clipMarkers = (ClipNotes.Read(path).Markers ?? []).ToArray(); SyncMarkers(); ResetHistory();
    }
    private void SyncMarkers()
    { _markerList.Items.Clear(); foreach (var marker in _clipMarkers) _markerList.Items.Add($"{marker.Seconds:0.00}s · {marker.Label}"); Timeline.SetMarkers(_clipMarkers); SyncGuidedTools(); }
    private void ChangeMarkers(ClipMarker[] markers)
    {
        if (!CanEditCreator()) return;
        try { (ClipNotes.Read(_preview.LoadedPath!) with { Markers = markers }).Write(_preview.LoadedPath!); _clipMarkers = markers; SyncMarkers(); }
        catch (Exception error) { _status.Text = "Could not save marker: " + error.Message; }
    }
}
