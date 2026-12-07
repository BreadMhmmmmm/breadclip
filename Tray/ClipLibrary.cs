using Microsoft.VisualBasic.FileIO;
using System.Text.RegularExpressions;

namespace InstantReplay.Tray;

internal sealed record SavedClip(string Path, string Name, DateTime SavedAt, long Bytes, string Game = "", string? Executable = null)
{
    internal bool IsEdited => Name.StartsWith("Edit-", StringComparison.OrdinalIgnoreCase) || Name.StartsWith("Reel-", StringComparison.OrdinalIgnoreCase);
    internal bool IsShareCopy => Name.StartsWith("Share-", StringComparison.OrdinalIgnoreCase);
}

internal sealed record RecycledClips(int Count, bool Cancelled, IReadOnlyList<(string Path, Exception Error)> Failures);

internal sealed class ClipLibrary(string directory)
{
    public string DirectoryPath { get; } = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));

    // Notes rarely change, so a refresh only opens the ones whose size or time differ.
    private sealed record KnownNotes(long Length, DateTime Written, ClipNotes.Tag Tag);
    private readonly object _knownGate = new();
    private Dictionary<string, KnownNotes> _known = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<SavedClip> Read()
    {
        var clips = new List<SavedClip>(); var media = new List<FileInfo>();
        var sidecars = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
        // One listing supplies the size and time of every clip and its notes.
        foreach (var file in new DirectoryInfo(DirectoryPath).EnumerateFiles())
            if (file.Name.EndsWith(ClipNotes.Suffix, StringComparison.OrdinalIgnoreCase)) sidecars[file.Name] = file;
            else if (file.Name.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) && !file.Name.EndsWith(".partial.mp4", StringComparison.OrdinalIgnoreCase)) media.Add(file);
        Dictionary<string, KnownNotes> before; lock (_knownGate) before = _known;
        var after = new Dictionary<string, KnownNotes>(sidecars.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var file in media)
        {
            try
            {
                if ((file.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                var tag = ClipNotes.Tag.None;
                if (sidecars.TryGetValue(file.Name + ClipNotes.Suffix, out var sidecar))
                {
                    if (before.TryGetValue(sidecar.Name, out var known) && known.Length == sidecar.Length && known.Written == sidecar.LastWriteTimeUtc) { after[sidecar.Name] = known; tag = known.Tag; }
                    else if (ClipNotes.ReadTag(sidecar) is { } read) { after[sidecar.Name] = new(sidecar.Length, sidecar.LastWriteTimeUtc, read); tag = read; }
                    if (tag.Bytes != file.Length || tag.Written != file.LastWriteTimeUtc.Ticks) tag = ClipNotes.Tag.None;
                }
                clips.Add(new SavedClip(file.FullName,file.Name,file.LastWriteTime,file.Length,tag.Game,tag.Executable));
            }
            catch (FileNotFoundException) { } // Another save manager may remove a file during refresh.
        }
        lock (_knownGate) _known = after;
        return clips.OrderByDescending(clip => clip.SavedAt).ThenBy(clip => clip.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public string Rename(string path, string name)
    {
        path = ValidatePath(path);
        name = name.Trim();
        if (!name.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)) name += ".mp4";
        var stem = Path.GetFileNameWithoutExtension(name);
        if (string.IsNullOrWhiteSpace(stem) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            stem.EndsWith('.') || stem.EndsWith(' ') ||
            Regex.IsMatch(stem.Split('.')[0], @"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new ArgumentException("Choose a valid file name without folders or reserved Windows names.", nameof(name));
        var destination = Path.Combine(DirectoryPath, name);
        if (string.Equals(path, destination, StringComparison.Ordinal)) return path;
        var notes = ClipNotes.PathFor(path); var newNotes = ClipNotes.PathFor(destination);
        if (File.Exists(newNotes)) throw new IOException("Notes already exist for that file name.");
        File.Move(path, destination); // Never replace an existing clip.
        try { if (File.Exists(notes)) File.Move(notes, newNotes); }
        catch { File.Move(destination, path); throw; }
        return destination;
    }

    public void Recycle(string path) => RecycleCore(path, UIOption.AllDialogs);
    private void RecycleCore(string path, UIOption ui)
    {
        path = ValidatePath(path); FileSystem.DeleteFile(path, ui, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
        var notes = ClipNotes.PathFor(path);
        if (File.Exists(notes) && (File.GetAttributes(notes) & FileAttributes.ReparsePoint) == 0) FileSystem.DeleteFile(notes, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
    }

    internal async Task<RecycledClips> RecycleManyAsync(IEnumerable<string> paths)
    {
        // Validate the whole request before changing any file, and validate again
        // immediately before each shell operation in case the directory changed.
        var owned = paths.Distinct(StringComparer.OrdinalIgnoreCase).Select(ValidatePath).ToArray();
        var count = 0; var cancelled = false;
        var errors = new List<(string Path, Exception Error)>();
        foreach (var path in owned)
        {
            try
            {
                RecycleCore(path, UIOption.OnlyErrorDialogs);
                count++;
            }
            catch (OperationCanceledException) { cancelled = true; break; }
            catch (Exception error) { errors.Add((path, error)); }
            await Task.Yield();
        }
        return new RecycledClips(count, cancelled, errors);
    }

    public string ValidatePath(string path)
    {
        path = Path.GetFullPath(path);
        if (!string.Equals(Path.GetDirectoryName(path), DirectoryPath, StringComparison.OrdinalIgnoreCase) ||
            !Path.GetExtension(path).Equals(".mp4", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".partial.mp4", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a completed MP4 from the clips folder.", nameof(path));
        if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            throw new ArgumentException("Linked files and folders cannot be managed as clips.", nameof(path));
        return path;
    }
}
