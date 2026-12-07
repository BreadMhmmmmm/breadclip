namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    internal void ApplyStudioPalette()
    {
        foreach(var group in _exportTools.Controls.OfType<EditorToolGroup>())
        {
            Tint(group,EditorToolRail.Tint(EditorTool.Export));
        }
        _shareModes[0].AccentTint=DiscordBrand.Blurple;
        _shareModes[1].AccentTint=_shareModes[2].AccentTint=_export.AccentTint=EditorToolRail.Tint(EditorTool.Export);
        SyncStudioShare();SyncShareDock();
        // A tool has one colour in the rail, its settings and on the video. Tracks keep their timeline colour.
        foreach(var column in new[]{_tools,_audioTools,_captionTools})
            foreach(var group in column.Controls.OfType<EditorToolGroup>())
                if(group.Title!="Audio sources")Tint(group,EditorToolRail.Tint(column==_captionTools?EditorTool.Captions:_toolOwners.GetValueOrDefault(group,EditorTool.Audio)));
        _masterVolume.AccentTint=WindowTheme.Text;_masterVolume.InvalidateTrackFace();
        void Tint(Control control,Color color)
        {
            switch(control)
            {
                case EditorToolGroup group:group.SectionTint=color;break;
                case RoundedButton button:button.AccentTint=button.Parent is EditorToolGroup{FlatSection:true}&&!button.PaneAction?WindowTheme.Secondary:color;break;
                case ModernSlider slider:slider.AccentTint=color;break;
                case ModernComboBox combo:combo.AccentTint=color;break;
                case ModernCheckBox check:check.AccentTint=color;break;
                case EditorActionButton action:action.AccentTint=color;break;
                case ClipToolList list:list.AccentTint=color;break;
                case ClipTimeInput time:time.Tint=color;break;
                case FilterPresetButton filter:filter.AccentTint=color;break;
            }
            foreach(Control child in control.Controls)Tint(child,color);
            control.Invalidate();
        }
    }
}
