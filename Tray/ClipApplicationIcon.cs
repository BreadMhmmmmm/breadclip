using Microsoft.Win32;

namespace InstantReplay.Tray;

internal static class ClipApplicationIcon
{
    internal static Bitmap? Load(SavedClip clip)
    {
        return Load(clip.Game, clip.Executable);
    }

    internal static Bitmap? Load(string game, string? executable)
    {
        if(game.Equals("Bread Clip",StringComparison.OrdinalIgnoreCase) ||
            game.Equals("InstantReplay.Tray",StringComparison.OrdinalIgnoreCase))
        {
            using var brand=AppBrand.CreateWindowIcon();
            return brand.ToBitmap();
        }

        try
        {
            if(!IsLocalExecutable(executable)&&game.Equals("For Honor",StringComparison.OrdinalIgnoreCase))
                executable=FindForHonor();
            if (!IsLocalExecutable(executable)) executable = FindEaFootball(game);
            if(!IsLocalExecutable(executable)&&game!="Desktop")
            {
                foreach(var process in System.Diagnostics.Process.GetProcessesByName(game.Equals("Mouse without Borders", StringComparison.OrdinalIgnoreCase) ? "MouseWithoutBorders" : game.Replace(" ","")))
                {
                    using(process)
                    {
                        if(IsLocalExecutable(executable))continue;
                        executable=process.MainModule?.FileName;
                    }
                }
            }
            if(!IsLocalExecutable(executable))return null;
            return GameArtwork.LoadAppIcon(executable!);
        }
        catch(Exception error) when(error is IOException or ArgumentException or UnauthorizedAccessException or
            System.ComponentModel.Win32Exception or System.Runtime.InteropServices.ExternalException or System.Security.SecurityException)
        { return null; }
    }

    private static bool IsLocalExecutable(string? path) => path is {Length:>=7} &&
        char.IsAsciiLetter(path[0])&&path[1]==':'&&Path.IsPathFullyQualified(path)&&
        Path.GetExtension(path).Equals(".exe",StringComparison.OrdinalIgnoreCase)&&File.Exists(path);

    private static string? FindEaFootball(string game)
    {
        var match = System.Text.RegularExpressions.Regex.Match(game, @"^(?:EA\s*(?:SPORTS\s*)?)?FC\s*(\d{2})$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        if (!match.Success) return null;
        var version = match.Groups[1].Value;
        var title = $"EA SPORTS FC {version}";
        var executable = $"FC{version}.exe";
        using var registration = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\EA Sports\{title}");
        if (registration?.GetValue("Install Dir") is string install)
        {
            var candidate = Path.Combine(install, executable);
            if (IsLocalExecutable(candidate)) return candidate;
        }
        foreach (var drive in DriveInfo.GetDrives().Where(drive => drive.DriveType == DriveType.Fixed))
            foreach (var folder in new[] { "", "EA Games", @"Program Files\EA Games", @"SteamLibrary\steamapps\common" })
            {
                var candidate = Path.Combine(drive.RootDirectory.FullName, folder, title, executable);
                if (IsLocalExecutable(candidate)) return candidate;
            }
        return null;
    }

    private static string? FindForHonor()
    {
        using var installs=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs");
        if(installs is null)return null;
        foreach(var id in installs.GetSubKeyNames())
        {
            using var entry=installs.OpenSubKey(id);
            if(entry?.GetValue("InstallDir") is not string directory)continue;
            var executable=Path.Combine(directory,"forhonor.exe");
            if(IsLocalExecutable(executable))return executable;
        }
        return null;
    }
}
