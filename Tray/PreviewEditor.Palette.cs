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
        _sectionTabs[0].AccentTint=StudioExport;
        var videoBase = WindowTheme.Accent;
        Apply(_tools,
        [
            videoBase,
            WindowTheme.Blend(videoBase, Color.FromArgb(92, 168, 224), .28),
            WindowTheme.Blend(videoBase, Color.FromArgb(124, 134, 246), .42),
            WindowTheme.Blend(videoBase, Color.FromArgb(156, 132, 232), .45),
            WindowTheme.Blend(videoBase, Color.FromArgb(118, 178, 218), .35),
            WindowTheme.Blend(videoBase, Color.FromArgb(140, 152, 236), .30)
        ]);
        Apply(_audioTools,[Color.FromArgb(102,166,135),Color.FromArgb(170,211,182),Color.FromArgb(190,230,205)]);
        Apply(_captionTools,[Color.FromArgb(161,126,199),Color.FromArgb(188,158,221),Color.FromArgb(214,190,240)]);
        void Apply(Control column,Color[] colors)
        {
            var cards=column.Controls.Cast<Control>().SelectMany(control=>control is EditorToolPair?control.Controls.Cast<Control>():new[]{control}).OfType<EditorToolGroup>().ToArray();
            foreach(var source in cards.Where(card=>card.Title=="Audio sources"))source.SectionTint=StudioAudio;
            var graded=cards.Where(card=>card.Title is not ("Sound effects" or "Audio sources")).ToArray();
            for(var i=0;i<graded.Length;i++)Tint(graded[i],colors[i*(colors.Length-1)/Math.Max(1,graded.Length-1)]);
        }
        void Tint(Control control,Color color)
        {
            switch(control)
            {
                case EditorToolGroup group:group.SectionTint=color;break;
                case RoundedButton button:button.AccentTint=color;break;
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
