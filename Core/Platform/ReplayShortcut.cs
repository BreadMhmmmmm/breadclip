using System.Runtime.InteropServices;
using System.Text;

namespace InstantReplay.Poc.Platform;

internal sealed record ReplayShortcut(uint Key, uint Modifiers)
{
    internal static ReplayShortcut Default { get; } = new(0x53, 1);
    internal uint KeyModifier => Key switch
    {
        0x10 or 0xA0 or 0xA1 => 4,
        0x11 or 0xA2 or 0xA3 => 2,
        0x12 or 0xA4 or 0xA5 => 1,
        0x5B or 0x5C => 8,
        _ => 0
    };
    internal ReplayShortcut Validate()
    {
        if ((Modifiers & ~7u) != 0 || Key is < 0x08 or > 0xFE)
            throw new ArgumentException("Press a keyboard key, on its own or with Ctrl, Alt or Shift.");
        return this;
    }
    internal string Name => string.Join("+", new[] { (Modifiers & 2) != 0 ? "Ctrl" : null,
        (Modifiers & 1) != 0 ? "Alt" : null, (Modifiers & 4) != 0 ? "Shift" : null, KeyName() }.Where(value => value is not null));
    private string KeyName()
    {
        if(Key is >=0x70 and <=0x87)return $"F{Key-0x6F}";
        if(Key is >=0x30 and <=0x39 or >=0x41 and <=0x5A)return ((char)Key).ToString();
        var scan=MapVirtualKeyW(Key,0);
        var extended=Key is >=0x21 and <=0x2E or 0x6F or 0x90 or 0xA3 or 0xA5;
        var text=new StringBuilder(64);
        return GetKeyNameTextW((int)(scan<<16)|(extended?1<<24:0),text,text.Capacity)>0?text.ToString():$"Key {Key:X2}";
    }
    [DllImport("user32.dll")] private static extern uint MapVirtualKeyW(uint key,uint type);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetKeyNameTextW(int code,StringBuilder text,int size);
}
