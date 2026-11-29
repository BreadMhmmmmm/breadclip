using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

// Openly licensed Inter is private to this process; nothing is installed in Windows.
// Regular and Bold are shared for the application lifetime, like SystemFonts.
internal static class UiFonts
{
    private static readonly PrivateFontCollection Faces = Load();
    internal static readonly FontFamily Family = Faces.Families.First(face => face.Name == "Inter");
    internal static readonly Font Default = new(Family, PixelsAt100Percent(10), FontStyle.Regular, GraphicsUnit.Pixel);
    private static readonly Dictionary<(string Family, float Pixels, FontStyle Style), Font> ThemeFaces = [];
    internal static readonly string[] Options = ["Theme default", "Inter", "Segoe UI", "Bahnschrift", "Verdana", "Georgia", "Arial", "Calibri", "Cambria", "Consolas", "Segoe UI Variable", "Tahoma", "Trebuchet MS"];
    internal static string StyleFamily { get; set; } = "Inter";
    internal static float PixelsAt100Percent(float points) => points * (96f / 72f);

    internal static Font? Present(Font? font)
    {
        if (font is null || !Options.Contains(font.Name)) return font;
        if (font.Name == StyleFamily && font.Unit == GraphicsUnit.Pixel) return font;
        var pixels = font.Unit == GraphicsUnit.Pixel ? font.Size : PixelsAt100Percent(font.SizeInPoints);
        var key = (Family: StyleFamily, Pixels: pixels, Style: font.Style);
        if (!ThemeFaces.TryGetValue(key, out var face))
        {
            face = StyleFamily == "Inter" ? new Font(Family, pixels, font.Style, GraphicsUnit.Pixel)
                : new Font(StyleFamily, pixels, font.Style, GraphicsUnit.Pixel);
            ThemeFaces.Add(key, face);
        }
        return face;
    }

    [DllImport("gdi32.dll", CharSet=CharSet.Unicode)]
    private static extern int AddFontResourceExW(string path, uint flags, nint reserved);
    private static PrivateFontCollection Load()
    {
        var fonts = new PrivateFontCollection();
        foreach(var name in new[]{"Inter-Regular.ttf","Inter-Bold.ttf"})
        {
            var path=Path.Combine(AppContext.BaseDirectory,"Fonts",name);
            if(!File.Exists(path))throw new FileNotFoundException("Application font is missing. Restore the complete portable build.",path);
            if(AddFontResourceExW(path,0x10,0)==0)throw new InvalidOperationException("Could not load the application font.");
            fonts.AddFontFile(path);
        }
        return fonts;
    }
}
