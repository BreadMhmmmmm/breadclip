namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private readonly Font _compactBodyFont=new(UiFonts.Family,9f);
    private readonly Font _compactBoldFont=new(UiFonts.Family,9f,FontStyle.Bold);
    internal void UseCompactPane()
    {
        void ResizeText(Control control)
        {
            control.Font=control.Font.Bold?_compactBoldFont:_compactBodyFont;
            foreach(Control child in control.Controls)ResizeText(child);
        }
        ResizeText(this);
        ApplyHeaderTypography();
        if(_shareButton is {} share)share.Font=_sectionFont;
        _inspectorLayout.RowStyles[0].Height=38;
        _inspectorLayout.RowStyles[1].Height=66;
        _inspectorLayout.RowStyles[5].Height=0;
        _inspectorLayout.RowStyles[6].Height=76;
        _shareResolutionValue.Font=_studioValueFont;
        _masterVolume.AccentTint=StudioAudio;
        _zoomAmount.AccentTint=StudioVideo;ApplyStudioPalette();
    }
    internal RoundedButton ShareAction=>(RoundedButton)_shareButton!;
    internal IReadOnlyList<RoundedButton> PaneTabs=>_sectionTabs[1..];
    internal const int ExpandedWidth = 320, CollapsedWidth = 52;
    private readonly TableLayoutPanel _inspectorLayout;
    private readonly GlassLayout _inspectorHeader = new() { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty, AccessibleName = "Editing tools", AccessibleRole = AccessibleRole.Grouping };
    private Button? _paneToggle;
    private Button? _shareButton;
    private Func<Action?,Task>? _expandPane;
    private bool _paneExpanded=true, _paneConfigured;

    private readonly GlassFlow _editorHistory = new() { Name = "EditorHistory", AccessibleName = "Edit history", Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
    private readonly RoundedButton _moveTools = new("Move tools left") { Name = "MoveEditorTools", AutoSize = false, MinimumSize = Size.Empty, Dock = DockStyle.Fill, RaisedSurface = true };
    internal void ConfigurePaneToggle(Button toggle,Func<Action?,Task> expandPane,Func<Task> movePane)
    {
        _expandPane=expandPane;
        ((RoundedButton)toggle).Borderless=false; ((RoundedButton)toggle).RaisedSurface=true;
        _paneToggle = toggle; ((RoundedButton)toggle).WithIcon("\uE76B",true);
        _inspectorHeader.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        _inspectorHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _inspectorHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44));
        _inspectorHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44));
        _inspectorHeader.Controls.Add(_editorHistory, 0, 0);
        _moveTools.Margin = new Padding(3, 3, 5, 3); _moveTools.WithIcon("\uE90C", true); _moveTools.MinimumSize = Size.Empty;
        _moveTools.Click += async (_, _) => await movePane();
        _inspectorHeader.Controls.Add(_moveTools, 1, 0);
        _inspectorHeader.Controls.Add(toggle,2,0);
        foreach (var button in new[] { _undo, _redo, _resetEdits })
        {
            button.Dock = DockStyle.None; button.Borderless = false; button.RaisedSurface = true;
            button.MinimumSize = Size.Empty; button.Size = new(36, 36); button.Margin = new Padding(0, 2, 6, 2);
            _editorHistory.Controls.Add(button);
        }
        _resetEdits.WithIcon("\uE75C"); _resetEdits.Text = "Reset";
        _resetEdits.AutoSize = false; _resetEdits.MinimumSize = Size.Empty; _resetEdits.Size = new(90, 36); _resetEdits.Margin = new(8,2,0,2);
        SetPaneExpanded(true);
        Resize+=(_,_)=>LayoutCollapsedRail();
        _inspectorHeader.Resize+=(_,_)=>LayoutPaneToggle();
    }
    internal void SetPaneExpanded(bool expanded)
    {
        if (_paneToggle is not { } toggle) return;
        if (_paneConfigured && _paneExpanded == expanded) return;
        _paneConfigured = true;
        if(!expanded){_preview.CancelCropDraw();_preview.PickFocus=false;}
        _paneExpanded=expanded;
        if(!expanded)_inspectorLayout.Visible=false;
        SuspendLayout();_inspectorLayout.SuspendLayout();_inspectorHeader.SuspendLayout();_sectionNavigation.SuspendLayout();
        try
        {
            var parent = expanded ? (Control)_inspectorHeader : this;
            if (toggle.Parent != parent)
            {
                if (expanded) _inspectorHeader.Controls.Add(toggle,2,0);
                else parent.Controls.Add(toggle);
            }
            toggle.MinimumSize = Size.Empty;
            toggle.Margin = Padding.Empty; toggle.Dock = DockStyle.None;
            LayoutPaneToggle();
            toggle.Visible = true; toggle.BringToFront();
            if(_shareButton is { } share)
            {
                var shareParent=expanded?(Control)_shareAction:this;
                if(share.Parent!=shareParent)shareParent.Controls.Add(share);
                share.Dock=expanded?DockStyle.Fill:DockStyle.None;
                if(share is RoundedButton action)action.WithIcon(AppIcons.ShareBox,!expanded);
                share.MinimumSize=expanded?new Size(120,44):Size.Empty;
                if(!expanded)share.SetBounds((ClientSize.Width-36)/2,Math.Max(236,Height-Padding.Bottom-44),36,40);
                share.Visible=false;
            }
            var icons=new[]{"\uE74E","\uE714","\uE8D6","\uE8F2"};
            for(var i=1;i<_sectionTabs.Length;i++)
            {
                var tab=_sectionTabs[i];var target=expanded?(Control)_sectionNavigation:this;
                if(tab.Parent!=target)target.Controls.Add(tab);
                tab.WithIcon(icons[i],!expanded);tab.MinimumSize=Size.Empty;tab.CompactNavigation=!expanded;tab.Emphasized=expanded&&i==_section;tab.FinishStateTransition();tab.StackedIcon=false;
                if(!expanded)tab.SetBounds((ClientSize.Width-36)/2,56+(i-1)*44,36,40);
                tab.Visible=true;if(!expanded)tab.BringToFront();
            }
            if(expanded)for(var i=1;i<_sectionTabs.Length;i++)_sectionNavigation.Controls.SetChildIndex(_sectionTabs[i],i-1);
        }
        finally
        {
            _sectionNavigation.ResumeLayout(true);_inspectorHeader.ResumeLayout(true);
            _inspectorLayout.ResumeLayout(true);ResumeLayout(true);
        }
        if(expanded)_inspectorLayout.Visible=true;
    }
    internal void SetDockSide(bool right)
    {
        _moveTools.Text = right ? "Move tools left" : "Move tools right";
        _moveTools.AccessibleDescription = "Move the editing tools and reflow the video workspace.";
        _moveTools.WithIcon(right ? "\uE90C" : "\uE90D", true); _moveTools.MinimumSize = Size.Empty;
        if (_paneToggle is RoundedButton toggle)
        {
            toggle.WithIcon(_paneExpanded ? right ? "\uE76C" : "\uE76B" : right ? "\uE76B" : "\uE76C", true);
            toggle.IconPainter=(g,b,c)=>AppIcons.DrawPaneToggle(g,b,c,toggle.Glyph??"\uE76B");
            toggle.MinimumSize = Size.Empty; toggle.Size = new(36, 36);
            LayoutPaneToggle(); if (!_paneExpanded) LayoutCollapsedRail(); else _inspectorHeader.PerformLayout();
        }
    }
    private void LayoutPaneToggle()
    {
        if(_paneToggle is not{} toggle)return;
        if(_paneExpanded){toggle.Dock=DockStyle.Fill;toggle.Margin=new Padding(3,3,5,3);}
        else{toggle.Dock=DockStyle.None;toggle.Margin=Padding.Empty;toggle.SetBounds((ClientSize.Width-36)/2,Padding.Top,36,36);}
    }
    private void LayoutCollapsedRail()
    {
        if(_paneExpanded)return;
        if(_paneToggle is{} toggle)toggle.Left=(ClientSize.Width-toggle.Width)/2;
        for(var i=1;i<_sectionTabs.Length;i++)_sectionTabs[i].SetBounds((ClientSize.Width-36)/2,56+(i-1)*44,36,40);
        if(_shareButton is{} share)share.SetBounds((ClientSize.Width-36)/2,Math.Max(236,Height-Padding.Bottom-44),36,40);
    }

}
