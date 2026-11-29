using System.Text.Json;
using System.Text.Json.Serialization;

namespace InstantReplay.Tray;

internal enum UpdateChannel { Preview, Stable }

internal enum UpdateUiState { UpToDate, Checking, Available, Downloading, ReadyToInstall, Installing, Updated, Failed }

internal sealed record UpdatePreferences
{
    public bool CheckAutomatically { get; init; } = true;
    public bool AutoDownload { get; init; }
    public bool PauseDuringGameplay { get; init; } = true;
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public UpdateChannel Channel { get; init; } = UpdateChannel.Preview;
    public string? CachedEtag { get; init; }
    public DateTimeOffset? LastCheckedUtc { get; init; }

    private static string FilePath(string appDirectory) => Path.Combine(appDirectory, "update-settings.json");
    private static string LegacyDisablePath(string appDirectory) => Path.Combine(appDirectory, "updates-disabled");

    internal static UpdatePreferences Load(string appDirectory)
    {
        var path = FilePath(appDirectory);
        var legacyDisabled = File.Exists(LegacyDisablePath(appDirectory));
        if (!File.Exists(path))
            return new UpdatePreferences { CheckAutomatically = !legacyDisabled };
        try
        {
            var loaded = JsonSerializer.Deserialize<UpdatePreferences>(File.ReadAllText(path)) ?? new UpdatePreferences();
            return legacyDisabled ? loaded with { CheckAutomatically = false } : loaded;
        }
        catch { return new UpdatePreferences { CheckAutomatically = !legacyDisabled }; }
    }

    internal void Save(string appDirectory)
    {
        Directory.CreateDirectory(appDirectory);
        var path = FilePath(appDirectory);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        try
        {
            File.WriteAllText(temp, json);
            File.Move(temp, path, overwrite: true);
            var legacy = LegacyDisablePath(appDirectory);
            if (CheckAutomatically && File.Exists(legacy)) File.Delete(legacy);
            else if (!CheckAutomatically && !File.Exists(legacy)) File.WriteAllText(legacy, "");
        }
        finally { try { if (File.Exists(temp)) File.Delete(temp); } catch { } }
    }
}

internal sealed record UpdateInstallResult(string Status, string Version, string Message, DateTimeOffset TimestampUtc, string? RollbackPath = null)
{
    private static string JsonPath(string appDirectory) => Path.Combine(appDirectory, "update-result.json");
    private static string LegacyPath(string appDirectory) => Path.Combine(appDirectory, "update-result.txt");

    internal static UpdateInstallResult? Load(string appDirectory)
    {
        var jsonPath = JsonPath(appDirectory);
        if (File.Exists(jsonPath))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<UpdateInstallResult>(File.ReadAllText(jsonPath),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (parsed is not null) return parsed;
            }
            catch { }
        }
        var legacy = LegacyPath(appDirectory);
        if (File.Exists(legacy))
        {
            try
            {
                var text = File.ReadAllText(legacy).Trim();
                if (text.Length > 0)
                {
                    var failed = text.StartsWith("FAILED:", StringComparison.OrdinalIgnoreCase);
                    return new UpdateInstallResult(failed ? "failed" : "succeeded", "", text, File.GetLastWriteTimeUtc(legacy));
                }
            }
            catch { }
        }
        return null;
    }

    internal static void Clear(string appDirectory)
    {
        try { if (File.Exists(JsonPath(appDirectory))) File.Delete(JsonPath(appDirectory)); } catch { }
        try { if (File.Exists(LegacyPath(appDirectory))) File.Delete(LegacyPath(appDirectory)); } catch { }
    }
}
