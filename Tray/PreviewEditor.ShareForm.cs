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
    private readonly Label _shareFitHint=Copy("Quality adjusts to your limit.");
    private readonly ShareOutputSummary _shareOutput=new(){Width=312,Height=100,Margin=new(3,12,3,10)};
    private bool _shareFormReady,_deferShareModeSelection;
    private readonly Label _nativeQuality=Copy("Original resolution and frame rate");
    private readonly Label _sourceCeiling=Copy("Source maximum");
    private GlassLayout _shareLimitRow=null!; // Set by BuildShareForm.
    private static GlassLabel ExportLabel(string text)=>new(){Text=text,AutoSize=false,Width=340,Height=22,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
    internal bool SharesToDiscord=>ShareMode==0;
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
        _shareModes[0].WithIcon("\uE95E");_shareModes[1].WithIcon("\uE7F4");_shareModes[2].WithIcon("\uE9E9");
        _shareModeChoice=StudioChoices("SharePresetMode",_shareModes,StudioPreset,index=>
        { if(!Busy)_ = ChangeShareModeAsync(index); });
        _shareModes[0].IconPainter=(graphics,bounds,_)=>DiscordBrand.DrawTrackIcon(graphics,bounds);
        _shareModeChoice.Height=54;
        _exportTools.Controls.Add(GuidedGroup("Preset","\uE8B7",[_shareOutput,_shareModeChoice]));
        for(var i=0;i<_shareQualityButtons.Length;i++)
        {
            var index=i;var button=_shareQualityButtons[i];button.Name="ShareQuality"+i;button.NavigationStyle=true;button.AutoSize=false;button.MinimumSize=Size.Empty;
            button.Click+=(_,_)=>_presetQuality.SelectedIndex=index;_shareQualityChoice.Controls.Add(button);
        }
        _shareQualityChoice.Height=44;
        // The value model behind the choices; the choices are what is shown.
        _shareResolution.ValueChanged+=(_,_)=>{if(_presetQuality.SelectedIndex!=_shareResolution.Value)_presetQuality.SelectedIndex=_shareResolution.Value;};
        _exportTools.Controls.Add(GuidedGroup("Resolution","\uE7F4",[ExportLabel("Resolution"),_shareQualityChoice,_sourceCeiling]));
        _sourceCeiling.ForeColor=_nativeQuality.ForeColor=WindowTheme.Secondary;
        _shareFrameChoice=StudioChoices("ShareFrameRate",_shareFrameButtons,StudioCompression,index=>{_shareFrameRate=index==0?30:60;RefreshShareSummary();});
        _shareFrameChoice.Height=44;
        // Choosing Discord or Custom decides this; the switch itself is not shown.
        _presetDiscord.Name="FitUploadLimit";_presetDiscord.Visible=false;
        _presetLimit.Name="ShareCompressionLimit";_presetLimit.AccessibleName="Largest file in megabytes";
        _shareLimitRow=StudioRow(StudioLabel("Largest file, in MB"),_presetLimit,112,40);
        _exportTools.Controls.Add(GuidedGroup("Compression","\uE9E9",[ExportLabel("Frame rate"),_shareFrameChoice,_shareLimitRow]));
        // Each name belongs to the choice under it.
        foreach(var group in _exportTools.Controls.OfType<EditorToolGroup>())foreach(var label in group.BodyControls.OfType<GlassLabel>().Where(label=>label.Height==22&&!label.AutoSize))label.Margin=new(3,14,3,3);
        _exportTools.Controls.Add(_nativeQuality);_nativeQuality.Text="Keeps the clip's own resolution and frame rate.";
        _exportTools.Controls.Add(_presetDiscord);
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
            button.Enabled=available;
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
        _nativeQuality.Visible=options.Native;_shareLimitRow.Visible=!options.Native&&!options.Discord;SyncShareDock();
        _presetDiscord.Enabled=_shareQualityChoice.Enabled=!Busy&&!options.Native;
        _presetLimit.Enabled=!Busy&&!options.Discord&&!options.Native;
        var sourceFps=_preview.PreviewFrameRate;
        var fps=options.Native?sourceFps:Math.Min(sourceFps>0?sourceFps:options.FrameRate,options.FrameRate);
        var height=options.Native?_preview.SourceSize.Height:Math.Min(_preview.SourceSize.Height,((CompressionQuality)options.Quality).Profile().Height);
        _shareOutput.SetProfile(_preview.LoadedPath is null?"Open a clip to see its size":$"{height}p · {fps:0.##} FPS · {CurrentEdit.OutputSeconds:0.#} s",options.Native?"Full quality":$"of {(options.Discord?20:options.LimitMb):0.#} MB",options.Discord?DiscordBrand.Blurple:EditorToolRail.Tint(EditorTool.Export),!options.Native);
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
            var tracks=SourceAudioTracks.Count>1?Mp4Transcoder.SharedTracks(target,TimeSpan.FromSeconds(seconds),SourceAudioTracks.Count):0;
            var bitrate=Mp4Transcoder.VideoBitrate(target,TimeSpan.FromSeconds(seconds),SourceAudioTracks.Count>0,quality,tracks,maximumFrameRate:options.FrameRate);
            var estimate=Math.Min(target,(long)Math.Ceiling((bitrate+(SourceAudioTracks.Count>0?Mp4Transcoder.AudioBits(tracks):0))*seconds/8+64_000));
            _shareOutput.SetSizeEstimate(estimate,maximum);
        }
        catch(Exception error) when(error is ArgumentException or InvalidDataException or OverflowException)
        {_shareOutput.SetSizeEstimate(null,0);}
    }
}
