namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private static Color StudioPreset=>WindowTheme.AccentPressed;
    private static Color StudioExport=>WindowTheme.Accent;
    private static Color StudioResolution=>WindowTheme.AccentHover;
    private static Color StudioCompression=>WindowTheme.ToastLight;
    private static readonly Color StudioVideo=Color.FromArgb(139,193,224);
    private static readonly Color StudioAudio=Color.FromArgb(156,197,166);
    private static readonly Color StudioCaptions=Color.FromArgb(194,168,224);
    private readonly Font _studioValueFont=new(UiFonts.Family,12,FontStyle.Bold);
    private readonly ModernSlider _shareResolution=new(){Name="ShareResolutionSlider",Minimum=0,Maximum=3,Value=2,SmallChange=1,LargeChange=1,Width=260,AccessibleName="Output resolution",AccentTint=StudioResolution};
    private readonly SlidingValueLabel _shareResolutionValue=new(){Name="ShareResolutionValue",Text="1080p",Height=44,Width=140};
    private NavigationSidebar? _shareModeChoice,_shareFrameChoice;
    private readonly RoundedButton[] _shareModes=[new("Discord"),new("Original"),new("Custom")];
    private readonly RoundedButton[] _shareFrameButtons=[new("30 FPS"),new("60 FPS")];

    private EditorToolGroup StudioGroup(FlowLayoutPanel column,string title,string glyph,Color tint,IEnumerable<Control> controls,bool expanded=true)
    {
        var group=new EditorToolGroup(title,glyph,controls,expanded)
        { SectionTint=tint,Padding=new(14,8,14,10),Margin=new(0,0,0,20) };
        group.AnimateWith(open=>AnimateToolGroupAsync(column,group,open));
        return group;
    }
    private static GlassLayout StudioRow(Control left,Control right,int rightWidth=88,int height=32)
    {
        var row=new GlassLayout{ColumnCount=2,RowCount=1,Width=340,Height=height,Margin=new(0,3,0,6)};
        row.ColumnStyles.Add(new(SizeType.Percent,100));row.ColumnStyles.Add(new(SizeType.Absolute,rightWidth));
        row.RowStyles.Add(new(SizeType.Percent,100));
        left.Dock=right.Dock=DockStyle.Fill;left.Margin=new(0,0,12,0);right.Margin=Padding.Empty;
        if(right is NumericUpDown){right.Dock=DockStyle.None;right.Anchor=AnchorStyles.Left|AnchorStyles.Right;}
        row.Controls.Add(left,0,0);row.Controls.Add(right,1,0);return row;
    }
    private GlassLayout StudioMasterVolume()
    {
        var row=new GlassLayout{ColumnCount=3,RowCount=1,Height=42,Width=340,Margin=new(0,3,0,6)};
        row.ColumnStyles.Add(new(SizeType.Absolute,118));
        row.ColumnStyles.Add(new(SizeType.Percent,100));
        row.ColumnStyles.Add(new(SizeType.Absolute,64));
        row.RowStyles.Add(new(SizeType.Percent,100));
        var label=new GlassLayout{ColumnCount=2,RowCount=1,Dock=DockStyle.Fill,Margin=Padding.Empty};
        label.ColumnStyles.Add(new(SizeType.Absolute,24));label.ColumnStyles.Add(new(SizeType.Percent,100));
        label.RowStyles.Add(new(SizeType.Percent,100));
        label.Controls.Add(new ControlFace((graphics,bounds)=>AppIcons.Draw(graphics,"\uE767",bounds,EditorTrackColors.OnSurface(_masterVolume.AccentTint??StudioAudio))),0,0);
        var caption=StudioLabel("Volume");caption.Dock=DockStyle.Fill;caption.Margin=Padding.Empty;
        label.Controls.Add(caption,1,0);
        _masterVolume.Dock=DockStyle.Fill;
        _clipVolume.Dock=DockStyle.None;_clipVolume.Anchor=AnchorStyles.Left|AnchorStyles.Right;
        _masterVolume.Margin=new(6,7,10,7);
        row.Controls.Add(label,0,0);row.Controls.Add(_masterVolume,1,0);row.Controls.Add(_clipVolume,2,0);
        return row;
    }
    private static GlassLabel StudioLabel(string text)=>new(){Text=text,AutoSize=false,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
    private static NavigationSidebar StudioChoices(string name,RoundedButton[] buttons,Color tint,Action<int> choose)
    {
        var bar=new NavigationSidebar(horizontal:true){Name=name,Segmented=true,Width=340,Height=32,Margin=new(0,3,0,6)};
        for(var i=0;i<buttons.Length;i++)
        {
            var index=i;var button=buttons[i];button.NavigationStyle=true;button.AccentTint=tint;button.AutoSize=false;button.MinimumSize=Size.Empty;
            button.Click+=(_,_)=>choose(index);bar.Controls.Add(button);
        }
        bar.Select(buttons[0]);return bar;
    }
    private void SyncStudioShare()
    {
        if(_shareModeChoice is null||_shareFrameChoice is null)return;
        var native=NativeShare;
        _sourceCeiling.Text=$"Source maximum · {_preview.SourceSize.Height}p · {_preview.PreviewFrameRate:0.##} FPS";
        foreach(var name in new[]{"ToolGroupResolution","ToolGroupCompression"})
            if(_exportTools.Controls.Find(name,true).FirstOrDefault() is {} group)group.Enabled=!Busy&&!native;
        if(!_deferShareModeSelection)_shareModeChoice.Select(_shareModes[ShareMode]);
        _shareResolution.Value=Math.Clamp(_presetQuality.SelectedIndex,0,MaximumShareQuality);
        _shareResolutionValue.Text=native?"Native":_shareQualityButtons[_shareResolution.Value].Text;
        _shareResolution.AccessibleDescription=$"{_shareResolutionValue.Text}. Source maximum {_preview.SourceSize.Height}p. Higher resolutions are unavailable.";
        _shareResolution.Enabled=!Busy&&!native;
        _shareResolutionValue.Enabled=!native;
        _shareFrameChoice.Enabled=!Busy&&!native;
        _shareModeChoice.Enabled=!Busy;
        var source=_preview.PreviewFrameRate;
        _shareFrameButtons[1].Enabled=source>30.1;
        var selected=_shareFrameRate<=30||source<=30.1?0:1;
        _shareFrameChoice.Select(_shareFrameButtons[selected]);
        _shareFrameButtons[0].Text=source>0&&source<29.9?$"{source:0.##} FPS":"30 FPS";
        for(var i=0;i<3;i++)_shareModes[i].Emphasized=i==ShareMode;
        for(var i=0;i<2;i++)_shareFrameButtons[i].Emphasized=i==selected;
    }
}
