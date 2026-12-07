using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private EditorToolGroup? _guidedStyle, _guidedHighlights, _frameDetails;
    private EditorActionButton? _zoomAction, _speedAction;
    private readonly RoundedButton _cropOnVideo = new RoundedButton("Crop on video") { Name = "DrawVideoFrame", RaisedSurface = true, StrongLabel = true, AutoSize = false, Dock = DockStyle.Fill, MinimumSize = Size.Empty }.WithIcon("\uE7A8");

    private EditorToolGroup GuidedGroup(string title, string icon, IEnumerable<Control> controls)
        => new(title, icon, controls, true) { Bare = true, Padding = Padding.Empty, Margin = Padding.Empty };
    private void BuildGuidedVideoTools(List<(string Key, List<Control> Controls)> sections)
    {
        var source = sections.ToDictionary(s => s.Key, s => s.Controls);
        _tools.Controls.Clear();
        _frameDetails = AdvancedGroup(_tools, "Precise framing", "\uE9E9", source["Magnify"].Concat(source["Crop"]));
        var markTrim = source["Trim"][^1]; var emptiedTrimRow = source["Trim"][0];
        _drawCrop.Text = "Adjust frame handles"; _drawCrop.AccessibleName = "Adjust existing crop frame";
        var time = new GlassLayout { ColumnCount = 3, RowCount = 1, Height = 36, Width = 340, Margin = new(0, 0, 0, 10) };
        time.ColumnStyles.Add(new(SizeType.Percent, 47)); time.ColumnStyles.Add(new(SizeType.Percent, 6)); time.ColumnStyles.Add(new(SizeType.Percent, 47));
        time.Controls.Add(new ClipTimeInput(_start, false), 0, 0);
        time.Controls.Add(new GlassLabel { Text = "—", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter }, 1, 0);
        time.Controls.Add(new ClipTimeInput(_end, true), 2, 0);
        var cropRow = new GlassLayout { ColumnCount = 2, RowCount = 1, Height = 36, Width = 340, Margin = new(0, 6, 0, 6) };
        cropRow.RowStyles.Add(new(SizeType.Percent,100));
        cropRow.ColumnStyles.Add(new(SizeType.Percent, 100)); cropRow.ColumnStyles.Add(new(SizeType.Absolute, 52));
        _magnify.Dock = DockStyle.Fill; _magnify.Margin = new(2, 3, 2, 3);
        _magnify.CompactText = item => item is double zoom ? $"{zoom*100:0}%" : "Custom";
        _fitVideo.WithIcon("\uE740", true); _fitVideo.AutoSize = false; _fitVideo.MinimumSize = Size.Empty; _fitVideo.Dock = DockStyle.Fill; _fitVideo.Margin = new(2,3,2,3); _fitVideo.RaisedSurface = true;
        cropRow.Controls.Add(_cropOnVideo, 0, 0); cropRow.Controls.Add(_fitVideo, 1, 0);
        _cropOnVideo.Click += (_, _) =>
        {
            if (!CanEditCreator()) return;
            _preview.PickFocus = false; _cropAspect.SelectedIndex = 0;
            FlushHistory(); _preview.BeginCropDraw();
            var syncing = _syncing; _syncing = true;
            try { _drawCrop.Checked = true; } finally { _syncing = syncing; }
            _status.Text = "Drag a frame on the video. Esc cancels.";
        };
        _cropOnVideo.Text = "Draw crop";
        _cropAspect.Margin = new(3, 3, 3, 8);
        emptiedTrimRow.Dispose(); // Its two fields now live in the timecode inputs.
        var trim=GuidedGroup("Trim","\uE8C6",[time,markTrim]);
        _frameDetails.AddControl(StudioRow(_zoomAmount,_zoomPercent),first:true);_frameDetails.AddControl(_magnify,first:true);
        var aspectButtons=new[]{new RoundedButton("Original"),new("16:9"),new("9:16"),new("1:1")};
        var aspects=StudioChoices("CropAspectChoices",aspectButtons,StudioVideo,index=>_cropAspect.SelectedIndex=index+1);
        var aspectGlyphs=new[]{"\uE7F4",AppIcons.LandscapeFrame,AppIcons.PortraitFrame,AppIcons.SquareFrame};
        aspects.Height=54;
        for(var i=0;i<aspectButtons.Length;i++){aspectButtons[i].StackedIcon=true;aspectButtons[i].WithIcon(aspectGlyphs[i]);}
        _cropAspect.SelectedIndexChanged+=(_,_)=>
        {
            var index=_cropAspect.SelectedIndex-1;
            if(index>=0&&index<aspectButtons.Length)aspects.Select(aspectButtons[index]);else aspects.ClearSelection();
            for(var i=0;i<aspectButtons.Length;i++)aspectButtons[i].Emphasized=i==index;
        };
        var crop=GuidedGroup("Crop","\uE7A8",[aspects,cropRow,_frameDetails]);
        _toolGroups["Trim & frame"]=_toolGroups["Frame"]=_toolGroups["Magnify"]=crop;
        _toolGroups["Trim"]=trim;_toolGroups["Crop"]=crop;
        var zoom = GuidedGroup("Zoom", "\uE8A3", source["Zoom"]);
        var speed = GuidedGroup("Speed", "\uE917", source["Slow motion & speed"]);
        _toolGroups["Zoom"] = zoom; _toolGroups["Slow motion & speed"] = speed;
        _zoomAction = new("Add zoom", "\uE8A3", StudioVideo) { Name = "GuidedZoom", Detail = "No zoom" };
        _speedAction = new("Change speed", "\uEC4A", StudioVideo) { Name = "GuidedSpeed", Detail = "1×" };
        var smoothing = AdvancedGroup(_tools, "Smoothing", "\uE9E9", [_smoothRow]); zoom.AddControl(smoothing); _toolGroups["Smoothing"] = smoothing;
        zoom.AddControl(_zoomAction, first:true); speed.AddControl(_speedAction, first:true);
        _toolGroups["Motion"] = zoom;
        _zoomAction.Click += (_, _) => OpenGuidedMotion(1);
        _speedAction.Click += (_, _) => OpenGuidedMotion(2);


        source["Filters"].Remove(_styleGrid);
        var filterDetails=AdvancedGroup(_tools,"Filter range","\uE9E9",_filterRangeControls);_toolGroups["Filter controls"]=filterDetails;
        var all=new RoundedButton("Show all"){Name="AllVideoFilters",AutoSize=false,Height=32,Width=340,LinkStyle=true,StrongLabel=true}.WithIcon("\uE70D");
        all.Click+=async(_,_)=>
        {
            var expanded=!_allStyles;
            await AnimateToolLayoutAsync(_tools,()=>
            {
                _allStyles=expanded;var scale=DeviceDpi/96f;_styleGrid.RowStyles[1].Height=expanded?102*scale:0;_styleGrid.Height=(int)Math.Round((expanded?196:94)*scale);
                for(var i=3;i<_filterTiles.Count;i++)_filterTiles[i].Visible=expanded;
                all.Text=expanded?"Show less":"Show all";all.WithIcon(expanded?"\uE70E":"\uE70D");_guidedStyle?.PerformLayout();
            });
        };
        _guidedStyle=GuidedGroup("Filters","\uE71C",[_styleGrid,all,..source["Filters"],filterDetails]);_toolGroups["Style"]=_toolGroups["Filters"]=_guidedStyle;
        _guidedHighlights = GuidedGroup("Highlights", "\uE734", source["Highlights"]); _toolGroups["Highlights"] = _guidedHighlights;
        var around = AdvancedGroup(_tools, "Trim around a marker", "\uE8C6", _markerTrimControls); _guidedHighlights.AddControl(around); _toolGroups["Trim around a marker"] = around;
        _toolOwners[crop] = EditorTool.Crop; _toolOwners[trim] = EditorTool.Trim; _toolOwners[zoom] = EditorTool.Zoom; _toolOwners[speed] = EditorTool.Speed;
        _toolOwners[_guidedStyle] = EditorTool.Filters; _toolOwners[_guidedHighlights] = EditorTool.Highlights;
        _tools.Controls.AddRange([crop,trim,zoom,speed,_guidedStyle,_guidedHighlights]);
        _preview.CropChanged += _ =>
        {
            if (!_preview.CropMode && _status.Text == "Drag a frame on the video. Esc cancels.") _status.Text = "";
            SyncGuidedTools();
        };
        _cropAspect.SelectedIndexChanged += (_, _) => SyncGuidedTools();
        SyncGuidedTools();
    }
    private void OpenGuidedMotion(int lane)
    {
        if (!CanEditCreator()) return;
        var count = lane == 1 ? _zoomRegions.Length : _speedSections.Length;
        if (count == 0)
        {
            var end = Math.Min(_preview.Duration.TotalSeconds, _preview.Position.TotalSeconds + 2);
            var start = Math.Min(_preview.Position.TotalSeconds, Math.Max(0, end - .1));
            ChangeTimelineEffect(lane, -1, new(start, end, lane == 1 ? "160%" : "0.5×"));
        }
        var toggle = FindForm()?.Controls.Find(lane == 1 ? "ShowZoomTracks" : "ShowSpeedTracks", true).OfType<RoundedButton>().FirstOrDefault();
        if (toggle is { Emphasized: false }) toggle.PerformClick();
        var remaining = lane == 1 ? _zoomRegions.Length : _speedSections.Length;
        if (remaining > 0) Timeline.SelectMotion(lane, 0);
        OpenTool(lane == 1 ? "Zoom" : "Slow motion & speed");
    }
    private void SyncGuidedTools()
    {
        if (!_toolGroups.ContainsKey("Crop")) return;
        SyncRailEdits();
        // An empty list or a Remove button with nothing to remove is only noise.
        _speedList.Visible = _removeSpeed.Visible = _speedSections.Length > 0;
        _markerList.Visible = _removeMarker.Visible = _clipMarkers.Length > 0;
        _removeZoom.Visible = _zoomRegions.Length > 0;
        _drawCrop.Enabled = _preview.CropMode || _preview.Crop != new VideoCrop();
        if (_toolGroups.TryGetValue("Zoom", out var zoomGroup)) zoomGroup.Summary = _zoomRegions.Length == 0 ? "No zoom" : $"{_zoomRegions.Length} ranges";
        if (_toolGroups.TryGetValue("Slow motion & speed", out var speedGroup)) speedGroup.Summary = _speedSections.Length == 0 ? "1×" : $"{_speedSections.Length} ranges";
        if (_guidedStyle is not null) _guidedStyle.Summary = _filters.Length == 0 ? "Original" : $"{_filters.Length} ranges";
        if (_zoomAction is not null) { _zoomAction.Text = _zoomRegions.Length == 0 ? "Add zoom" : "Edit zoom"; _zoomAction.Detail = _zoomRegions.Length == 0 ? "No zoom" : $"{_zoomRegions.Length} {(_zoomRegions.Length == 1 ? "range" : "ranges")}"; }
        if (_speedAction is not null) _speedAction.Detail = _speedSections.Length == 0 ? "1×" : _speedSections.Length == 1 ? $"{_speedSections[0].Rate:0.##}×" : $"{_speedSections.Length} sections";
        if (_guidedHighlights is not null) _guidedHighlights.Summary = $"{_clipMarkers.Length} markers";
        var activeFilter = _selectedFilter >= 0 && _selectedFilter < _filters.Length ? _filters[_selectedFilter].Filter : _filters.Length == 0 ? VideoFilter.Original : _chosenFilter;
        _syncingFilterPicker=true;try{_filterPicker.SelectedItem=activeFilter;}finally{_syncingFilterPicker=false;}
        foreach(var tile in _filterTiles.Where(tile=>tile.QuickApply))tile.Selected=tile.Filter==activeFilter;
    }
}
