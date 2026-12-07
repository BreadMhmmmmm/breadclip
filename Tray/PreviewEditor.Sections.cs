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
    private readonly Dictionary<int, (TrackBar Slider, RoundedButton Mute)> _trackControls = [];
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
        _sectionContent.Controls.Add(_shareDock);layout.Controls.Add(_resetArea,0,5);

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
        if (!_paneExpanded) { if (_expandPane is { } expand) { await expand(() => SettleTool(tool)); ToolOpened(tool); } }
        else if (tool == _requestedTool) _paneToggle?.PerformClick();
        else await ShowToolAsync(tool);
    }
    internal Func<Task>? TrackMotion;
    internal async Task ShowToolAsync(EditorTool tool,Action? prepare=null)
    {
        if (Busy || IsDisposed || tool == _requestedTool) return;
        if (!_paneExpanded) { SettleTool(tool); prepare?.Invoke(); return; }
        // The moving pane is a picture, so a tool chosen now joins that movement instead of starting its own.
        if (PaneMoves?.Invoke() == true && _expandPane is { } join) { await join(() => { SettleTool(tool); prepare?.Invoke(); }); if (!IsDisposed) ToolOpened(tool); return; }
        var request = ++_sectionRequest;
        _requestedTool = tool;
        _rail.Select(tool); _toolTitle.Text = EditorToolRail.Tools.First(entry => entry.Tool == tool).Title; _toolTitle.Update();
        if (MovesTracks(tool) && PaneMoves?.Invoke() != true)
        {
            _sectionMotion.Cancel(); _rail.SettleButtons();
            Timeline.ChangeTogether(_sectionContent, tool < _tool ? -1 : 1, () => { ApplyTool(tool); prepare?.Invoke(); _sectionContent.PerformLayout(); ToolOpened(tool); });
            if (TrackMotion?.Invoke() is { } moving) await moving; return;
        }
        foreach(var edge in _sectionEdges)edge.SetMotionActive(true);
        try
        {
            var version=_sectionMotion.Prepare(_sectionContent,backwards:tool<_tool,kind:NavigationMotion.ToolPage);
            if(!await _sectionMotion.WaitForExitAsync(version)||IsDisposed||request!=_sectionRequest)return;
            _preparingTool=true;
            try{ApplyTool(tool);prepare?.Invoke();_sectionContent.PerformLayout();}
            finally{_preparingTool=false;}
            await _sectionMotion.RevealAsync(_sectionContent,version);
            if(!IsDisposed&&request==_sectionRequest)ToolOpened(tool);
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
        SyncShareDock();
        if (changed && _sections[index].AutoScrollPosition.Y != 0)
            FloatingScrollSurface.UpdateScroll(_sections[index], () => _sections[index].AutoScrollPosition = Point.Empty);
        _toolTitle.Text = EditorToolRail.Tools.First(entry => entry.Tool == tool).Title;
        _rail.Select(tool);
        _sections[index].BringToFront(); _sectionEdges[index].RefreshEdge(); _sectionContent.PerformLayout();
        if (changed) _frameHidden = false;
        SyncOnVideo();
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
            var mute = new RoundedButton("Mute " + track.Name) { Name = "AudioTrackMute-" + track.Stream, Borderless = true }.WithIcon("\uE767", true);
            var sourceName = WaveformTimeline.ShortAudioName(track.Name); var tint = EditorTrackColors.Source(track.Name);
            mute.Dock = DockStyle.None; mute.Anchor = AnchorStyles.None; mute.AutoSize = false; mute.MinimumSize = Size.Empty; mute.Size = new(40, 40); mute.Margin = Padding.Empty;
            slider.AccentTint = mute.AccentTint = tint;
            slider.FaderIcon = (graphics, bounds, color) =>
            {
                if (sourceName == "Discord") AppIcons.Draw(graphics, "\uE95E", bounds, color);
                else AppIcons.Draw(graphics, sourceName == "Mic" ? "\uE1D6" : "\uE990", bounds, color);
            };
            mute.IconPainter = (graphics, bounds, color) => AppIcons.DrawVolume(graphics, bounds, color, slider.Value / 100d);
            var group = SliderRow(sourceName == "Mic" ? "Microphone" : sourceName, slider, mute, 72);
            group.Margin = new(3, 3, 3, 6); group.Width = Math.Max(1, _trackTools.MaximumSize.Width > 0 ? _trackTools.MaximumSize.Width : group.Width);
            _trackTools.Controls.Add(group);
            _trackControls.Add(track.Stream, (slider, mute));
            slider.ValueChanged += (_, _) =>
            {
                if (_syncingTracks) return;
                Timeline.SetTrackGain(track.Stream, slider.Value / 100.0);
            };
            mute.Click += (_, _) => Timeline.ToggleTrackMute(track.Stream);
            WindowTheme.Apply(group); slider.Font = _compactBodyFont;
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
                controls.Slider.Value = Math.Clamp((int)Math.Round(gain * 100), 0, controls.Slider.Maximum);
                // This runs for every step of a drag, so only a real change touches the button.
                var name = (gain == 0 ? "Unmute " : "Mute ") + _waveforms?.Tracks.FirstOrDefault(track => track.Stream == stream)?.Name;
                if (controls.Mute.Text != name) { controls.Mute.Text = controls.Mute.AccessibleName = name; controls.Mute.UpdateIcon(gain == 0 ? "\uE74F" : "\uE767"); }
                else controls.Mute.Invalidate();
            }
        }
        finally { _syncingTracks = false; }
    }
}
