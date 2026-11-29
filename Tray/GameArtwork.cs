using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace InstantReplay.Tray;

internal static class GameArtwork
{
    internal static Bitmap? Load(string executable)
    {
        try { return LoadCachedCover(executable)??LoadLocalIcon(executable); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        {
            return null;
        }
    }

    internal static Bitmap? LoadAppIcon(string executable)
    {
        var artwork=LoadLocalIcon(executable);
        if(artwork is not null)return artwork;
        using var icon=Icon.ExtractAssociatedIcon(executable);
        return icon?.ToBitmap();
    }

    private static Bitmap? LoadLocalIcon(string executable)
    {
        var directory=new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(executable))!);
        var stem=Path.GetFileNameWithoutExtension(executable);
        for(var level=0;level<4&&directory.Parent is not null;level++,directory=directory.Parent)
        {
            foreach(var relative in new[]{stem+".png","gameicon.png","icon.png","logo.png",Path.Combine("Assets","icon.png"),Path.Combine("Assets","logo.png"),Path.Combine("__Installer","icon.png")})
            {
                var path=Path.Combine(directory.FullName,relative);
                try
                {
                    if(!File.Exists(path))continue;
                    using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                    if(stream.Length>10_000_000)continue;
                    using var source=Image.FromStream(stream);
                    var scale=128d/Math.Max(source.Width,source.Height);
                    return new Bitmap(source,new Size(Math.Max(1,(int)(source.Width*scale)),Math.Max(1,(int)(source.Height*scale))));
                }
                catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException) { }
            }
            if(!new[]{"Win64","Win32","Binaries","Bin","x64"}.Contains(directory.Name,StringComparer.OrdinalIgnoreCase))break;
        }
        return null;
    }

    private static Bitmap? LoadCachedCover(string executable)
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(executable)!);
        while (directory.Parent is not null && !directory.Parent.Name.Equals("common", StringComparison.OrdinalIgnoreCase))
            directory = directory.Parent;
        if (directory.Parent?.Parent is not { } steamApps || !steamApps.Name.Equals("steamapps", StringComparison.OrdinalIgnoreCase))
            return null;

        foreach (var manifest in Directory.EnumerateFiles(steamApps.FullName, "appmanifest_*.acf"))
        {
            var text = File.ReadAllText(manifest);
            var install = Regex.Match(text, "\"installdir\"\\s+\"([^\"]+)\"").Groups[1].Value;
            if (!install.Equals(directory.Name, StringComparison.OrdinalIgnoreCase)) continue;
            var appId = Regex.Match(Path.GetFileName(manifest), @"^appmanifest_(\d+)\.acf$").Groups[1].Value;
            if (appId.Length == 0) return null;
            var steamRoot = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
            foreach (var root in new[] { steamRoot, steamApps.Parent?.FullName }.Where(root => !string.IsNullOrEmpty(root)).Distinct())
            {
                var cache = Path.Combine(root!, "appcache", "librarycache");
                foreach (var path in new[]
                {
                    Path.Combine(cache, appId, "icon.png"),
                    Path.Combine(cache, appId+"_icon.png"),
                    Path.Combine(cache, appId, "library_600x900.jpg"),
                    Path.Combine(cache, appId + "_library_600x900.jpg")
                })
                {
                    if (!File.Exists(path)) continue;
                    try
                    {
                        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        if (stream.Length > 10_000_000) continue;
                        using var source = Image.FromStream(stream);
                        return new Bitmap(source);
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException)
                    {
                        // A missing or damaged cache entry can fall back to the executable icon.
                    }
                }
            }
            return null;
        }
        return null;
    }
}
