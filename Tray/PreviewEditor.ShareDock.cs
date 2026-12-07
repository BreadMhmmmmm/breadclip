namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private readonly GlassPanel _shareAction=new(){Name="EditorShareAction",Dock=DockStyle.Fill,Margin=new Padding(4,8,4,2)};
    private readonly GlassPanel _resetArea=new(){Name="EditorResetArea",Dock=DockStyle.Fill,Margin=Padding.Empty};
    // The one button that finishes the job stays in view under the scrolling settings.
    private readonly GlassPanel _shareDock=new(){Name="EditorShareFooter",Dock=DockStyle.Bottom,Height=58,Padding=new(3,6,23,0),Margin=Padding.Empty,Visible=false};
    private bool _savingCopy;
    private readonly GlassLabel _outputHint = new() { Name = "EditorOutputHint", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = WindowTheme.Secondary, AutoEllipsis = true };
    private readonly GlassLabel _videoDetails = new() { Name="EditorVideoDetailsValue", AutoSize=false, Width=340, Height=40, Margin=new(3,3,3,3), AutoEllipsis=true, TextAlign=ContentAlignment.MiddleLeft, AccessibleName="Video details" };
    private void BuildShareDock()
    {
        _voice.WithIcon("\uE72D");_voice.Dock=DockStyle.None;Wide(_voice);_voice.Margin=new(3,3,3,6);_export.PaneAction=_export.Emphasized=true;
        if(_toolGroups.TryGetValue("Voice & mix protection",out var protection))
            protection.AddControl(_voice);
        else _audioTools.Controls.Add(_voice);
        _actions.RowStyles[1].SizeType=SizeType.Absolute;_actions.RowStyles[1].Height=0;
        _actions.Margin=Padding.Empty;_actions.MinimumSize=_actions.MaximumSize=Size.Empty;_actions.Dock=_shareAction.Dock=DockStyle.Fill;_shareAction.Margin=Padding.Empty;_shareAction.Padding=new(0,3,0,3);
        _shareDock.Controls.Add(_actions);_shareDock.Controls.Add(_shareAction);
        ShareAction.PaneAction=ShareAction.Emphasized=true;ShareAction.RaisedSurface=ShareAction.AnimatedBorder=ShareAction.HoverShimmer=false;
        if(_toolGroups.TryGetValue("File details",out var details)){details.FlatSection=true;details.Padding=new(0,6,0,12);details.Margin=new(0,10,0,2);details.AddControl(_videoDetails,first:true);_exportTools.Controls.Add(details);}
        foreach(var button in new[]{_export}){button.Borderless=false;button.LinkStyle=false;button.MinimumSize=new(90,36);button.Margin=new(0,3,0,3);}
        _cancel.MinimumSize=Size.Empty;_cancel.Size=new(28,28);_cancel.Margin=Padding.Empty;
        SyncShareDock();
    }
    private void SyncShareDock()
    {
        if(_shareButton is not RoundedButton share||_shareDock.Controls.Count==0)return;
        // Saving can also start from the header, and must always be possible to cancel.
        var show=_tool==EditorTool.Export||_savingCopy;var save=NativeShare||_savingCopy;
        _actions.Visible=save;_shareAction.Visible=!save;if(_shareDock.Visible!=show)_shareDock.Visible=show;
        var discord=SharesToDiscord;var title=discord?"Share to Discord":"Compress clip";
        if(share.Text!=title)share.Text=title;
        share.AccentTint=discord?DiscordBrand.Blurple:EditorToolRail.Tint(EditorTool.Export);
        share.IconPainter=discord?(graphics,bounds,_)=>DiscordBrand.DrawTrackIcon(graphics,bounds):null;share.Invalidate();
    }
    internal void ClearTransientFeedback()
    {
        _motionToolRequest++;_sectionMotion.Cancel();
        CancelSoundCarry();Timeline.Capture=false;Timeline.ClearMotionSelection();
        _preview.PickFocus=false;_preview.CancelCropDraw();Invalidate(true);
    }
    private async Task FocusTrackToolAsync(int index,int request)
    {
        var title=index switch{0=>"Zoom",1=>"Slow motion & speed",2=>"Filters",4=>"Sound effects",5=>"Text",6=>"Blur",_=>"Source levels"};
        var tool=ToolFor(title);
        if(!_paneExpanded&&_expandPane is{} expand){await expand(()=>{SettleTool(tool);OpenTool(title);});return;}
        if(IsDisposed||request!=_motionToolRequest)return;
        if(tool==_requestedTool){OpenTool(title);return;}
        await ShowToolAsync(tool,()=>OpenTool(title));
    }
}
