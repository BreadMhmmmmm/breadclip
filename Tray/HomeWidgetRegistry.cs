namespace InstantReplay.Tray;

// Metadata stays separate from capture preferences; removing a widget never changes its data source.
internal sealed record HomeWidgetDefinition(HomeWidget Id, string Name, string Description,
    int MinimumWidth, int MinimumHeight, int StandardHeight, string DataRequirements, HomeWidgetSize[] Sizes)
{
    internal int Height(int standard, HomeWidgetSize size) => size switch
    {
        HomeWidgetSize.Compact => Math.Max(MinimumHeight, (int)Math.Round(standard * .86)),
        HomeWidgetSize.Large => Math.Max(MinimumHeight, (int)Math.Round(standard * 1.25)),
        _ => Math.Max(MinimumHeight, standard)
    };
}

internal static class HomeWidgetRegistry
{
    internal static readonly IReadOnlyList<HomeWidgetDefinition> All = Array.AsReadOnly(new[]
    {
        new HomeWidgetDefinition(HomeWidget.System, "Breadclip stats", "Recorder usage and space for your clips.", 300, 230, DashboardTile.SummaryHeight,
            "Existing recorder metrics, game attribution and clip storage", Enum.GetValues<HomeWidgetSize>()),
        new HomeWidgetDefinition(HomeWidget.Audio, "Audio", "Playback, microphone and recording gain.", 300, 290, AudioDevicesCard.InlineHeight,
            "Existing audio endpoints and microphone meter", Enum.GetValues<HomeWidgetSize>()),
        new HomeWidgetDefinition(HomeWidget.Specs, "Specs", "Your processor, graphics, memory and displays.", 300, 200, SystemSpecsCard.CardHeight,
            "Cached system specifications", Enum.GetValues<HomeWidgetSize>())
    });
    internal static HomeWidgetDefinition Get(HomeWidget id) => All.Single(item => item.Id == id);
    internal static bool IsWidget(HomeWidget id) => All.Any(item => item.Id == id);
    internal static AppearancePreferences Defaults(AppearancePreferences value) => value with
    { Home = new AppearancePreferences().Home, HomeScreen = new() };
    internal static AppearancePreferences Change(AppearancePreferences value, HomeWidget id, bool? visible = null, HomeWidgetSize? size = null)
    {
        var definition = Get(id);
        if (size is { } choice && !definition.Sizes.Contains(choice)) throw new ArgumentOutOfRangeException(nameof(size));
        return value with { Home = value.Home.Select(item => item.Widget == id
            ? item with { Visible = visible ?? item.Visible, Size = size ?? item.Size } : item).ToArray() };
    }
}
