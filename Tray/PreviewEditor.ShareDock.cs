namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private readonly GlassLayout _shareFooter=new(){Name="EditorShareFooter",Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new(4,10,4,2)};
    private readonly GlassPanel _shareAction=new(){Name="EditorShareAction",Dock=DockStyle.Fill,Margin=new Padding(4,8,4,2)};
    private readonly GlassPanel _resetArea=new(){Name="EditorResetArea",Dock=DockStyle.Fill,Margin=Padding.Empty};
    private readonly FlowLayoutPanel _shareDock=new GlassFlow{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,FlowDirection=FlowDirection.TopDown,WrapContents=false,Dock=DockStyle.Fill,Margin=Padding.Empty};
    private readonly GlassLabel _outputHint = new() { Name = "EditorOutputHint", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = WindowTheme.Secondary, AutoEllipsis = true };
    private readonly GlassLabel _videoDetails = new() { Name="EditorVideoDetailsValue", Dock=DockStyle.Fill, AutoEllipsis=true, TextAlign=ContentAlignment.MiddleLeft, AccessibleName="Video details" };
    private void BuildShareDock()
    {
        _voice.WithIcon("\uE72D");_voice.Height=40;
        if(_toolGroups.TryGetValue("Voice & mix protection",out var protection))
            _audioTools.Controls.Add(new EditorToolPair("AudioProtectionAndExport",protection,_voice));
        else _audioTools.Controls.Add(_voice);
        _actions.RowStyles[1].SizeType=SizeType.Absolute;_actions.RowStyles[1].Height=0;
        _actions.Dock=DockStyle.None;_actions.Margin=new Padding(0,2,0,10);
        if(_toolGroups.TryGetValue("File details",out var details)){details.FlatSection=true;details.Padding=new(12,6,12,12);details.Margin=new(0,8,0,8);details.AddControl(_actions);_exportTools.Controls.Add(details);}
        _shareDock.Visible=false;
        foreach(var button in new[]{_export,_voice}){button.Borderless=false;button.LinkStyle=false;button.MinimumSize=new(90,36);button.Margin=new(0,3,0,3);}
        _cancel.MinimumSize=Size.Empty;_cancel.Size=new(28,28);_cancel.Margin=Padding.Empty;
        _shareDock.Resize+=(_,_)=>SizeShareDock(Math.Max(180,_shareDock.ClientSize.Width));
        SizeShareDock(Math.Max(180,_sectionContent.ClientSize.Width-8));
    }
    private bool _sizingShareDock;
    private void SizeShareDock(int width)
    {
        if(_sizingShareDock)return;_sizingShareDock=true;
        try
        {
            var height=(int)Math.Round(52*DeviceDpi/96d);
            var actionWidth=Math.Min(width,Math.Max(1,(_toolGroups.GetValueOrDefault("File details")?.ClientSize.Width??width)-(_toolGroups.GetValueOrDefault("File details")?.Padding.Horizontal??0)-_actions.Margin.Horizontal));
            _actions.MinimumSize=new(0,height);_actions.MaximumSize=new(0,height);_actions.Size=new(actionWidth,height);
            if(_toolGroups.TryGetValue("File details",out var details))details.Width=width;
        }
        finally{_sizingShareDock=false;}
    }
    internal void ClearTransientFeedback()
    {
        _motionToolRequest++;_sectionMotion.Cancel();
        _soundDragOrigin=null;_soundLibrary.Capture=false;Timeline.Capture=false;Timeline.ClearMotionSelection();
        _preview.PickFocus=false;_preview.CancelCropDraw();Invalidate(true);
    }
    private async Task FocusTrackToolAsync(int index,int request)
    {
        var section=index is 3 or 4?ClipToolSection.Audio:ClipToolSection.Video;
        var title=index switch{0=>"Zoom",1=>"Slow motion & speed",2=>"Filters",4=>"Sound effects",_=>"Source levels"};
        if(!_paneExpanded&&_expandPane is{} expand)
        {
            await expand(()=>{SettleSection((int)section);OpenTool(title);});
            return;
        }
        if(SelectedSection!=(int)section)
            await ShowSectionAsync((int)section,()=>OpenTool(title));
        else if(!IsDisposed&&request==_motionToolRequest)
            await OpenVisibleToolAsync(title);
    }

    internal Control TimelineOptions()
    {
        var row=Row();row.Margin=Padding.Empty;
        RoundedButton zoom=new("Zoom"),speed=new("Speed"),filters=new("Filters"),audio=new("Audio",true),sounds=new("Sound effects");
        var buttons=new[]{zoom,speed,filters,audio,sounds};
        var names=new[]{"Zoom","Speed","Filters","Audio","SoundEffects"};
        var colours=new[]{EditorTrackColors.Effects,EditorTrackColors.Speed,Color.FromArgb(221,151,192),EditorTrackColors.Audio,EditorTrackColors.Sounds};
        for(var i=0;i<buttons.Length;i++)
        {
            var index=i;var button=buttons[i];button.AccentTint=colours[i];button.NavigationStyle=false;button.RaisedSurface=true;button.Outlined=true;button.WithIcon(button.Emphasized?"\uE890":"\uE891");
            button.AutoSize=false;button.MinimumSize=Size.Empty;button.Size=new(i==4?156:100,34);button.Name="Show"+names[i]+"Tracks";
            button.AccessibleDescription="Show or hide the "+names[i].ToLowerInvariant()+" track. Edits are kept.";button.Margin=new(0,2,4,0);row.Controls.Add(button);
            button.Click+=(_,_)=>{button.Emphasized=!button.Emphasized;button.WithIcon(button.Emphasized?"\uE890":"\uE891");Timeline.SetTrackVisibility(zoom.Emphasized,speed.Emphasized,filters.Emphasized,audio.Emphasized,sounds.Emphasized);};
        }
        Timeline.SetTrackVisibility(false,false,false,true);
        return row;
    }
}
