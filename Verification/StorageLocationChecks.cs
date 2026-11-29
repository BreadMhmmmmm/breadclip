using InstantReplay.Poc.Diagnostics;
using InstantReplay.Tray;

internal static class StorageLocationChecks
{
    internal static void Preferences()
    {
        using var fixture = new Fixture();
        var path = Path.Combine(fixture.Root, "settings.json");
        var log = new JsonLog(TextWriter.Null);
        if (RecorderPreferences.LoadClipsDirectory(path, log) is not null) throw new InvalidDataException("Old settings did not retain the default folder.");
        var directory = ClipStorage.Prepare(Path.Combine(fixture.Root, "Clips with spaces é"));
        if (Directory.EnumerateFiles(directory).Any()) throw new InvalidDataException("Write validation left a probe behind.");
        RecorderPreferences.Save(path, 30, captureMicrophone: false, clipsDirectory: directory);
        RecorderPreferences.Save(path, 60);
        if (RecorderPreferences.LoadClipsDirectory(path, log) != directory || RecorderPreferences.LoadFrameRate(path, log) != 60 ||
            RecorderPreferences.LoadMicrophone(path, log)) throw new InvalidDataException("Another setting erased the selected save folder.");
        var before = File.ReadAllText(path);
        try { RecorderPreferences.Save(path, 60, clipsDirectory: "relative-folder"); throw new InvalidDataException("Relative save folder accepted."); }
        catch (ArgumentException) { }
        if (File.ReadAllText(path) != before || Directory.EnumerateFiles(fixture.Root, "*.partial").Any())
            throw new InvalidDataException("Rejected path changed settings or left a partial file.");
        var occupied = Path.Combine(fixture.Root, "existing-file"); File.WriteAllText(occupied, "keep");
        try { ClipStorage.Prepare(occupied); throw new InvalidDataException("A file was accepted as a clips directory."); }
        catch (IOException) { }
        if (File.ReadAllText(occupied) != "keep") throw new InvalidDataException("Directory validation changed existing content.");
        File.WriteAllText(path, "{\"frameRate\":60,\"clipsDirectory\":17}");
        if (RecorderPreferences.LoadClipsDirectory(path, log) is not null) throw new InvalidDataException("Malformed directory settings were accepted.");
    }
}
