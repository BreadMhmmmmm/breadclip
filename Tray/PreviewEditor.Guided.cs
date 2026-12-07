using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private EditorToolGroup? _guidedStyle, _guidedHighlights, _frameDetails;
    private EditorActionButton? _zoomAction, _speedAction;
    private readonly RoundedButton _cropOnVideo = new RoundedButton("Crop on video") { Name = "DrawVideoFrame", RaisedSurface = true, StrongLabel = true, AutoSize = false, Dock = DockStyle.Fill, MinimumSize = Size.Empty }.WithIcon("\uE7A8");

    private readonly PaneValueTile _trimLength = new("Length"), _cropSize = new("Output size");
    private ClipTimeInput _trimStart = null!, _trimEnd = null!; // Set by BuildGuidedVideoTools.
    private void FollowTrim(TimeSpan start, TimeSpan end)
    { _trimStart.Follow(start.TotalSeconds); _trimEnd.Follow(end.TotalSeconds); _trimLength.Value = ClipTimeInput.Format(Math.Max(0, (end - start).TotalSeconds)); }
    // Large values side by side, at equal widths.
    private static GlassLayout Tiles(params Control[] tiles)
    {
        var row = new GlassLayout { ColumnCount = tiles.Length, RowCount = 1, Width = 340, Height = 68, Margin = new(0, 3, 0, 6) }; row.RowStyles.Add(new(SizeType.Percent, 100));
        for (var i = 0; i < tiles.Length; i++) { row.ColumnStyles.Add(new(SizeType.Percent, 100f / tiles.Length)); tiles[i].Dock = DockStyle.Fill; tiles[i].Margin = new(i == 0 ? 0 : 5, 2, i == tiles.Length - 1 ? 0 : 5, 2); row.Controls.Add(tiles[i], i, 0); }
        return row;
    }
    private static GlassLayout OneTile(Control tile) => Tiles(tile);

    private EditorToolGroup GuidedGroup(string title, string icon, IEnumerable<Control> controls)
        => new(title, icon, controls, true) { Bare = true, Padding = Padding.Empty, Margin = Padding.Empty };
    private void BuildGuidedVideoTools(List<(string Key, List<Control> Controls)> sections)
    {
        var source = sections.ToDictionary(s => s.Key, s => s.Controls);
        _tools.Controls.Clear();
        _frameDetails = AdvancedGroup(_tools, "Precise framing", "\uE9E9", source["Magnify"].Concat(source["Crop"]));
        var markTrim = source["Trim"][^1]; var emptiedTrimRow = source["Trim"][0];
        _drawCrop.Text = "Adjust frame handles"; _drawCrop.AccessibleName = "Adjust existing crop frame";
        _trimStart = new(_start, false, "Start"); _trimEnd = new(_end, true, "End"); var time = Tiles(_trimStart, _trimEnd, _trimLength);
        _magnify.Margin = new(2, 3, 2, 3);
        _magnify.CompactText = item => item is double zoom ? $"{zoom*100:0}%" : "Custom";
        _fitVideo.Text = "Whole picture"; _fitVideo.AccessibleName = "Show the whole picture";
        var cropRow = Pair(_cropOnVideo, _fitVideo);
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
        var trim=GuidedGroup("Trim","\uE8C6",[time,markTrim]);_trimLength.Value=ClipTimeInput.Format(0);
        _zoomPercent.Dock=DockStyle.None;_zoomPercent.Anchor=AnchorStyles.Left|AnchorStyles.Right;_zoomPercent.Margin=Padding.Empty;_zoomAmount.FaderValue=_=>"";
        _frameDetails.AddControl(SliderRow("Zoom",_zoomAmount,_zoomPercent,80),first:true);_frameDetails.AddControl(_magnify,first:true);
        var aspectButtons=new[]{new RoundedButton("Original"),new("16:9"),new("9:16"),new("1:1")};
        var aspects=StudioChoices("CropAspectChoices",aspectButtons,StudioVideo,index=>_cropAspect.SelectedIndex=index+1);
        // Each card draws the shape it makes, in its real proportions.
        aspects.Height=104;
        for(var i=0;i<aspectButtons.Length;i++)
        {
            var index=i;aspectButtons[i].StackedIcon=true;
            aspectButtons[i].IconPainter=(graphics,box,color)=>
            {
                var size=_preview.SourceSize;var ratio=index switch{1=>16d/9,2=>9d/16,3=>1d,_=>size.Height>0?size.Width/(double)size.Height:16d/9};
                var width=(float)(ratio>=1?box.Width*.86:box.Height*.86*ratio);var height=(float)(width/ratio);
                var frame=new RectangleF(box.X+(box.Width-width)/2,box.Y+(box.Height-height)/2,width,height);
                using var shape=WindowTheme.Round(frame,Math.Min(5,Math.Min(width,height)/4));using var pen=new Pen(color,2*box.Width/44f);
                if(index==0){using var fill=new SolidBrush(Color.FromArgb(60,color));graphics.FillPath(fill,shape);}
                graphics.DrawPath(pen,shape);
            };
        }
        _cropAspect.SelectedIndexChanged+=(_,_)=>
        {
            var index=_cropAspect.SelectedIndex-1;
            if(index>=0&&index<aspectButtons.Length)aspects.Select(aspectButtons[index]);else aspects.ClearSelection();
            for(var i=0;i<aspectButtons.Length;i++)aspectButtons[i].Emphasized=i==index;
        };
        var crop=GuidedGroup("Crop","\uE7A8",[aspects,OneTile(_cropSize),cropRow,_frameDetails]);
        _toolGroups["Trim & frame"]=_toolGroups["Frame"]=_toolGroups["Magnify"]=crop;
        _toolGroups["Trim"]=trim;_toolGroups["Crop"]=crop;
        var zoom = GuidedGroup("Zoom", "\uE8A3", source["Zoom"]);
        var speed = GuidedGroup("Speed", "\uE917", source["Slow motion & speed"]);
        _toolGroups["Zoom"] = zoom; _toolGroups["Slow motion & speed"] = speed;
        _zoomAction = new("Add zoom", "\uE8A3", StudioVideo) { Name = "GuidedZoom", Detail = "No zoom" };
        _speedAction = new("Change speed", "\uEC4A", StudioVideo) { Name = "GuidedSpeed", Detail = "1×" };
        _toolGroups["Smoothing"] = zoom;
        _zoomAction.Margin = _speedAction.Margin = new(3, 3, 3, 6); zoom.AddControl(_zoomAction); speed.AddControl(_speedAction);
        _toolGroups["Motion"] = zoom;
        _zoomAction.Click += (_, _) => OpenGuidedMotion(1);
        _speedAction.Click += (_, _) => OpenGuidedMotion(2);


        _guidedStyle=GuidedGroup("Filters","\uE71C",[..source["Filters"],.._filterRangeControls]);
        _toolGroups["Style"]=_toolGroups["Filters"]=_toolGroups["Filter controls"]=_guidedStyle;
        _guidedHighlights = GuidedGroup("Highlights", "\uE734", source["Highlights"]); _toolGroups["Highlights"] = _guidedHighlights;
        _toolGroups["Trim around a marker"] = _guidedHighlights;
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
    // With a range selected its own settings are already shown, so there is nothing left to open.
    private void SyncMotionActions()
    {
        if (_zoomAction is not null) _zoomAction.Visible = _selectedZoom < 0 || _selectedZoom >= _zoomRegions.Length;
        if (_speedAction is not null) _speedAction.Visible = _speedList.SelectedIndex < 0;
    }
    private void SyncGuidedTools()
    {
        if (!_toolGroups.ContainsKey("Crop")) return;
        SyncRailEdits();
        // An empty list or a Remove button with nothing to remove is only noise.
        _speedList.Visible = _removeSpeed.Visible = _speedSections.Length > 0;
        _markerList.Visible = _removeMarker.Visible = _clipMarkers.Length > 0;
        ((ClipToolList)_speedList).FitItems(); ((ClipToolList)_markerList).FitItems();
        _removeZoom.Visible = _zoomRegions.Length > 0;
        _drawCrop.Enabled = _preview.CropMode || _preview.Crop != new VideoCrop();
        if (_toolGroups.TryGetValue("Zoom", out var zoomGroup)) zoomGroup.Summary = _zoomRegions.Length == 0 ? "No zoom" : $"{_zoomRegions.Length} ranges";
        if (_toolGroups.TryGetValue("Slow motion & speed", out var speedGroup)) speedGroup.Summary = _speedSections.Length == 0 ? "1×" : $"{_speedSections.Length} ranges";
        if (_guidedStyle is not null) _guidedStyle.Summary = _filters.Length == 0 ? "Original" : $"{_filters.Length} ranges";
        SyncMotionActions();
        if (_zoomAction is not null) { _zoomAction.Text = _zoomRegions.Length == 0 ? "Add zoom at playhead" : "Edit zoom"; _zoomAction.Detail = _zoomRegions.Length == 0 ? "No zoom" : $"{_zoomRegions.Length} {(_zoomRegions.Length == 1 ? "range" : "ranges")}"; }
        if (_speedAction is not null) _speedAction.Text = _speedSections.Length == 0 ? "Slow down at playhead" : "Edit speed";
        if (_speedAction is not null) _speedAction.Detail = _speedSections.Length == 0 ? "1×" : _speedSections.Length == 1 ? $"{_speedSections[0].Rate:0.##}×" : $"{_speedSections.Length} sections";
        if (_guidedHighlights is not null) _guidedHighlights.Summary = $"{_clipMarkers.Length} markers";
        var activeFilter = _selectedFilter >= 0 && _selectedFilter < _filters.Length ? _filters[_selectedFilter].Filter : _filters.Length == 0 ? VideoFilter.Original : _chosenFilter;
        foreach(var tile in _filterTiles)tile.Selected=tile.Filter==activeFilter;
    }
}
