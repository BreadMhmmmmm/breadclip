using Microsoft.Win32;

namespace InstantReplay.Tray;

internal static class WindowsStartup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "BreadClip";
    internal static string Executable => Path.Combine(AppContext.BaseDirectory,File.Exists(Path.Combine(AppContext.BaseDirectory,"Bread Clip.exe"))?"Bread Clip.exe":"InstantReplay.Tray.exe");
    internal static string Command(string executable, string dataDirectory)
    {
        if (!Path.IsPathFullyQualified(executable) || executable.Contains('"') || !(Path.GetFileName(executable).Equals("Bread Clip.exe",StringComparison.OrdinalIgnoreCase)||Path.GetFileName(executable).Equals("InstantReplay.Tray.exe", StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Choose an installed Bread Clip executable.");
        return $"\"{executable}\" --startup --data-directory \"{NormalDirectory(dataDirectory)}\"";
    }
    private static string NormalDirectory(string path)
    {
        if(!Path.IsPathFullyQualified(path)||path.Contains('"')||path.Any(char.IsControl))throw new ArgumentException("Choose an absolute app data folder.");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }
    internal static bool TryReadArguments(string[] args,out string? dataDirectory)
    {
        dataDirectory=null;
        if(args.SequenceEqual(new[]{"--startup"}))return true;
        if(args.Length!=3||args[0]!="--startup"||args[1]!="--data-directory")return false;
        try{dataDirectory=NormalDirectory(args[2]);return true;}catch(Exception error) when(error is ArgumentException or NotSupportedException or IOException){return false;}
    }
    internal static string EffectiveDataDirectory(string directory)
    {
        // A packaged launcher may virtualize individual files while leaving the
        // directory handle unredirected. Windows sign-in must reopen those files.
        foreach(var name in new[]{"settings.json","setup.json","recorder.jsonl"})
        { var file=Path.Combine(directory,name);if(File.Exists(file))return Path.GetDirectoryName(WindowsStorage.ResolveFile(file))!; }
        return WindowsStorage.ResolveDirectory(directory);
    }
    internal static bool IsEnabled(string dataDirectory)
    { using var key=Registry.CurrentUser.OpenSubKey(RunKey);return key?.GetValue(ValueName) is string value && value.Equals(Command(Executable,EffectiveDataDirectory(dataDirectory)),StringComparison.OrdinalIgnoreCase); }
    internal static void SetEnabled(bool enabled,string dataDirectory)
    {
        if (enabled && !File.Exists(Executable)) throw new IOException("Bread Clip's executable is missing. Restore this installation before enabling Windows startup.");
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        Write(key, enabled, Executable,EffectiveDataDirectory(dataDirectory));
    }
    internal static void Write(RegistryKey key, bool enabled, string executable,string dataDirectory)
    {
        var command = Command(executable,dataDirectory);
        if (enabled) key.SetValue(ValueName, command, RegistryValueKind.String);
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
        if (enabled ? key.GetValue(ValueName) as string != command : key.GetValue(ValueName) is not null)
            throw new IOException("Windows did not save the startup preference.");
    }
}
