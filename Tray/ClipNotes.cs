using System.Text.Json;

namespace InstantReplay.Tray;

internal sealed record ClipMarker(double Seconds, string Label = "Highlight");
internal sealed record ClipNotes(string Game = "", IReadOnlyList<ClipMarker>? Markers = null, long Bytes = 0, long Written = 0, string? Executable = null)
{
    internal const string Suffix = ".breadclip.json";
    internal static string PathFor(string clip) => clip + Suffix;
    // What the library lists. Bytes and Written say which video the notes belong to.
    internal sealed record Tag(string Game, string? Executable, long Bytes, long Written) { internal static readonly Tag None = new("", null, -1, 0); }
    // Null means the file could not be read just now, so the next refresh tries again.
    internal static Tag? ReadTag(FileInfo file)
    {
        try
        {
            if (file.Length > 131072 || (file.Attributes & FileAttributes.ReparsePoint) != 0) return Tag.None;
            var value = JsonSerializer.Deserialize<ClipNotes>(File.ReadAllText(file.FullName)) ?? new();
            value.Validate(); return new(value.Game, value.Executable, value.Bytes, value.Written);
        }
        catch (Exception error) when (error is JsonException or ArgumentException) { return Tag.None; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }
    internal static ClipNotes Read(string clip, FileInfo? media = null)
    {
        try
        {
            var file = new FileInfo(PathFor(clip)); if (!file.Exists || file.Length > 131072 || (file.Attributes & FileAttributes.ReparsePoint) != 0) return new();
            var value = JsonSerializer.Deserialize<ClipNotes>(File.ReadAllText(file.FullName)) ?? new();
            media ??= new FileInfo(clip);
            value.Validate(); return value.Bytes == media.Length && value.Written == media.LastWriteTimeUtc.Ticks ? value : new();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { return new(); }
    }
    internal void Validate()
    {
        if (Executable is { Length: > 1024 } || Executable?.Any(char.IsControl) == true || Game is null || Game.Length > 60 || Game.Any(char.IsControl) || Markers?.Count > 2048) throw new ArgumentException("Use a game tag up to 60 characters and at most 2,048 markers.");
        foreach (var marker in Markers ?? [])
            if (marker is null || !double.IsFinite(marker.Seconds) || marker.Seconds is < 0 or > 86400 || string.IsNullOrWhiteSpace(marker.Label) || marker.Label.Length > 80 || marker.Label.Any(char.IsControl))
                throw new ArgumentException("A highlight marker has an invalid time or label.");
    }
    internal void Write(string clip)
    {
        Validate(); var file = new FileInfo(clip);
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Choose a regular saved clip.");
        var path = PathFor(clip); if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked clip notes cannot be changed.");
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temporary, JsonSerializer.Serialize(this with { Bytes = file.Length, Written = file.LastWriteTimeUtc.Ticks })); File.Move(temporary, path, overwrite: true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
