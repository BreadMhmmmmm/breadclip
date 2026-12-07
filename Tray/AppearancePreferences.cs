using System.Text.Json;
using InstantReplay.Poc.Diagnostics;

namespace InstantReplay.Tray;

internal enum AppTheme { Dark, Light, System }
internal enum IndicatorShape { EdgeTab, Pill }
internal enum HomeWidget { Clips, Latest, Audio, System, Specs }
internal enum SaveCue { System, SoftChime, Pop, Arcade, Custom, Coin, LevelUp, Achievement, Digital, Click, Victory }
internal enum IndicatorVisual { Classic, Inverted, Pixel, Minimal }
// Persisted Build 111 IDs: all enabled values now use the pixel toaster.
internal enum LaunchAnimation { ToastRise, ReplayOrbit, CrumbTrail, None }
internal enum HomeWidgetSize { Standard, Compact, Large }
internal sealed record WidgetLayout(HomeWidget Widget, bool Visible = true, bool Wide = false, HomeWidgetSize Size = HomeWidgetSize.Standard);
internal sealed record HomeScreenLayout
{
    public int Version { get; init; } = 1;
    public bool ReplayAtBottom { get; init; }
    public bool WidgetsOnLeft { get; init; }
    public bool Interactive { get; init; }
    internal HomeScreenLayout Validated() => Version != 1 ? new() : ReplayAtBottom || WidgetsOnLeft ? this with { ReplayAtBottom = false, WidgetsOnLeft = false } : this;
}

// UI preferences are separate from capture settings: changing a layout never
// restarts recording or invalidates unsaved replay history.
internal sealed record AppearancePreferences
{
    public int Version { get; init; } = 1;
    public string Typeface { get; init; } = "Theme default";
    public string Mascot { get; init; } = "Follow theme";
    public AppTheme Theme { get; init; }
    public int Accent { get; init; } = 0xBEC6D2;
    public bool CustomBackground { get; init; }
    public int Background { get; init; } = 0x0B0D10;
    public bool GroupClipsByDate { get; init; } = true;
    public bool IndicatorVisible { get; init; } = true;
    public IndicatorVisual IndicatorVisual { get; init; }
    public bool EnableAnimationsWhenWindowsDisablesThem { get; init; }
    public LaunchAnimation LaunchAnimation { get; init; }
    public IndicatorShape IndicatorShape { get; init; }
    public double IndicatorX { get; init; } = .5;
    public double IndicatorY { get; init; }
    public int IndicatorOpacity { get; init; } = 60;
    public int IndicatorScale { get; init; } = 100;
    public int IndicatorRotation { get; init; }
    public int IndicatorBackground { get; init; } = 0x080808;
    public int IndicatorAccent { get; init; } = 0xE2B36F;
    public int IndicatorStatus { get; init; } = 0x48D17A;
    public bool IndicatorWaveform { get; init; } = true;
    public bool IndicatorPulse { get; init; } = true;
    public bool SaveNotice { get; init; } = true;
    public bool SaveSound { get; init; } = true;
    public SaveCue SaveSoundCue { get; init; } = SaveCue.Arcade;
    public int SaveSoundVolume { get; init; } = 45;
    public string? SaveSoundFile { get; init; }
    public string? SaveSoundLabel { get; init; }
    public WidgetLayout[] Home { get; init; } = [new(HomeWidget.Clips), new(HomeWidget.Latest, false), new(HomeWidget.System), new(HomeWidget.Audio), new(HomeWidget.Specs)];
    public HomeScreenLayout HomeScreen { get; init; } = new();

