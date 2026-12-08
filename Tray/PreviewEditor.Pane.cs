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
        if(_shareButton is {} share)share.Font=_export.Font=_compactBoldFont;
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
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<bool>? PaneMoves{get;set;}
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
            button.Dock = DockStyle.None; button.Borderless = button.RaisedSurface = false; button.AutoSize = false; button.MinimumSize = Size.Empty;
            button.Anchor = AnchorStyles.Right; button.Margin = Padding.Empty;
        }
        _undo.Capsule = _moveTools.Capsule = 1; _redo.Capsule = ((RoundedButton)toggle).Capsule = 2; _resetEdits.Capsule = 3; _resetEdits.CapsuleLabel = "Reset";
        _resetEdits.IconPainter = AppIcons.DrawStartOver; _moveTools.IconPainter = (g, b, c) => AppIcons.DrawDockSide(g, b, c, !_paneRight);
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
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] internal int OpenWidth{get=>_openWidth;set{if(_openWidth==value)return;_openWidth=value;LayoutPane();}}
    private int _openWidth=ExpandedWidth;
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
        _moveTools.MinimumSize = Size.Empty;
        if (_paneToggle is RoundedButton toggle)
        {
            toggle.WithIcon(right ? "" : "", true);
            toggle.MinimumSize = Size.Empty;
        }
        LayoutPane();
    }
    internal (Rectangle Rail, Rectangle Body) PanePartBounds(bool right)
    {
        var scale = DeviceDpi / 96d;
        int Px(double value) => (int)Math.Round(value * scale);
        var open = Math.Max(OpenWidth, 1);
        var rail = Math.Min(ClientSize.Width, Px(EditorToolRail.WidthFor((int)Math.Round(open / scale))));
        var railRect = new Rectangle(right ? ClientSize.Width - rail + 1 : 1, 1, Math.Max(1, rail - 3), Math.Max(1, ClientSize.Height - 3));
        var left = right ? Px(14) : rail + Px(14);
        var rightPad = right ? rail + Px(4) : Px(4);
        var bodyRect = new Rectangle(left, Px(2), Math.Max(1, open - left - rightPad), Math.Max(1, ClientSize.Height - Px(10)));
        return (railRect, bodyRect);
    }

    // The rail keeps the outer edge, so it does not move when the pane opens.
    private void LayoutPane()
    {
        var scale=DeviceDpi/96d;int Px(double value)=>(int)Math.Round(value*scale);
        // The settings always keep their open size, so showing them lays nothing out again.
        var open=Math.Max(OpenWidth,1);var rail=Math.Min(ClientSize.Width,Px(EditorToolRail.WidthFor((int)Math.Round(open/scale))));
        var parts = PanePartBounds(_paneRight);
        _rail.SetBounds(parts.Rail.X, parts.Rail.Y, parts.Rail.Width, parts.Rail.Height);
        LayoutHeader(open-rail,Px);
        // The tool column already reserves a scroll gutter on its right.
        _inspectorLayout.SetBounds(parts.Body.X, parts.Body.Y, parts.Body.Width, parts.Body.Height);
    }
    // Reset keeps its word while there is room for it beside the tool's name.
    private void LayoutHeader(int width,Func<double,int> px)
    {
        if(_inspectorHeader.ColumnStyles.Count<4)return;
        int side=px(36),height=px(32),reset=width>px(410)?px(84):side,gap=px(8);
        var row=(int)_inspectorLayout.RowStyles[0].Height;
        _undo.Size=_redo.Size=_moveTools.Size=new(side,height);if(_paneToggle is {} toggle)toggle.Size=new(side,height);
        _resetEdits.Size=new(reset,height);_resetEdits.Margin=new(gap,0,0,0);_editorHistory.Padding=new(0,Math.Max(0,(row-height)/2),0,0);
        _inspectorHeader.ColumnStyles[1].Width=side*2+gap+reset+1;_inspectorHeader.ColumnStyles[2].Width=side+gap;_inspectorHeader.ColumnStyles[3].Width=side;
        _inspectorHeader.Padding=new(0,0,px(10),0);
    }
    protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);if(_rail is not null&&_inspectorLayout is not null)LayoutPane();}

    private bool ToolEdited(EditorTool tool)=>_preview.LoadedPath is not null&&tool switch
    {
        EditorTool.Crop=>_preview.Crop!=new VideoCrop(),
        EditorTool.Trim=>_start.Value!=0||Math.Abs((double)_end.Value-_preview.Duration.TotalSeconds)>.001,
        EditorTool.Zoom=>_zoomRegions.Length>0,
        EditorTool.Speed=>_speedSections.Length>0,
        EditorTool.Filters=>_filters.Length>0,
        EditorTool.Text=>_texts.Length>0,
        EditorTool.Blur=>_blurs.Length>0,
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
