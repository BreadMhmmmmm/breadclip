using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace InstantReplay.Tray;

internal static class WindowsStorage
{
    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle OpenDirectory(string path, uint access, uint share,
        nint security, uint disposition, uint flags, nint template);

    [DllImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPath(SafeFileHandle handle, StringBuilder path, uint length, uint flags);

    // Packaged launchers can redirect AppData without changing the path returned by
    // GetFolderPath. External shell/media components need the physical directory.
    internal static string ResolveDirectory(string directory)
    {
        using var handle = OpenDirectory(Path.GetFullPath(directory), 0, 7, 0, 3, 0x02000000, 0);
        if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
        return ResolvePath(handle);
    }

    // A directory may be unredirected while individual files are virtualized.
    // Resolve the opened file itself before passing its name to another app.
    internal static string ResolveFile(string path)
    {
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return ResolvePath(handle);
    }

    private static string ResolvePath(SafeFileHandle handle)
    {
        var buffer = new StringBuilder(512);
        var length = GetFinalPath(handle, buffer, (uint)buffer.Capacity, 0);
        if (length == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        if (length >= buffer.Capacity)
        {
            buffer.Capacity = checked((int)length + 1);
            length = GetFinalPath(handle, buffer, (uint)buffer.Capacity, 0);
            if (length == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
            if (length >= buffer.Capacity) throw new IOException("The storage path changed while resolving it.");
        }
        var path = buffer.ToString();
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) return @"\\" + path[8..];
        return path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..] : path;
    }
}
