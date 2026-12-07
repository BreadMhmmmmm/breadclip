using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private readonly Font _compactBodyFont=new(UiFonts.Family,10f);
    private readonly Font _compactBoldFont=new(UiFonts.Family,10f,FontStyle.Bold);
    internal void UseCompactPane()
    {
        void ResizeText(Control control)
        {
            control.Font=control.Font.Bold?_compactBoldFont:_compactBodyFont;
            // A large time keeps its own size.
            foreach(Control child in control.Controls)if(control is not ClipTimeInput{Large:true})ResizeText(child);
        }
        ResizeText(this);
        _toolTitle.Font=_toolTitleFont;
        if(_shareButton is {} share)share.Font=_sectionFont;
        _inspectorLayout.RowStyles[0].Height=56;
        _inspectorLayout.RowStyles[1].Height=_inspectorLayout.RowStyles[5].Height=_inspectorLayout.RowStyles[6].Height=0;
        _shareResolutionValue.Font=_studioValueFont;
        ApplyStudioPalette();
    }
    internal RoundedButton ShareAction=>(RoundedButton)_shareButton!;
    internal const int ExpandedWidth = 672, CollapsedWidth = EditorToolRail.RailWidth, MinimumWidth = 336;
    // The pane is full width on normal windows and gives way to the video on small ones.
    internal static int PaneWidth(double workspace) => (int)Math.Clamp(workspace * .42, MinimumWidth, ExpandedWidth);
    private TableLayoutPanel _inspectorLayout = null!; // Set by Build.
    private readonly GlassLayout _inspectorHeader = new() { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty, AccessibleName = "Editing tools", AccessibleRole = AccessibleRole.Grouping };
    private readonly Font _toolTitleFont=new(UiFonts.Family,17f,FontStyle.Bold);
    private readonly GlassLabel _toolTitle=new(){Name="EditorToolTitle",Dock=DockStyle.Fill,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,Margin=new(3,0,0,0)};
    private readonly EditorToolRail _rail=new();
    internal EditorToolRail Rail=>_rail;
    private Button? _paneToggle;
    private Button? _shareButton;
    private Func<Action?,Task>? _expandPane;
    private bool _paneExpanded=true, _paneRight;

    private readonly GlassFlow _editorHistory = new() { Name = "EditorHistory", AccessibleName = "Edit history", Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
    private readonly RoundedButton _moveTools = new("Move tools left") { Name = "MoveEditorTools", AutoSize = false, MinimumSize = Size.Empty };
    internal void ConfigurePaneToggle(Button toggle,Func<Action?,Task> expandPane,Func<Task> movePane)
    {
        _expandPane=expandPane;
        _paneToggle = toggle; ((RoundedButton)toggle).WithIcon("",true);
        _inspectorHeader.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        _inspectorHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _inspectorHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
        _inspectorHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        _inspectorHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        _resetEdits.Text = "Reset edits"; _resetEdits.WithIcon("", true);
        _moveTools.WithIcon("", true); _moveTools.Click += async (_, _) => await movePane();
        foreach (var button in new[] { _undo, _redo, _resetEdits, _moveTools, (RoundedButton)toggle })
        {
            button.Dock = DockStyle.None; button.Anchor = AnchorStyles.None; button.Borderless = true; button.RaisedSurface = false;
            button.AutoSize = false; button.MinimumSize = Size.Empty; button.Size = new(30, 30); button.Margin = new Padding(1);
        }
        _editorHistory.Padding = new Padding(0, 12, 0, 0);
        _editorHistory.Controls.AddRange([_undo, _redo, _resetEdits]);
        _inspectorHeader.Controls.Add(_toolTitle, 0, 0); _inspectorHeader.Controls.Add(_editorHistory, 1, 0);
        _inspectorHeader.Controls.Add(_moveTools, 2, 0); _inspectorHeader.Controls.Add(toggle, 3, 0);
        LayoutPane();
    }
    internal void SetPaneExpanded(bool expanded)
    {
        if(_paneExpanded!=expanded)
        {
            if(!expanded)
            {
                _preview.CancelCropDraw();_preview.PickFocus=false;
                // Hiding a focused control would send focus to an arbitrary neighbour.
                if(_inspectorLayout.ContainsFocus)_rail.FocusTool(_tool);
            }
            _paneExpanded=expanded;_rail.SetPane(expanded);_frameHidden=false;SyncOnVideo();
        }
        ShowPaneContent(expanded);
    }
    // The settings stay drawn while the pane slides shut, and are ready before it opens.
    internal bool PaneContentVisible=>_inspectorLayout.Visible;
    internal void ShowPaneContent(bool visible)
    {
        if(_inspectorLayout.Visible!=visible)_inspectorLayout.Visible=visible;
        LayoutPane();
    }
    internal void BeginPaneClose(){var content=_inspectorLayout.Visible;SetPaneExpanded(false);ShowPaneContent(content);}
    internal void SetDockSide(bool right)
    {
        _paneRight=right;
        _moveTools.Text = right ? "Move tools left" : "Move tools right";
        _moveTools.AccessibleDescription = "Move the editing tools and reflow the video workspace.";
        _moveTools.WithIcon(right ? "" : "", true);
        _moveTools.MinimumSize = Size.Empty; _moveTools.Size = new(30, 30);
        if (_paneToggle is RoundedButton toggle)
        {
            toggle.WithIcon(right ? "" : "", true);
            toggle.IconPainter=(g,b,c)=>AppIcons.DrawPaneToggle(g,b,c,toggle.Glyph??"");
            toggle.MinimumSize = Size.Empty; toggle.Size = new(30, 30);
        }
        LayoutPane();
    }
    // The rail keeps the outer edge, so it does not move when the pane opens.
    private void LayoutPane()
    {
        var scale=DeviceDpi/96d;int Px(double value)=>(int)Math.Round(value*scale);
        var rail=_inspectorLayout.Visible?Math.Min(ClientSize.Width,Px(EditorToolRail.WidthFor((int)Math.Round(ClientSize.Width/scale)))):ClientSize.Width;
        _rail.SetBounds(_paneRight?ClientSize.Width-rail+1:1,1,Math.Max(1,rail-3),Math.Max(1,ClientSize.Height-3));
        // The tool column already reserves a scroll gutter on its right.
        Padding=_paneRight?new(Px(14),Px(2),rail+Px(2),Px(8)):new(rail+Px(14),Px(2),Px(4),Px(8));
    }
    protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);if(_rail is not null&&_inspectorLayout is not null)LayoutPane();}

    private bool ToolEdited(EditorTool tool)=>_preview.LoadedPath is not null&&tool switch
    {
        EditorTool.Crop=>_preview.Crop!=new VideoCrop(),
        EditorTool.Trim=>_start.Value!=0||Math.Abs((double)_end.Value-_preview.Duration.TotalSeconds)>.001,
        EditorTool.Zoom=>_zoomRegions.Length>0,
        EditorTool.Speed=>_speedSections.Length>0,
        EditorTool.Filters=>_filters.Length>0,
        EditorTool.Highlights=>_clipMarkers.Length>0,
        EditorTool.Audio=>AudioOptions!=_defaultProcessing||
            Math.Abs((double)_clipVolume.Value/100-(_waveforms?.DefaultMasterGain??_sourceMasterGain))>.0001||
            _waveforms is not null&&_waveforms.Tracks.Any(track=>Math.Abs(Timeline.TrackGains.GetValueOrDefault(track.Stream,track.DefaultGain)-track.DefaultGain)>.0001),
        EditorTool.Sounds=>_soundEffects.Length>0,
        EditorTool.Captions=>CaptionsEnabled,
        _=>false
    };
    private void SyncRailEdits(){foreach(var button in _rail.Buttons)button.SetEdited(ToolEdited(button.Tool));}
}
