using InstantReplay.Poc.Diagnostics;

namespace InstantReplay.Tray;

internal enum ClipToolSection { Export, Video, Audio, Captions }

internal sealed partial class PreviewEditor
{
    private readonly FlowLayoutPanel _audioTools = Column(), _exportTools = Column(), _trackTools = Column(), _captionTools = Column();
    private readonly GlassPanel _sectionContent = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly SmoothPanel[] _sections = Enumerable.Range(0, 4).Select(index => new SmoothPanel
        { Name = "EditorSection" + index, Dock = DockStyle.Fill, Margin = Padding.Empty, Visible = false }).ToArray();
    private readonly RoundedButton[] _sectionTabs = [new("Export"), new("Video"), new("Audio"), new("Captions")];
    private readonly NavigationSidebar _sectionNavigation = new(horizontal: true)
        { Name = "EditorToolTabs", Dock = DockStyle.Fill, Margin = new Padding(0,14,0,8), UnderlineSelection = true, HeaderButtons = true, AccessibleName = "Editing tool sections" };
    private readonly Font _sectionFont=new(UiFonts.Family,9.5f,FontStyle.Bold);
    private readonly Font _sectionCompactFont=new(UiFonts.Family,8.5f,FontStyle.Bold);
    private EditorScrollFade[] _sectionEdges=[];
    private readonly UiTransition _sectionMotion = new();
    private readonly Dictionary<int, (TrackBar Slider, Label Level, RoundedButton Mute)> _trackControls = [];
    private int _section, _requestedSection, _sectionRequest;
    private bool _syncingTracks;
    internal int SelectedSection => _section;
    internal Task SectionTransition => _sectionMotion.Completion;

    private void ApplyHeaderTypography()
    {
        if(!_paneExpanded)return;
        var font=_sectionNavigation.Width<380*DeviceDpi/96?_sectionCompactFont:_sectionFont;
        foreach(var tab in _sectionTabs)tab.Font=font;
    }

    private void BuildSections(TableLayoutPanel layout)
    {
        for (var i = 0; i < _sectionTabs.Length; i++)
        {
            var index = i; var tab = _sectionTabs[i];
            tab.AccentTint=new[]{StudioExport,StudioVideo,StudioAudio,StudioCaptions}[i];
            tab.Name = "EditorTab" + tab.Text;tab.Font=_sectionFont; tab.NavigationStyle = true; tab.AutoSize = false; tab.MinimumSize = Size.Empty;
            tab.Click += async (_, _) => {if(!_paneExpanded&&_expandPane is{} expand){SettleSection(index);await expand(null);}else await ShowSectionAsync(index);}; if (i != (int)ClipToolSection.Export) _sectionNavigation.Controls.Add(tab); else tab.Visible = false;
        }
        _sectionNavigation.Resize+=(_,_)=>ApplyHeaderTypography();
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
                var width = ToolColumnWidth(viewport);
                SizeToolColumn(column,width);
            };
        }
        _sectionContent.Controls.AddRange(_sections);
        _sectionEdges=_sections.Select((viewport,index)=>new EditorScrollFade(viewport,columns[index]){Name="EditorBottomFade"+index}).ToArray();
        _sectionContent.Controls.AddRange(_sectionEdges);

        layout.Controls.Add(_inspectorHeader, 0, 0);
        layout.Controls.Add(_sectionNavigation, 0, 1); layout.Controls.Add(_sectionContent, 0, 2);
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
        layout.Controls.Add(_shareFooter,0,6);
        Controls.Add(_sectionMotion); _sectionMotion.BringToFront(); SettleSection((int)ClipToolSection.Video);
        VisibleChanged += (_, _) => { if (!Visible) SettleSection(); };
    }

    internal async Task ShowSectionAsync(int index,Action? prepare=null)
    {
        if (index is < 0 or > 3 || Busy || IsDisposed || index == _requestedSection) return;
        var request = ++_sectionRequest;
        _requestedSection = index;
        foreach(var edge in _sectionEdges)edge.SetMotionActive(true);
        try
        {
            var version=_sectionMotion.Prepare(_sectionContent,backwards:index<_section,kind:NavigationMotion.ToolPage);
            if(!await _sectionMotion.WaitForExitAsync(version)||IsDisposed||request!=_sectionRequest)return;
            ApplySection(index,selectNavigation:false);
            prepare?.Invoke();_sectionContent.PerformLayout();
            await _sectionMotion.RevealAsync(_sectionContent,version,motionStarted:()=>_sectionNavigation.Select(_sectionTabs[index]));
        }
        finally
        {
            if(!IsDisposed)foreach(var edge in _sectionEdges)edge.SetMotionActive(false);
        }
    }

    internal void SettleSection(int? index = null)
    {
        if (index is null && !_sectionMotion.CoversNativeVideo && _section == _requestedSection && !_sectionNavigation.Moving) return;
        _sectionRequest++;
        if (index is { } requested) _requestedSection = requested;
        _sectionMotion.Cancel(); ApplySection(_requestedSection);_sectionNavigation.SettleLayout(force:true);
    }
    private void ApplySection(int index,bool selectNavigation=true)
    {
        if(index!=(int)ClipToolSection.Video)_preview.CancelCropDraw();
        if (index != (int)ClipToolSection.Video && _drawCrop.Checked)
        {
            var syncing = _syncing; _syncing = true;
            try { _drawCrop.Checked = false; }
            finally { _syncing = syncing; }
        }
        if(index!=(int)ClipToolSection.Video)_preview.PickFocus=false;
        _section = index;
        SizeToolColumn(new[] { _exportTools,_tools,_audioTools,_captionTools }[index], ToolColumnWidth(_sectionContent));
        for (var i = 0; i < 4; i++)
        {
            _sections[i].Visible = i == index; _sectionTabs[i].Emphasized = _paneExpanded&&i == index;
            _sectionTabs[i].AccessibleDescription = i == index ? "Selected editor section" : "Show " + _sectionTabs[i].Text.ToLowerInvariant() + " tools";
        }
        _sections[index].BringToFront(); _sectionEdges[index].RefreshEdge(); if(selectNavigation)_sectionNavigation.Select(_sectionTabs[index]); _sectionContent.PerformLayout();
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
