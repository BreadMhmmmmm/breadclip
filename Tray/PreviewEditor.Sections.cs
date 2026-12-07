using InstantReplay.Poc.Diagnostics;

namespace InstantReplay.Tray;

internal enum ClipToolSection { Export, Video, Audio, Captions }

internal sealed partial class PreviewEditor
{
    private readonly FlowLayoutPanel _audioTools = Column(), _exportTools = Column(), _trackTools = Column(), _captionTools = Column();
    private readonly GlassPanel _sectionContent = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly SmoothPanel[] _sections = Enumerable.Range(0, 4).Select(index => new SmoothPanel
        { Name = "EditorSection" + index, Dock = DockStyle.Fill, Margin = Padding.Empty, Visible = false }).ToArray();
    private readonly Font _sectionFont=new(UiFonts.Family,9.5f,FontStyle.Bold);
    private EditorScrollFade[] _sectionEdges=[];
    private readonly UiTransition _sectionMotion = new();
    private readonly Dictionary<int, (TrackBar Slider, Label Level, RoundedButton Mute)> _trackControls = [];
    private readonly EditorTool[] _sectionTool = [EditorTool.Export, EditorTool.Crop, EditorTool.Audio, EditorTool.Captions];
    private EditorTool _tool = EditorTool.Crop, _requestedTool = EditorTool.Crop;
    private int _section => SectionOf(_tool);
    private int _sectionRequest;
    private bool _preparingTool;
    private bool _syncingTracks;
    internal int SelectedSection => _section;
    internal EditorTool SelectedTool => _tool;
    private static int SectionOf(EditorTool tool) => tool switch
    { EditorTool.Export => 0, EditorTool.Audio or EditorTool.Sounds => 2, EditorTool.Captions => 3, _ => 1 };
    internal Task SectionTransition => _sectionMotion.Completion;

    private void BuildSections(TableLayoutPanel layout)
    {
        Controls.Add(_rail);
        _rail.ToolInvoked += tool => _ = InvokeToolAsync(tool);
        ChangesStateChanged += SyncRailEdits;
        var columns = new[] { _exportTools, _tools, _audioTools, _captionTools };
        for (var i = 0; i < 4; i++)
        {
            if (i == (int)ClipToolSection.Video) continue; // Built with the crop controls in the constructor.
            var column = columns[i];
            var wrapper = Column(); wrapper.Controls.Add(column); _sections[i].Controls.Add(wrapper);
        }
        for (var i = 0; i < 4; i++)
        {
            var viewport = _sections[i]; var column = columns[i];
            viewport.Resize += (_, _) =>
            {
                // A section that has not been shown yet still has its default width.
                var width = ToolColumnWidth(_sectionContent);
                SizeToolColumn(column,width);
            };
        }
        _sectionContent.Controls.AddRange(_sections);
        _sectionEdges=_sections.Select((viewport,index)=>new EditorScrollFade(viewport,columns[index]){Name="EditorBottomFade"+index}).ToArray();
        _sectionContent.Controls.AddRange(_sectionEdges);

        layout.Controls.Add(_inspectorHeader, 0, 0);
        layout.Controls.Add(_sectionContent, 0, 2);
        _status.Dock = DockStyle.Top; _status.Margin = new Padding(3, 8, 3, 0); layout.Controls.Add(_status, 0, 3);
        _resetArea.Padding = new(4, 2, 4, 0); _resetArea.Controls.Add(_outputHint);
        layout.Controls.Add(_shareDock,0,4);layout.Controls.Add(_resetArea,0,5);
        _shareFooter.ColumnStyles.Add(new(SizeType.Percent,50));
        _shareFooter.ColumnStyles.Add(new(SizeType.Percent,50));
        _shareFooter.RowStyles.Add(new(SizeType.Percent,100));
        _shareAction.Margin=new Padding(0,0,8,0);
        _shareOutput.Dock=DockStyle.Fill;_shareOutput.Margin=new Padding(8,0,0,0);
        var videoDetails=new GlassLayout{Name="EditorVideoDetails",Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=new(0,0,8,0)};
        videoDetails.ColumnStyles.Add(new(SizeType.Percent,100));
        videoDetails.RowStyles.Add(new(SizeType.Absolute,22));videoDetails.RowStyles.Add(new(SizeType.Percent,100));
        videoDetails.Controls.Add(new GlassLabel{Text="Video details",Dock=DockStyle.Fill,ForeColor=WindowTheme.Secondary},0,0);
        videoDetails.Controls.Add(_videoDetails,0,1);
        _shareFooter.Controls.Add(videoDetails,0,0);_shareFooter.Controls.Add(_shareOutput,1,0);
        _resetArea.Visible=false;
        Controls.Add(_sectionMotion); _sectionMotion.BringToFront(); SettleSection((int)ClipToolSection.Video);
        VisibleChanged += (_, _) => { if (!Visible) SettleSection(); };
    }

