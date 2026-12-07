namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    internal void ApplyStudioPalette()
    {
        foreach(var group in _exportTools.Controls.OfType<EditorToolGroup>())
        {
            var tint=group.Title switch{"Preset"=>StudioPreset,"Resolution"=>StudioResolution,"Compression"=>StudioCompression,_=>WindowTheme.Accent};
            Tint(group,tint);
        }
        _shareModes[0].AccentTint=DiscordBrand.Blurple;
        _shareModes[1].AccentTint=WindowTheme.Accent;
        _shareModes[2].AccentTint=Color.FromArgb(84,181,181);
        // Tools share the app accent. Only tracks keep the colour they have on the timeline.
        foreach(var column in new[]{_tools,_audioTools,_captionTools})
            foreach(var group in column.Controls.OfType<EditorToolGroup>())
                if(group.Title!="Audio sources")Tint(group,group.Title=="Sound effects"?EditorTrackColors.Sounds:WindowTheme.Accent);
        void Tint(Control control,Color color)
        {
            switch(control)
            {
                case EditorToolGroup group:group.SectionTint=color;break;
                case RoundedButton button:button.AccentTint=button.Parent is EditorToolGroup{FlatSection:true}?WindowTheme.Secondary:color;break;
                case ModernSlider slider:slider.AccentTint=color;break;
                case ModernComboBox combo:combo.AccentTint=color;break;
                case ModernCheckBox check:check.AccentTint=color;break;
                case EditorActionButton action:action.AccentTint=color;break;
                case FilterPresetButton filter:filter.AccentTint=color;break;
            }
            foreach(Control child in control.Controls)Tint(child,color);
            control.Invalidate();
        }
    }
}
