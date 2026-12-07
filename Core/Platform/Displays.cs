using System.Runtime.InteropServices;

namespace InstantReplay.Poc.Platform;

internal sealed record Display(nint Handle, string Name, int Width, int Height, bool IsPrimary = false)
{
    public int RefreshRate { get; init; }
    public string FriendlyName {get;init;}="";
    // The number keeps two identical monitors distinguishable.
    internal string Label
    {
        get
        {
            var number = new string(Name.Where(char.IsAsciiDigit).ToArray());
            var model = string.IsNullOrWhiteSpace(FriendlyName) ? "" : $" · {FriendlyName}";
            return $"Display {number}".TrimEnd() + $"{model} · {Width}×{Height}";
        }
    }
}

internal static class Displays
{
    private delegate bool MonitorCallback(nint monitor, nint dc, nint rect, nint data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public uint Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorCallback callback, nint data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    private struct DisplayDevice
    {
        public uint Size;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Description;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Key;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string device,uint index,ref DisplayDevice info,uint flags);
    private static string MonitorName(string adapter)
    {
        var device=new DisplayDevice{Size=(uint)Marshal.SizeOf<DisplayDevice>()};
        if(!EnumDisplayDevices(adapter,0,ref device,0))return "";
        // GDI often returns only "Generic PnP Monitor". The EDID contains the
        // manufacturer's display name; capture identity remains the GDI name.
        var hardware=device.Id?.Split('\\').ElementAtOrDefault(1);
        if(hardware is not null)
        {
            try
            {
                using var model=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\DISPLAY\"+hardware);
                foreach(var instance in model?.GetSubKeyNames()??[])
                {
                    using var parameters=model!.OpenSubKey(instance+@"\Device Parameters");
                    if(parameters?.GetValue("EDID") is not byte[] edid||edid.Length<126)continue;
                    for(var offset=54;offset+18<=126;offset+=18)
                    {
                        if(edid[offset]!=0||edid[offset+1]!=0||edid[offset+3]!=0xfc)continue;
                        var name=System.Text.Encoding.ASCII.GetString(edid,offset+5,13).Trim('\0','\n','\r',' ');
                        if(name.Length>0)return name;
                    }
                }
            }
            catch(Exception error)when(error is System.Security.SecurityException or UnauthorizedAccessException or IOException){}
        }
        return device.Description;
    }
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateDC(string driver, string device, string? port, nint settings);
    [DllImport("gdi32.dll")] private static extern int GetDeviceCaps(nint dc, int index);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);

    private static int RefreshRate(string device)
    {
        var dc = CreateDC("DISPLAY", device, null, 0);
        if (dc == 0) return 0;
        try { return GetDeviceCaps(dc, 116); } // VREFRESH
        finally { DeleteDC(dc); }
    }

    public static IReadOnlyList<Display> Enumerate()
    {
        var result = new List<Display>();
        if (!EnumDisplayMonitors(0, 0, (handle, _, _, _) =>
        {
            var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>(), DeviceName = string.Empty };
            if (GetMonitorInfo(handle, ref info))
                result.Add(new Display(handle, info.DeviceName, info.Monitor.Right - info.Monitor.Left,
                    info.Monitor.Bottom - info.Monitor.Top, (info.Flags & 1) != 0){FriendlyName=MonitorName(info.DeviceName), RefreshRate=RefreshRate(info.DeviceName)});
            return true;
        }, 0))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Display enumeration failed.");
        return result;
    }
}
