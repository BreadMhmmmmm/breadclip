using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

internal sealed record IndicatorColourPreset(string Name, int Background, int Wave, int Dot, bool Inverted = false)
{
    internal AppearancePreferences Apply(AppearancePreferences current) => current with { IndicatorBackground=Background,IndicatorAccent=Wave,IndicatorStatus=Dot,IndicatorVisual=Inverted?IndicatorVisual.Inverted:current.IndicatorVisual==IndicatorVisual.Inverted?IndicatorVisual.Classic:current.IndicatorVisual,IndicatorOpacity=Inverted?100:current.IndicatorOpacity };
    internal bool Matches(AppearancePreferences current) => Inverted?current.IndicatorVisual==IndicatorVisual.Inverted:current.IndicatorVisual!=IndicatorVisual.Inverted&&current.IndicatorBackground==Background && current.IndicatorAccent==Wave && current.IndicatorStatus==Dot;
    internal static readonly IndicatorColourPreset[] All =
    [new("Toast",0x080808,0xE2B36F,0x48D17A),new("Frost",0x111820,0xE9F0F7,0x93D9FF),
     new("Mint",0x091A16,0x9BE5C4,0x55DCA2),new("Ocean",0x091725,0x77C8FF,0x6FE6DB),
     new("Lavender",0x181324,0xCBB7FF,0xDCA4EA),new("Cherry",0x211116,0xFFB0BC,0xFF738E),
     new("Sunset",0x21180F,0xFFC17B,0xFFA080),new("Mono",0x101112,0xE9E9E9,0xFFFFFF),new("Inverted",0xF7F7F7,0x101010,0x101010,true)];
}

internal sealed class IndicatorColourButton(IndicatorColourPreset preset) : IndicatorPresetButton(preset.Name,preset.Apply,preset.Matches)
{
    internal IndicatorColourPreset Preset => preset;
}
