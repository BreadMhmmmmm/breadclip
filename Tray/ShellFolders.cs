using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

internal static class ShellFolders
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHParseDisplayName(string name, nint bindContext, out nint item, uint attributes, out uint found);
    [DllImport("shell32.dll", PreserveSig = true)]
    private static extern int SHOpenFolderAndSelectItems(nint folder, uint count, nint[]? items, uint flags);
    [DllImport("shell32.dll")]
    private static extern nint ILFindLastID(nint item);

    internal static string Resolve(string directory, string? clip) => clip is null
        ? WindowsStorage.ResolveDirectory(directory)
        : Path.GetDirectoryName(WindowsStorage.ResolveFile(clip)) ?? throw new IOException("The clip has no containing folder.");

    // Shell item IDs avoid Explorer argument parsing, AppData virtualization and
    // opening a generic/default Explorer location instead of the actual file.
    internal static string Open(string directory, string? clip = null)
    {
        var physicalFile = clip is null ? null : WindowsStorage.ResolveFile(clip);
        var folder = physicalFile is null ? WindowsStorage.ResolveDirectory(directory) : Path.GetDirectoryName(physicalFile)!;
        nint parent = 0, child = 0;
        try
        {
            Marshal.ThrowExceptionForHR(SHParseDisplayName(folder, 0, out parent, 0, out _));
            if (physicalFile is not null) Marshal.ThrowExceptionForHR(SHParseDisplayName(physicalFile, 0, out child, 0, out _));
            Marshal.ThrowExceptionForHR(SHOpenFolderAndSelectItems(parent, child == 0 ? 0u : 1u,
                child == 0 ? null : [ILFindLastID(child)], 0));
            return folder;
        }
        finally { if (child != 0) Marshal.FreeCoTaskMem(child); if (parent != 0) Marshal.FreeCoTaskMem(parent); }
    }
}
