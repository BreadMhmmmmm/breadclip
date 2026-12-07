namespace InstantReplay.Tray;

internal static class EditorTrackColors
{
    internal static readonly Color Sounds=Color.FromArgb(225,108,109),Speed=Color.FromArgb(166,123,80);
    internal static readonly Color Video=Color.FromArgb(115,174,241),Effects=Color.FromArgb(182,157,245),Audio=Color.FromArgb(99,204,179);
    internal static Color OnSurface(Color colour)
    {
        if(!WindowTheme.Light||colour.ToArgb()==DiscordBrand.Blurple.ToArgb())return colour;
        var result=WindowTheme.Blend(colour,Color.Black,.38);
        for(var i=0;i<12&&WindowTheme.Contrast(result,WindowTheme.Surface)<4.5;i++)result=WindowTheme.Blend(result,Color.Black,.06);
        return result;
    }
    internal static Color Source(string name) => OnSurface(name.Contains("Microphone", StringComparison.OrdinalIgnoreCase) ? Color.FromArgb(234,184,105) :
        name.Contains("Discord", StringComparison.OrdinalIgnoreCase) ? DiscordBrand.Blurple : Audio);
    internal static Color Motion(int lane)=>OnSurface(EditorToolRail.Tint(lane==1?EditorTool.Zoom:lane==2?EditorTool.Speed:lane==4?EditorTool.Sounds:lane==5?EditorTool.Text:lane==6?EditorTool.Blur:EditorTool.Filters));
    internal static Color TimelineSource(string name) => Source(name);
    internal static Color TimelineMotion(int lane)=>Motion(lane);
}
