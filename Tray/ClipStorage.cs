namespace InstantReplay.Tray;

internal static class ClipStorage
{
    internal static string Normalize(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory))
            throw new ArgumentException("Choose a folder with a full Windows path.", nameof(directory));
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
    }

    internal static string Prepare(string directory)
    {
        directory = Normalize(directory);
        Directory.CreateDirectory(directory);
        directory = WindowsStorage.ResolveDirectory(directory);
        var probe = Path.Combine(directory, $".bread-clip-write-{Guid.NewGuid():N}.tmp");
        using (var file = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
        { file.WriteByte(0); file.Flush(flushToDisk: true); }
        return directory;
    }
}