    internal AppearancePreferences Validate()
    {
        if (Version != 1 || !UiFonts.Options.Contains(Typeface) ||
            Mascot is not ("Follow theme" or "Original") && !AppearancePresets.Themes.Any(preset => preset.Name == Mascot) || !Enum.IsDefined(Theme) || !Enum.IsDefined(IndicatorShape) || !Enum.IsDefined(SaveSoundCue) || !Enum.IsDefined(IndicatorVisual) || !Enum.IsDefined(LaunchAnimation) ||
            !double.IsFinite(IndicatorX) || !double.IsFinite(IndicatorY) || IndicatorX is < 0 or > 1 || IndicatorY is < 0 or > 1 ||
            IndicatorOpacity is < 20 or > 100 || IndicatorScale is < 75 or > 150 || IndicatorRotation is < -180 or > 180 || SaveSoundVolume is < 0 or > 400 ||
            SaveSoundCue == SaveCue.Custom && SaveSoundFile is null ||
            SaveSoundFile is not null && !System.Text.RegularExpressions.Regex.IsMatch(SaveSoundFile, "\\ACustom-[A-F0-9]{64}\\.wav\\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant) ||
            SaveSoundLabel is not null && (SaveSoundLabel.Length > 128 || SaveSoundLabel.Any(char.IsControl)) ||
            new[] { Accent, Background, IndicatorBackground, IndicatorAccent, IndicatorStatus }.Any(value => value is < 0 or > 0xFFFFFF) ||
            Home is null || Home.Length is not (4 or 5) || Home.Any(item => item is null || !Enum.IsDefined(item.Widget)) || Home.Select(item => item.Widget).Distinct().Count() != Home.Length)
            throw new ArgumentException("Invalid appearance preferences.");
        var home = Home.Any(item=>item.Widget==HomeWidget.Latest&&item.Visible)
            ? Home.Select(item=>item.Widget==HomeWidget.Latest?item with {Visible=false}:item).ToArray()
            : Home;
        // Build 163 stored Specs inside System & storage. Promote it to its own
        // visible widget while preserving the user's saved order and visibility.
        if (!home.Any(item => item.Widget == HomeWidget.Specs))
        {
            var systemIndex = Array.FindIndex(home, item => item.Widget == HomeWidget.System);
            var insertion = systemIndex < 0 ? home.Length : systemIndex + 1;
            home = home.Take(insertion).Append(new WidgetLayout(HomeWidget.Specs)).Concat(home.Skip(insertion)).ToArray();
        }
        // Older defaults listed Audio first but the Studio renderer displayed System first.
        if (HomeScreen?.Interactive != true && home.SequenceEqual(Enum.GetValues<HomeWidget>().Select(widget => new WidgetLayout(widget, widget != HomeWidget.Latest))))
            home = new AppearancePreferences().Home;
        foreach (var item in new AppearancePreferences().Home)
            if (!home.Any(row => row.Widget == item.Widget)) home = home.Append(item).ToArray();
        if (home.Any(item => !Enum.IsDefined(item.Size)))
            home = home.Select(item => Enum.IsDefined(item.Size) ? item : item with { Size = HomeWidgetSize.Standard }).ToArray();
        var screen = HomeScreen?.Validated() ?? new();
        return ReferenceEquals(home, Home) && ReferenceEquals(screen, HomeScreen) ? this : this with { Home = home, HomeScreen = screen };
    }
    internal static Color Colour(int rgb) => Color.FromArgb(255, rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255);
    internal static int Rgb(Color colour) => colour.R << 16 | colour.G << 8 | colour.B;
    internal static string WidgetName(HomeWidget widget) => widget switch
    { HomeWidget.Clips => "Recent clips", HomeWidget.Latest => "Latest clip", HomeWidget.Audio => "Audio devices", HomeWidget.System => "Breadclip stats", _ => "Specs" };
    internal AppearancePreferences Move(HomeWidget source, HomeWidget target)
    {
        var order = Home.ToList(); var item = order.Single(row => row.Widget == source);
        var index = order.FindIndex(row => row.Widget == target); order.Remove(item); order.Insert(index, item);
        return this with { Home = order.ToArray() };
    }
    internal static AppearancePreferences Load(string directory, JsonLog log)
    {
        var path = Path.Combine(directory, "appearance.json");
        if (!File.Exists(path)) return new();
        try
        {
            if (new FileInfo(path).Length > 16384) throw new InvalidDataException("Appearance preferences are too large.");
            var loaded = JsonSerializer.Deserialize<AppearancePreferences>(File.ReadAllText(path))
                ?? throw new InvalidDataException("No appearance preferences.");
            return AppearancePresets.UpgradeToasterAccent(loaded.Validate());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        { log.Error("appearance_load_failed", error); return new(); }
    }
    internal void Save(string directory)
    {
        var value=Validate(); Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "appearance.json"); var temporary = path + $".{Guid.NewGuid():N}.tmp";
        try { File.WriteAllText(temporary, JsonSerializer.Serialize(value)); File.Move(temporary, path, overwrite: true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

