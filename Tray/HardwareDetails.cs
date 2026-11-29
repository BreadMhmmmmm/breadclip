using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

internal static class HardwareDetails
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettingsEx(string device, int mode, nint settings, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetSystemFirmwareTable(uint provider, uint table, byte[]? buffer, uint size);

    internal static (string RamType, string Board, string Power, string Monitors) Read()
    {
        const uint provider = 0x52534D42; // RSMB, the Windows raw SMBIOS provider.
        var types = new List<string>();
        var boards = new List<string>();
        var power = new List<string>();
        var length = GetSystemFirmwareTable(provider, 0, null, 0);
        if (length is >= 8 and <= 16_777_216)
        {
            var data = new byte[length];
            if (GetSystemFirmwareTable(provider, 0, data, length) == length)
            {
                var end = (int)Math.Min(length, 8L + BitConverter.ToUInt32(data, 4));
                for (var offset = 8; offset + 4 <= end;)
                {
                    var type = data[offset];
                    var size = data[offset + 1];
                    if (size < 4 || offset + size > end) break;
                    var strings = new List<string>();
                    var next = offset + size;
                    while (next < end && data[next] != 0)
                    {
                        var start = next;
                        while (next < end && data[next] != 0) next++;
                        if (next == end) break;
                        strings.Add(System.Text.Encoding.ASCII.GetString(data, start, next - start).Trim());
                        next++;
                    }
                    string Text(int field)
                    {
                        var index = field < size ? data[offset + field] : 0;
                        return index > 0 && index <= strings.Count ? strings[index - 1] : "";
                    }
                    if (type == 2 && size >= 6) boards.Add(string.Join(" ", new[] { Text(4), Text(5) }.Where(value => value.Length > 0)));
                    if (type == 17 && size >= 19 && BitConverter.ToUInt16(data, offset + 12) != 0)
                        types.Add(MemoryType(data[offset + 18].ToString()));
                    if (type == 39 && size >= 14)
                    {
                        var watts = BitConverter.ToUInt16(data, offset + 12);
                        if (watts is > 0 and < 0x8000) power.Add($"{watts} W");
                    }
                    if (type == 127) break;
                    // No strings uses two zero bytes; populated strings leave one terminator.
                    offset = strings.Count == 0 ? next + 2 : next + 1;
                }
            }
        }
        return (string.Join(" / ", types.Distinct().DefaultIfEmpty("Type not reported")),
            string.Join(" + ", boards.Where(value => value.Length > 0).DefaultIfEmpty("Not reported")),
            string.Join(" + ", power), ReadMonitors());
    }

    internal static string MemoryType(string code) => code switch
    {
        "20" => "DDR", "21" => "DDR2", "24" => "DDR3", "26" => "DDR4",
        "27" => "LPDDR", "28" => "LPDDR2", "29" => "LPDDR3", "30" => "LPDDR4",
        "34" => "DDR5", "35" => "LPDDR5", _ => "Type not reported"
    };

    private static string ReadMonitors()
    {
        var values = new List<string>();
        var mode = Marshal.AllocHGlobal(220);
        try
        {
            foreach (var screen in Screen.AllScreens)
            {
                Marshal.Copy(new byte[220], 0, mode, 220);
                Marshal.WriteInt16(mode, 68, 220);
                var valid = EnumDisplaySettingsEx(screen.DeviceName, -1, mode, 0);
                var hz = valid ? Marshal.ReadInt32(mode, 184) : 0;
                values.Add($"{screen.DeviceName.Replace(@"\\.\", "")} · {screen.Bounds.Width} × {screen.Bounds.Height} · {(hz > 1 ? hz + " Hz" : "Refresh not reported")}");
            }
        }
        finally { Marshal.FreeHGlobal(mode); }
        return string.Join(Environment.NewLine, values.DefaultIfEmpty("Not reported"));
    }

}
