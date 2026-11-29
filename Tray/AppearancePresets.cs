namespace InstantReplay.Tray;

internal sealed record ThemePreset(string Name, string Detail, AppTheme Theme, int Accent, int Background, bool Custom = true)
{
    internal AppearancePreferences Apply(AppearancePreferences current) => current with { Theme = Theme, Accent = Accent, Background = Background, CustomBackground = Custom };
    internal bool Matches(AppearancePreferences value) => value.Theme == Theme && value.Accent == Accent && value.CustomBackground == Custom && (!Custom || value.Background == Background);
}

internal static class AppearancePresets
{
    internal static readonly ThemePreset[] Themes =
    [
        new("Breadify", "Charcoal · green accents", AppTheme.Dark, 0xBEC6D2, 0x0B0D10, false),
        new("OLED", "Deep black · muted slate", AppTheme.Dark, 0x9AA9C0, 0x030406),
        new("Daylight", "Pure white · graphite", AppTheme.Light, 0x59616D, 0xFFFFFF, false),
        new("Night toast", "Toasted amber · charcoal", AppTheme.Dark, 0xE2B36F, 0x0D0E10),
        new("Canvas", "Warm paper · toasted copper", AppTheme.Light, 0xA06936, 0xF3F0E9, false),
        new("Matcha", "Sage paper · forest accents", AppTheme.Light, 0x51735B, 0xEBF0E7),
        new("Porcelain", "Cool stone · cornflower", AppTheme.Light, 0x596FB0, 0xEEF2F6),
        new("Rose milk", "Blush paper · berry ink", AppTheme.Light, 0xA26076, 0xF4EDEF),
        new("Espresso", "Roasted cocoa · caramel", AppTheme.Dark, 0xE5B884, 0x1C1612),
        new("Tidal", "Deep ocean · sea glass", AppTheme.Dark, 0x72CCD4, 0x0C1C25),
        new("After hours", "Midnight · soft lilac", AppTheme.Dark, 0xB5A3EC, 0x151522),
        new("Blurple", "Graphite · Discord blue", AppTheme.Dark, 0x5865F2, 0x141521),
        new("Blurple Night", "Deep black · Discord blue", AppTheme.Dark, 0x5865F2, 0x04040A),
        new("Toaster", "Machined silver · obsidian", AppTheme.Dark, 0xC2C7D2, 0x0D0E12)
    ];
    internal static AppearancePreferences UpgradeToasterAccent(AppearancePreferences value) =>
        value is { Theme: AppTheme.Dark, CustomBackground: true, Background: 0x0D0E12, Accent: 0x10B981 }
            ? Themes.Single(preset => preset.Name == "Toaster").Apply(value)
            : value;

    internal static ThemePreset[] ThemePickerOrder() =>
        Themes.OrderBy(preset => preset.Theme == AppTheme.Dark ? 0 : 1)
            .ThenBy(preset => preset.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    internal static AppearancePreferences Layout(AppearancePreferences current, int index) => current with { Home = index switch
    {
        1 => [new(HomeWidget.Latest, false), new(HomeWidget.Clips, true, true), new(HomeWidget.Audio, false), new(HomeWidget.System), new(HomeWidget.Specs)],
        2 => [new(HomeWidget.Clips, true, true), new(HomeWidget.Latest, false), new(HomeWidget.Audio, false), new(HomeWidget.System), new(HomeWidget.Specs)],
        3 => [new(HomeWidget.System), new(HomeWidget.Specs), new(HomeWidget.Audio), new(HomeWidget.Clips, true, true), new(HomeWidget.Latest, false)],
        _ => new AppearancePreferences().Home
    } };
    internal static AppearancePreferences Indicator(AppearancePreferences current, int index)
    {
        var value = current with { IndicatorVisible = true, IndicatorRotation = 0, IndicatorPulse = true, IndicatorWaveform = true, IndicatorScale = 100, IndicatorOpacity = 65,
            IndicatorShape = IndicatorShape.EdgeTab, IndicatorX = .5, IndicatorY = 0 };
        return index switch
        {
            1 => value with { IndicatorShape = IndicatorShape.Pill, IndicatorX = .85, IndicatorY = .92, IndicatorOpacity = 80 },
            2 => value with { IndicatorShape = IndicatorShape.Pill, IndicatorRotation = 90, IndicatorX = .02, IndicatorY = .5, IndicatorOpacity = 80 },
            3 => value with { IndicatorShape = IndicatorShape.Pill, IndicatorPulse = false, IndicatorWaveform = false, IndicatorScale = 85, IndicatorOpacity = 75 },
            _ => value
        };
    }
}
