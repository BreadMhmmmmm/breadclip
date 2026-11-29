using System.Text.Json;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;

namespace InstantReplay.Tray;

internal sealed record SharingPreset(string Name, int Quality = 2, decimal LimitMb = 20, bool Discord = true,
    VideoCrop? Crop = null, double Master = 1, Dictionary<string, double>? Sources = null, AudioProcessing? Processing = null, bool Captions = false, bool SpeakerLabels = true, bool Native = false, int FrameRate = 60)
{
    internal string DisplayName=>$"{(Name=="Discord free"?"Discord friendly":Name)} ({(Native?"No limit":$"{(Discord?ShareUploadLimit.DiscordFreeBytes/1_000_000m:LimitMb):0.##} MB")})";
    public override string ToString() => DisplayName;
    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 48 || Name.Any(char.IsControl) || Quality is < 0 or > 4 || LimitMb is < 1 or > 500 || Sources?.Count > 8 || Native && Discord || FrameRate is < 1 or > 240)
            throw new ArgumentException("Choose a preset name up to 48 characters and a limit from 1 to 500 MB.");
        (Crop ?? new()).Pixels(16384, 16384); AudioMixSettings.ValidateGain(Master); Processing?.Validate();
        foreach (var item in Sources ?? []) { if (item.Key.Length > 60 || item.Key.Any(char.IsControl)) throw new ArgumentException("Invalid audio source."); AudioMixSettings.ValidateGain(item.Value); }
    }
}
internal sealed record CreatorSettings(ReplayShortcut? Marker = null, List<SharingPreset>? Presets = null, string Active = "Discord free", bool AutoGameFps = true,
    GamingModePreference GamingMode = GamingModePreference.Off, string[]? GamingExclusions = null)
{
    internal static ReplayShortcut DefaultMarker => new(0x4D, 3);
    internal static IReadOnlyList<SharingPreset> BuiltIns => [new("Discord free"), new("Tiny clip", 0, 8, false), new("Higher detail", 2, 20, false), new("Native", 2, 20, false, Native:true)];
    internal ReplayShortcut MarkerBinding => Marker ?? DefaultMarker;
    internal IReadOnlyList<SharingPreset> AllPresets => BuiltIns.Concat(Presets ?? []).ToArray();
    internal SharingPreset ActivePreset => AllPresets.FirstOrDefault(p => p.Name == Active) ?? BuiltIns[0];
    internal static CreatorSettings Load(string directory)
    {
        try
        {
            var file = new FileInfo(Path.Combine(directory, "creator-tools.json"));
            if (!file.Exists || file.Length > 131072 || (file.Attributes & FileAttributes.ReparsePoint) != 0) return new();
            var value = JsonSerializer.Deserialize<CreatorSettings>(File.ReadAllText(file.FullName)) ?? new();
            // Keep an existing user-created Native preset when introducing the built-in.
            if(value.Presets?.Any(p=>p is not null&&string.Equals(p.Name,"Native",StringComparison.OrdinalIgnoreCase))==true)
            {
                var names=value.Presets.Where(p=>p is not null).Select(p=>p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var name="Native (saved)";for(var i=2;names.Contains(name);i++)name=$"Native (saved {i})";
                value=value with{Presets=value.Presets.Select(p=>p is not null&&string.Equals(p.Name,"Native",StringComparison.OrdinalIgnoreCase)?p with{Name=name}:p).ToList()!,Active=value.Active?.Equals("Native",StringComparison.OrdinalIgnoreCase)==true?name:value.Active!};
            }
            if (!Enum.IsDefined(value.GamingMode) || !ValidGamingExclusions(value.GamingExclusions))
                value = value with { GamingMode = GamingModePreference.Off, GamingExclusions = null };
            value.Validate(); return value;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or JsonException) { return new(); }
    }
    internal void Validate()
    {
        if (!Enum.IsDefined(GamingMode) || !ValidGamingExclusions(GamingExclusions))
            throw new ArgumentException("Use up to 32 game titles or executable names, at most 100 characters each.");
        MarkerBinding.Validate(); if (Presets?.Count > 40 || Active is null || Active.Length > 48) throw new ArgumentException("Keep at most 40 sharing presets.");
        foreach (var preset in Presets ?? []) { if (preset is null) throw new ArgumentException("Invalid preset."); preset.Validate(); }
        var names = AllPresets.Select(p => p.Name).ToArray(); if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length) throw new ArgumentException("Preset names must be unique.");
    }
    private static bool ValidGamingExclusions(string[]? entries) => entries is null ||
        entries.Length <= 32 && entries.All(entry => !string.IsNullOrWhiteSpace(entry) && entry.Length <= 100 &&
            !entry.Any(char.IsControl) && !entry.Contains(','));
    internal void Save(string directory)
    {
        Validate(); var path = Path.Combine(directory, "creator-tools.json");
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked preferences cannot be changed.");
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temporary, JsonSerializer.Serialize(this)); File.Move(temporary, path, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
