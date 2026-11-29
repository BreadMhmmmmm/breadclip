using System.Text.Json;

namespace InstantReplay.Tray;

// Separate from recording preferences so an interrupted setup cannot be mistaken
// for an existing user's upgrade after its settings file has been written.
internal static class FirstRunState
{
    internal const string FileName = "setup.json";
    internal sealed record Draft(int Step, string? Display, int Quality, int Fps, int Seconds, bool Microphone,
        string? Input, string Folder, uint Key, uint Modifiers, bool Record, string[]? Displays = null, string? Theme = null, bool Redesigned = false, int FlowVersion = 0, bool? StartWithWindows = null);
    private sealed record State(int Version, bool Completed, bool RecordOnLaunch, Draft? Progress = null, bool TourPending = false);
    private static State? Read(string directory)
    {
        var path = Path.Combine(directory, FileName);
        if (!File.Exists(path)) return null;
        try
        {
            if (new FileInfo(path).Length > 16384) return new(1, false, false);
            var value = JsonSerializer.Deserialize<State>(File.ReadAllText(path));
            return value is { Version: 1 } ? value : new(1, false, false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        { return new(1, false, false); }
    }
    internal static bool NeedsSetup(string directory) => Read(directory) is { } state
        ? !state.Completed : !File.Exists(Path.Combine(directory, "settings.json"));
    internal static bool RecordOnLaunch(string directory) => Read(directory) is { Completed: true } state
        ? state.RecordOnLaunch : !NeedsSetup(directory); // Preserve existing users' startup behavior.
    internal static bool Begin(string directory)
    {
        if (Read(directory) is { Completed: false }) return false;
        Write(directory, new(1, false, false));
        return true;
    }
    internal static Draft? LoadDraft(string directory) => Read(directory) is { Completed: false } state ? state.Progress : null;
    internal static void SaveDraft(string directory, Draft draft) => Write(directory, new(1, false, false, draft));
    internal static bool IsTourPending(string directory) => Read(directory) is { Completed: true, TourPending: true };
    internal static void Complete(string directory, bool recordOnLaunch, bool? tourPending = null) =>
        Write(directory, new(1, true, recordOnLaunch, TourPending: tourPending ?? IsTourPending(directory)));
    internal static void CompleteTour(string directory)
    {
        if (Read(directory) is { Completed: true, TourPending: true } state)
            Write(directory, state with { TourPending = false });
    }
    private static void Write(string directory, State state)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, FileName); var temporary = path + $".{Guid.NewGuid():N}.tmp";
        try { File.WriteAllText(temporary, JsonSerializer.Serialize(state)); File.Move(temporary, path, overwrite: true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