    internal Task ShowSectionAsync(int index,Action? prepare=null)
        => index is < 0 or > 3 || index == SectionOf(_requestedTool) ? Task.CompletedTask : ShowToolAsync(_sectionTool[index],prepare);

    // The rail opens a tool, and closes the pane when its open tool is pressed again.
    private async Task InvokeToolAsync(EditorTool tool)
    {
        if (Busy || IsDisposed) return;
        if (!_paneExpanded) { if (_expandPane is { } expand) await expand(() => SettleTool(tool)); }
        else if (tool == _requestedTool) _paneToggle?.PerformClick();
        else await ShowToolAsync(tool);
    }
    internal async Task ShowToolAsync(EditorTool tool,Action? prepare=null)
    {
        if (Busy || IsDisposed || tool == _requestedTool) return;
        if (!_paneExpanded) { SettleTool(tool); prepare?.Invoke(); return; }
        var request = ++_sectionRequest;
        _requestedTool = tool;
        _rail.Select(tool);
        foreach(var edge in _sectionEdges)edge.SetMotionActive(true);
        try
        {
            var version=_sectionMotion.Prepare(_sectionContent,backwards:tool<_tool,kind:NavigationMotion.ToolPage);
            if(!await _sectionMotion.WaitForExitAsync(version)||IsDisposed||request!=_sectionRequest)return;
            _preparingTool=true;
            try{ApplyTool(tool);prepare?.Invoke();_sectionContent.PerformLayout();}
            finally{_preparingTool=false;}
            await _sectionMotion.RevealAsync(_sectionContent,version);
        }
        finally
        {
            if(!IsDisposed)foreach(var edge in _sectionEdges)edge.SetMotionActive(false);
        }
    }

    internal void SettleSection(int? index = null)
    {
        if (index is null && !_sectionMotion.CoversNativeVideo && _tool == _requestedTool) return;
        SettleTool(index is { } section ? _sectionTool[section] : _requestedTool);
    }
    internal void SettleTool(EditorTool tool)
    {
        _sectionRequest++; _requestedTool = tool;
        _sectionMotion.Cancel(); ApplyTool(tool); _rail.Settle();
    }
    private void ApplyTool(EditorTool tool)
    {
        if (tool != EditorTool.Crop)
        {
            _preview.CancelCropDraw();
            if (_drawCrop.Checked)
            {
                var syncing = _syncing; _syncing = true;
                try { _drawCrop.Checked = false; }
                finally { _syncing = syncing; }
            }
        }
        if (tool != EditorTool.Zoom) _preview.PickFocus = false;
        var changed = _tool != tool;
        _tool = tool; var index = _section; _sectionTool[index] = tool;
        var column = new[] { _exportTools, _tools, _audioTools, _captionTools }[index];
        column.SuspendLayout();
        try
        {
            if (index is 1 or 2)
                foreach (Control group in column.Controls) group.Visible = _toolOwners.GetValueOrDefault(group, index == 2 ? EditorTool.Audio : EditorTool.Crop) == tool;
        }
        finally { column.ResumeLayout(true); }
        SizeToolColumn(column, ToolColumnWidth(_sectionContent));
        for (var i = 0; i < 4; i++) _sections[i].Visible = i == index;
        if (changed && _sections[index].AutoScrollPosition.Y != 0)
            FloatingScrollSurface.UpdateScroll(_sections[index], () => _sections[index].AutoScrollPosition = Point.Empty);
        _toolTitle.Text = EditorToolRail.Tools.First(entry => entry.Tool == tool).Title;
        _rail.Select(tool);
        _sections[index].BringToFront(); _sectionEdges[index].RefreshEdge(); _sectionContent.PerformLayout();
    }

