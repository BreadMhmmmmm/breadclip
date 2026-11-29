using InstantReplay.Tray;

internal static class ClipLibraryChecks
{
    public static void PhysicalPaths()
    {
        using var fixture = new Fixture();
        var name = "path check é.mp4";
        File.WriteAllBytes(Path.Combine(fixture.Root, name), [7, 8, 9]);
        var physical = WindowsStorage.ResolveDirectory(fixture.Root);
        if (!Path.IsPathFullyQualified(physical) || physical.StartsWith(@"\\?\", StringComparison.Ordinal) ||
            !File.ReadAllBytes(Path.Combine(physical, name)).SequenceEqual(new byte[] { 7, 8, 9 }))
            throw new InvalidOperationException("The shell/media path does not resolve the existing library contents.");
        var file = WindowsStorage.ResolveFile(Path.Combine(fixture.Root, name));
        if (!Path.IsPathFullyQualified(file) || file.StartsWith(@"\\?\", StringComparison.Ordinal) ||
            !File.ReadAllBytes(file).SequenceEqual(new byte[] { 7, 8, 9 }))
            throw new InvalidOperationException("The external file path does not resolve the existing file contents.");
        Expect<FileNotFoundException>(() => WindowsStorage.ResolveFile(Path.Combine(fixture.Root, "missing.mp4")));
        try { WindowsStorage.ResolveDirectory(Path.Combine(fixture.Root, "missing")); }
        catch (System.ComponentModel.Win32Exception) { return; }
        throw new InvalidOperationException("Resolving a missing directory did not preserve its Windows error.");
    }

    public static void Listing()
    {
        using var fixture = new Fixture();
        var library = new ClipLibrary(fixture.Child("clips"));
        var older = Path.Combine(library.DirectoryPath, "older.mp4");
        var newer = Path.Combine(library.DirectoryPath, "Share-newer.mp4");
        File.WriteAllBytes(older, [1, 2, 3]);
        File.WriteAllBytes(newer, [4, 5]);
        File.SetLastWriteTimeUtc(older, DateTime.UtcNow.AddDays(-1));
        File.WriteAllText(Path.Combine(library.DirectoryPath, "writing.partial.mp4"), "incomplete");
        File.WriteAllText(Path.Combine(library.DirectoryPath, "notes.txt"), "not a video");
        var clips = library.Read();
        if (clips.Count != 2 || clips[0].Path != newer || clips[1].Path != older || clips[0].Bytes != 2 || clips[1].Bytes != 3)
            throw new InvalidOperationException("Clip listing included temporary files or lost metadata/newest-first ordering.");
        if (!clips[0].IsShareCopy || clips[0].IsEdited || clips[1].IsShareCopy ||
            !ClipGallery.ClipTitle(clips[0]).StartsWith("Share copy", StringComparison.Ordinal))
            throw new InvalidOperationException("Share copies lost their display identity or changed the library's edited filter.");
    }

    public static void Renaming()
    {
        using var fixture = new Fixture();
        var library = new ClipLibrary(fixture.Child("clips"));
        var original = Path.Combine(library.DirectoryPath, "original.mp4");
        File.WriteAllBytes(original, [1, 2, 3]);
        var renamed = library.Rename(original, "My goal");
        if (File.Exists(original) || Path.GetFileName(renamed) != "My goal.mp4" || !File.ReadAllBytes(renamed).SequenceEqual(new byte[] { 1, 2, 3 }))
            throw new InvalidOperationException("Rename lost clip contents or did not preserve the MP4 extension.");
        var existing = Path.Combine(library.DirectoryPath, "existing.mp4");
        File.WriteAllBytes(existing, [9]);
        Expect<IOException>(() => library.Rename(renamed, "existing.mp4"));
        if (!File.ReadAllBytes(existing).SequenceEqual(new byte[] { 9 }) || !File.Exists(renamed))
            throw new InvalidOperationException("Rename collision changed a saved clip.");
    }

    public static void Bounds()
    {
        using var fixture = new Fixture();
        var library = new ClipLibrary(fixture.Child("clips"));
        var clip = Path.Combine(library.DirectoryPath, "owned.mp4");
        var outside = Path.Combine(fixture.Root, "outside.mp4");
        var partial = Path.Combine(library.DirectoryPath, "writing.partial.mp4");
        File.WriteAllBytes(clip, [1]);
        File.WriteAllBytes(outside, [2]);
        File.WriteAllBytes(partial, [3]);
        Expect<ArgumentException>(() => library.Recycle(outside));
        Expect<ArgumentException>(() => library.Recycle(partial));
        Expect<ArgumentException>(() => library.Rename(outside, "changed"));
        foreach (var invalid in new[] { "", "../escape", "nested/escape", "CON", "nul.mp4", "COM1", "bad:name", "trailing.", "space .mp4" })
            Expect<ArgumentException>(() => library.Rename(clip, invalid));
        if (!File.Exists(clip) || !File.Exists(outside) || !File.Exists(partial))
            throw new InvalidOperationException("Rejected clip operations changed files.");
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
