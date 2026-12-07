using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    internal GlassLabel CompactVideoDetails { get; } = new()
    {
        Name = "EditorHeaderVideoDetails", AutoSize = true, Anchor = AnchorStyles.Left,
        Margin = new Padding(4, 6, 0, 0), Visible = false
    };
    private long? _detailSourceBytes;
    private string? _detailSourcePath;

    private void RefreshCompactVideoDetails()
    {
        var size = _preview.SourceSize;
        if (_preview.LoadedPath is not { } path || _preview.Duration <= TimeSpan.Zero || size.Height <= 0)
        {
            CompactVideoDetails.Text = "";
            _detailSourcePath = null;
            return;
        }
        if (!string.Equals(path, _detailSourcePath, StringComparison.OrdinalIgnoreCase))
        {
            _detailSourcePath = path;
            try { _detailSourceBytes = new FileInfo(path).Length; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { _detailSourceBytes = null; }
        }
        var seconds = Math.Max(0, (double)(_end.Value - _start.Value));
        var trimmed = Math.Abs(seconds - _preview.Duration.TotalSeconds) > .005;
        var profile = $"{size.Height}p · {_preview.PreviewFrameRate:0.##} FPS";
        if (_detailSourceBytes is { } bytes)
        {
            var mb = bytes * Math.Min(1, seconds / _preview.Duration.TotalSeconds) / 1_000_000d;
            profile += $" · {(trimmed ? "≈ " : "")}{mb:0.0} MB";
        }
        if (CompactVideoDetails.Text != profile) CompactVideoDetails.Text = profile;
    }

    private readonly Font _shareTitleFont=new(UiFonts.Family,10,FontStyle.Bold);
    private readonly NavigationSidebar _shareQualityChoice=new(horizontal:true){Name="ShareQualityChoice",Segmented=true,Height=51,Width=312,Margin=new(3,2,3,8)};
    private readonly RoundedButton[] _shareQualityButtons=[new("480p"),new("720p"),new("1080p"),new("1440p"),new("2160p")];
    private readonly GlassLayout _shareFitRow=new(){ColumnCount=2,RowCount=1,Height=32,Width=312,Margin=new(3,8,3,0)};
    private readonly Label _shareFitHint=Copy("Quality adjusts to your limit.");
    private readonly ShareOutputSummary _shareOutput=new(){Width=312,Height=100,Margin=new(3,12,3,10)};
    private bool _shareFormReady,_deferShareModeSelection;
    private readonly Label _nativeQuality=Copy("Original resolution and frame rate");
    private readonly Label _sourceCeiling=Copy("Source maximum");
    private bool NativeShare=>(_sharingPreset.SelectedItem as SharingPreset)?.Native==true;
    private int _shareFrameRate=60;
    internal SharingPreset ShareOptions => (_sharingPreset.SelectedItem as SharingPreset??_context.Creator.ActivePreset) with
        {Quality=Math.Clamp(_presetQuality.SelectedIndex,0,4),Discord=!NativeShare&&_presetDiscord.Checked,LimitMb=_presetLimit.Value,FrameRate=_shareFrameRate};
    internal void UpdateShareOptions(SharingPreset options)
    {
        options.Validate();
        _sharingPreset.SelectedItem=_sharingPreset.Items.OfType<SharingPreset>().FirstOrDefault(p=>p.Name==options.Name&&p.Native==options.Native)??CreatorSettings.BuiltIns.First(p=>p.Native==options.Native);
        _presetQuality.SelectedIndex=options.Quality;_presetLimit.Value=options.LimitMb;_presetDiscord.Checked=options.Discord;_shareFrameRate=options.FrameRate;
        RefreshShareSummary();
    }

    private void BuildShareForm()
    {
        _sharingPreset.FormattingEnabled=true;
        _sharingPreset.Format+=(_,args)=>{if(args.ListItem is SharingPreset p)args.Value=p.DisplayName;};
        _shareModes[0].WithIcon("\uE95E");_shareModes[1].WithIcon("\uE7F4");_shareModes[2].WithIcon("\uE713");
        foreach(var mode in _shareModes)mode.StackedIcon=true;
        _shareModeChoice=StudioChoices("SharePresetMode",_shareModes,StudioPreset,index=>
        { if(!Busy)_ = ChangeShareModeAsync(index); });
        _shareModes[1].AccentTint=WindowTheme.Accent;_shareModes[0].AccentTint=DiscordBrand.Blurple;_shareModes[2].AccentTint=Color.FromArgb(84,181,181);
        _shareModes[0].IconPainter=(graphics,bounds,_)=>DiscordBrand.DrawTrackIcon(graphics,bounds);
        var presetHost=new GlassLayout{Name="SharePresetChoices",ColumnCount=1,RowCount=1,Width=340,Height=58,Margin=new Padding(0,4,0,6)};
        presetHost.ColumnStyles.Add(new(SizeType.Percent,100));presetHost.RowStyles.Add(new(SizeType.Percent,100));
        _shareModeChoice.Size=new(340,54);_shareModeChoice.MaximumSize=new(340,54);
        _shareModeChoice.Anchor=AnchorStyles.None;_shareModeChoice.Margin=Padding.Empty;
        presetHost.Controls.Add(_shareModeChoice,0,0);
        _exportTools.Controls.Add(StudioGroup(_exportTools,"Preset","\uE8B7",StudioPreset,[presetHost]));
        for(var i=0;i<_shareQualityButtons.Length;i++)
        {
            var index=i;var button=_shareQualityButtons[i];button.AccentTint=StudioResolution;button.Name="ShareQuality"+i;button.StackedIcon=true;button.NavigationStyle=true;button.AutoSize=false;button.MinimumSize=Size.Empty;
            button.Click+=(_,_)=>_presetQuality.SelectedIndex=index;_shareQualityChoice.Controls.Add(button);
        }
        _shareQualityChoice.Height=62;
        _shareResolutionValue.Font=_studioValueFont;
        _shareResolution.ValueChanged+=(_,_)=>{if(_presetQuality.SelectedIndex!=_shareResolution.Value)_presetQuality.SelectedIndex=_shareResolution.Value;};
        var resolutionRow=new GlassLayout{ColumnCount=1,RowCount=2,Height=96,Width=340,Margin=new(0,4,0,10)};
        resolutionRow.ColumnStyles.Add(new(SizeType.Percent,100));
        resolutionRow.RowStyles.Add(new(SizeType.Absolute,28));resolutionRow.RowStyles.Add(new(SizeType.Percent,100));
        _shareResolution.Dock=_shareQualityChoice.Dock=DockStyle.Fill;
        resolutionRow.Controls.Add(_shareResolution,0,0);resolutionRow.Controls.Add(_shareQualityChoice,0,1);
        var resolution=StudioGroup(_exportTools,"Resolution","\uE7F4",StudioResolution,[resolutionRow,_nativeQuality,_sourceCeiling]);
        resolution.SetHeaderValue(_shareResolutionValue);
        _exportTools.Controls.Add(resolution);
        _shareFrameChoice=StudioChoices("ShareFrameRate",_shareFrameButtons,StudioCompression,index=>{_shareFrameRate=index==0?30:60;RefreshShareSummary();});
        var rateLabel=Copy("Frame rate");
        _shareFitRow.ColumnStyles.Add(new(SizeType.Percent,100));_shareFitRow.ColumnStyles.Add(new(SizeType.Absolute,48));
        _shareFitRow.Controls.Add(StudioLabel("Fit size limit"),0,0);
        _presetDiscord.AccentTint=StudioCompression;_presetDiscord.ToggleStyle=true;_presetDiscord.AutoSize=false;_presetDiscord.Text="";_presetDiscord.Name="FitUploadLimit";_presetDiscord.AccessibleName="Fit the Discord upload limit";_presetDiscord.Dock=DockStyle.Fill;_presetDiscord.Margin=Padding.Empty;
        _shareFitRow.Controls.Add(_presetDiscord,1,0);
        _presetLimit.Name="ShareCompressionLimit";
        var limit=StudioRow(StudioLabel("Size · MB"),_presetLimit);
        var rate=new GlassLayout{ColumnCount=1,RowCount=2,Width=340,Height=72,Margin=Padding.Empty};
        var limits=new GlassLayout{ColumnCount=1,RowCount=2,Width=340,Height=72,Margin=Padding.Empty};
        foreach(var stack in new[]{rate,limits})
        {
            stack.ColumnStyles.Add(new(SizeType.Percent,100));
            stack.RowStyles.Add(new(SizeType.Absolute,32));stack.RowStyles.Add(new(SizeType.Percent,100));
        }
        rateLabel.Dock=_shareFrameChoice.Dock=limit.Dock=_shareFitRow.Dock=DockStyle.Fill;
        rateLabel.Margin=_shareFrameChoice.Margin=limit.Margin=_shareFitRow.Margin=Padding.Empty;
        rate.Controls.Add(rateLabel,0,0);rate.Controls.Add(_shareFrameChoice,0,1);
        limits.Controls.Add(limit,0,0);limits.Controls.Add(_shareFitRow,0,1);
        var compression=StudioGroup(_exportTools,"Compression","\uE9E9",StudioCompression,[new EditorToolPair("CompressionRateAndLimit",rate,limits)]);
        _exportTools.Controls.Add(compression);
        _shareFitHint.Visible=false;
        _presetQuality.Visible=false;_sharingPreset.Visible=false;
        _exportTools.Controls.Add(_presetQuality);_exportTools.Controls.Add(_sharingPreset);
        _presetQuality.SelectedIndexChanged+=(_,_)=>{SyncShareQuality();RefreshShareSummary();};
        _presetDiscord.CheckedChanged+=(_,_)=>
        {
            _presetLimit.Enabled=!_presetDiscord.Checked;
            RefreshShareSummary();
        };
        _presetLimit.ValueChanged+=(_,_)=>RefreshShareSummary();
        _preview.MediaLoaded+=()=>{RefreshShareAvailability(Math.Clamp(_presetQuality.SelectedIndex,0,MaximumShareQuality));RefreshShareSummary();};_preview.MediaReleased+=RefreshShareSummary;
        BusyChanged+=()=>RefreshShareSummary();
        _shareFormReady=true;SyncShareQuality();RefreshShareSummary();
    }
    internal double? DisclosureHeight=>_toolGroups.TryGetValue("File details",out var card)&&_sectionMotion.ToolBounds?.GetValueOrDefault(card.Name) is {} bounds
        ?Math.Max(0,bounds.Height-card.HeaderExtent-card.Padding.Bottom):null;
    private int ShareMode=>NativeShare?1:_presetDiscord.Checked?0:2;
    private Task ChangeShareModeAsync(int mode)
    {
        if(mode==1&&mode==ShareMode)return Task.CompletedTask;
        return AnimateToolLayoutAsync(_exportTools,()=>
        {
            _deferShareModeSelection=true;
            try
            {
                var preset=CreatorSettings.BuiltIns.First(p=>p.Name==(mode==1?"Native":mode==2?"Higher detail":"Discord free"));
                UpdateShareOptions(preset with{Quality=mode==2?MaximumShareQuality:2,LimitMb=mode==2?500:preset.LimitMb,FrameRate=mode==2?(int)Math.Clamp(Math.Ceiling(_preview.PreviewFrameRate),1,60):60});
            }
            finally{_deferShareModeSelection=false;}
        },()=>_shareModeChoice!.Select(_shareModes[mode]));
    }
    private int MaximumShareQuality=>_preview.SourceSize.Height==0?4:_preview.SourceSize.Height>=2160?4:_preview.SourceSize.Height>=1440?3:_preview.SourceSize.Height>=1080?2:_preview.SourceSize.Height>=720?1:0;
    private void SyncShareQuality()
    {
        var index=Math.Clamp(_presetQuality.SelectedIndex,0,4);
        if(index>MaximumShareQuality){_presetQuality.SelectedIndex=MaximumShareQuality;return;}
        RefreshShareAvailability(index);
    }
    // A loaded clip changes what can be chosen, not the saved preset.
    private void RefreshShareAvailability(int index)
    {
        for(var i=0;i<_shareQualityButtons.Length;i++)
        {
            var available=i<=MaximumShareQuality;var button=_shareQualityButtons[i];
            button.Enabled=available;button.WithIcon(available?"\uE7F4":"\uE72E");button.AutoSize=false;button.MinimumSize=Size.Empty;
            button.AccessibleDescription=available?"Choose output resolution":$"Unavailable. Source maximum {_preview.SourceSize.Height}p.";
        }
        _shareResolution.Maximum=4;_shareResolution.SelectableMaximum=MaximumShareQuality;
        for(var i=0;i<_shareQualityButtons.Length;i++){_shareQualityButtons[i].Emphasized=i==index;if(i<=MaximumShareQuality)_shareQualityButtons[i].AccessibleDescription=i==index?"Selected sharing quality":"Choose sharing quality";}
        _shareQualityChoice.Select(_shareQualityButtons[index]);
        if(_shareResolution.Value!=index)_shareResolution.Value=index;
    }
    private void RefreshShareSummary()
    {
        // Numeric limits and trim values change together during reset/history
        // restoration. Their ValueChanged events must not read a partial edit.
        if(IsDisposed||Disposing||_syncing||!_shareFormReady)return;
        RefreshCompactVideoDetails();
        var options=ShareOptions;
        SyncStudioShare();
        _outputHint.Text = _preview.LoadedPath is null ? "Open a clip to share" :
            $"MP4 · {(options.Native ? "Native" : "up to " + ((CompressionQuality)options.Quality).Profile().Height + "p")} · {CurrentEdit.OutputSeconds:0.#} s";
        _sharingPreset.Enabled=!Busy;
        _shareQualityChoice.Visible=!options.Native;_nativeQuality.Visible=options.Native;_shareFitRow.Visible=!options.Native;
        _presetDiscord.Enabled=_shareQualityChoice.Enabled=!Busy&&!options.Native;
        _presetLimit.Enabled=!Busy&&!options.Discord&&!options.Native;
        var sourceFps=_preview.PreviewFrameRate;
        var fps=options.Native?sourceFps:Math.Min(sourceFps>0?sourceFps:options.FrameRate,options.FrameRate);
        var height=options.Native?_preview.SourceSize.Height:Math.Min(_preview.SourceSize.Height,((CompressionQuality)options.Quality).Profile().Height);
        _shareOutput.SetProfile($"{height}p · {fps:0.##} FPS");
        _videoDetails.Text=_preview.LoadedPath is null?"Open a clip":$"{_preview.SourceSize.Width} × {_preview.SourceSize.Height}\n{sourceFps:0.##} FPS · {_preview.Duration.TotalSeconds:0.#} s";
        if(options.Native)
        {
            if(_preview.LoadedPath is {} nativePath&&_preview.Duration>TimeSpan.Zero)
            {
                var bytes=new FileInfo(nativePath).Length;
                var estimate=HasChanges?(long)Math.Ceiling(bytes*CurrentEdit.OutputSeconds/_preview.Duration.TotalSeconds):bytes;
                _shareOutput.SetSizeEstimate(estimate,Math.Max(bytes,estimate),HasChanges);
            }
            else _shareOutput.SetSizeEstimate(null,0);
            return;
        }
        if(_preview.LoadedPath is not {} path||_preview.Duration<=TimeSpan.Zero){_shareOutput.SetSizeEstimate(null,0);return;}
        try
        {
            var edit=CurrentEdit;var seconds=edit.OutputSeconds;var quality=(CompressionQuality)options.Quality;
            var maximum=options.Discord?ShareUploadLimit.DiscordFreeBytes:checked((long)(options.LimitMb*1_000_000));var target=ShareUploadLimit.TargetBytes(maximum);
            var bitrate=Mp4Transcoder.VideoBitrate(target,TimeSpan.FromSeconds(seconds),SourceAudioTracks.Count>0,quality,maximumFrameRate:options.FrameRate);
            var estimate=Math.Min(target,(long)Math.Ceiling((bitrate+(SourceAudioTracks.Count>0?96_000:0))*seconds/8+64_000));
            _shareOutput.SetSizeEstimate(estimate,maximum);
        }
        catch(Exception error) when(error is ArgumentException or InvalidDataException or OverflowException)
        {_shareOutput.SetSizeEstimate(null,0);}
    }
}