    private void ClearTrackTools()
    {
        _trackControls.Clear();
        foreach (var control in _trackTools.Controls.Cast<Control>().ToArray()) control.Dispose();
    }
    private void BuildTrackTools(ClipWaveforms data)
    {
        ClearTrackTools();
        foreach (var track in data.Tracks)
        {
            var slider = new ModernSlider { Name = "AudioTrackGain-" + track.Stream, AccessibleName = track.Name + " volume",
                Minimum = 0, Maximum = InstantReplay.Poc.Audio.AudioMixSettings.MaximumPercent, Value = (int)Math.Round(track.DefaultGain * 100), Width = 180, Height = 28, AutoSize = false, TickStyle = TickStyle.None };
            var level = new GlassLabel { AutoSize = false, Width = 42, Height = 28, TextAlign = ContentAlignment.MiddleRight };
            var mute = new RoundedButton("Mute " + track.Name) { Name = "AudioTrackMute-" + track.Stream, Borderless = true }.WithIcon("\uE767", true);
            var group = new GlassLayout { ColumnCount = 4, RowCount = 1, Width = 340, Height = 36, Margin = new(0, 3, 0, 7) };
            group.RowStyles.Add(new(SizeType.Percent,100));
            group.ColumnStyles.Add(new(SizeType.Absolute, 88)); group.ColumnStyles.Add(new(SizeType.Percent, 100));
            group.ColumnStyles.Add(new(SizeType.Absolute, 44)); group.ColumnStyles.Add(new(SizeType.Absolute, 32));
            var sourceName = track.Name.Contains("Microphone", StringComparison.OrdinalIgnoreCase) ? "Mic" :
                track.Name.Contains("Discord", StringComparison.OrdinalIgnoreCase) ? "Discord" :
                track.Name.Contains("Gameplay", StringComparison.OrdinalIgnoreCase) ? "Game" : track.Name;
            var name = new GlassLabel { Text = sourceName, AccessibleName = track.Name, ForeColor = EditorTrackColors.Source(track.Name), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Margin = Padding.Empty };
            var sourceCell=new GlassLayout{ColumnCount=2,RowCount=1,Dock=DockStyle.Fill,Margin=Padding.Empty};
            sourceCell.ColumnStyles.Add(new(SizeType.Absolute,22));sourceCell.ColumnStyles.Add(new(SizeType.Percent,100));
            sourceCell.RowStyles.Add(new(SizeType.Percent,100));
            var sourceIcon=new ControlFace((graphics,bounds)=>
            {
                if(sourceName=="Discord")DiscordBrand.DrawTrackIcon(graphics,bounds);
                else AppIcons.Draw(graphics,sourceName=="Mic"?"\uE1D6":"\uE990",bounds,EditorTrackColors.Source(track.Name));
            });
            sourceCell.Controls.Add(sourceIcon,0,0);sourceCell.Controls.Add(name,1,0);
            slider.Dock = level.Dock = DockStyle.Fill; mute.Dock=DockStyle.None;mute.Anchor=AnchorStyles.None;mute.Size=new(32,32); mute.AutoSize = false; mute.MinimumSize = Size.Empty;
            slider.AccentTint=EditorTrackColors.Source(track.Name);
            mute.AccentTint=EditorTrackColors.Source(track.Name);
            mute.IconPainter=(graphics,bounds,color)=>AppIcons.DrawVolume(graphics,bounds,color,slider.Value/100d);
            slider.Margin = new(0, 5, 8, 5); level.Margin = mute.Margin = Padding.Empty;
            group.Controls.Add(sourceCell, 0, 0); group.Controls.Add(slider, 1, 0); group.Controls.Add(level, 2, 0); group.Controls.Add(mute, 3, 0);
            _trackTools.Controls.Add(group);
            _trackControls.Add(track.Stream, (slider, level, mute));
            slider.ValueChanged += (_, _) =>
            {
                if (_syncingTracks) return;
                Timeline.SetTrackGain(track.Stream, slider.Value / 100.0);
            };
            mute.Click += (_, _) => Timeline.ToggleTrackMute(track.Stream);
            WindowTheme.Apply(group);
        }
        SyncTrackTools();
    }
    private void SyncTrackTools()
    {
        _syncingTracks = true;
        try
        {
            var gains = Timeline.TrackGains;
            foreach (var (stream, controls) in _trackControls)
            {
                var gain = gains.GetValueOrDefault(stream, 1);
                controls.Slider.Value = Math.Clamp((int)Math.Round(gain * 100), 0, controls.Slider.Maximum); controls.Level.Text = $"{controls.Slider.Value}%";
                controls.Mute.Text = (gain == 0 ? "Unmute " : "Mute ") + _waveforms?.Tracks.FirstOrDefault(track => track.Stream == stream)?.Name;
                controls.Mute.WithIcon(gain == 0 ? "\uE74F" : "\uE767", true); controls.Mute.MinimumSize = new Size(30, 30); controls.Mute.Size = controls.Mute.MinimumSize;
            }
        }
        finally { _syncingTracks = false; }
    }
}
