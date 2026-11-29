using System.Buffers.Binary;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;
using InstantReplay.Tray;

internal static class CreatorChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidDataException(message); }
    internal static void Timing()
    {
        var edit = new VideoEdit(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(9), new(.1, .2, .9, .8),
            Zooms: [new(0, 1), new(3, 4, 1, 0), new(8, 1)], Speeds: [new(2, 4, .5), new(6, 8, 2)]);
        edit.Validate(TimeSpan.FromSeconds(10), 1920, 1080);
        Require(Math.Abs(edit.OutputSeconds - 9) < .000001, "Speed sections have wrong duration");
        var captions = LocalCaptionService.Retime([new(.5,1.5,"A","Trim edge"), new(2,4,"B","Slow section"), new(9.1,10,"C","Excluded")], edit);
        Require(captions.Count == 2 && captions[0].Start == 0 && captions[0].End == .5 && captions[1].Start == 1 && captions[1].End == 5 && captions[1].Speaker == "B", "Caption timing ignored trim/speed or lost speaker labels");
        for (double t = 1; t <= 9; t += .017)
        {
            Require(Math.Abs(edit.SourceAt(edit.OutputAt(t)) - t) < .000001, "Source/output mapping is not reversible");
            var crop = edit.CropAt(t); Require(crop.Left >= edit.Crop.Left && crop.Right <= edit.Crop.Right && crop.Top >= edit.Crop.Top && crop.Bottom <= edit.Crop.Bottom, "Timed zoom escaped base crop");
        }
        foreach (var bad in new[] { edit with { Speeds = [new(1, 3, .5), new(2, 4, .5)] }, edit with { Zooms = [new(2, 1), new(2, 2)] },
            edit with { Speeds = [new(2, 3, 0)] }, edit with { Zooms = [new(double.NaN, 1)] }, edit with { Zooms = [null!] }, edit with { Speeds = [null!] } })
        { try { bad.Validate(TimeSpan.FromSeconds(10), 1920, 1080); throw new InvalidDataException("Invalid timed edits accepted"); } catch (ArgumentException) { } }
    }
    internal static void Audio()
    {
        static byte[] Constant(int frames, short value)
        { var bytes = new byte[frames * 4]; for (var i = 0; i < frames * 2; i++) BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i * 2), value); return bytes; }
        static double End(byte[] bytes) => Enumerable.Range(bytes.Length / 4 - 100, 100).Average(i => (double)BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(i * 4)));
        ClipAudioTrack[] tracks = [new(0, "Gameplay / apps"), new(1, "Microphone")];
        var game = Constant(48000, 10000); var voice = Constant(48000, 5000); var silence = Constant(48000, 0);
        var processor = new ClipAudioProcessor();
        Require(Math.Abs(End(processor.Mix([game, silence], [1, 1], tracks, 1, new(true))) - 10000) < 2, "Ducking lowered game without speech");
        Require(Math.Abs(End(processor.Mix([game, voice], [1, 1], tracks, 1, new(true))) - 8000) < 5, "Ducking changed voice or missed game");
        processor.Mix([game, silence], [1, 1], tracks, 1, new(true));
        Require(End(processor.Mix([game, silence], [1, 1], tracks, 1, new(true))) > 9950, "Ducking did not release");
        var limited = processor.Mix([game, voice], [2, 2], tracks, 2, new(Limiter: true));
        Require(Enumerable.Range(0, limited.Length / 2).Max(i => Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(limited.AsSpan(i * 2)))) <= 31129, "Limiter clipped the mix");
        processor.Reset(); Require(Math.Abs(End(processor.Mix([game, voice], [1, 1], tracks, 1, new())) - 15000) < 2, "Disabled effects changed samples");
    }
    internal static void NotesAndPresets()
    {
        using var fixture = new Fixture(); var clip = Path.Combine(fixture.Root, "clip.mp4"); File.WriteAllBytes(clip, [1,2,3]);
        new ClipNotes("Test game", [new(1.25)]).Write(clip); Require(ClipNotes.Read(clip).Game == "Test game", "Clip notes did not round-trip");
        File.WriteAllText(ClipNotes.PathFor(clip), "{\"Markers\":[null]}"); Require(ClipNotes.Read(clip).Game == "", "Corrupt marker crashed notes");
        new ClipNotes("Test game").Write(clip); File.AppendAllText(clip, "changed"); Require(ClipNotes.Read(clip).Game == "", "Stale sidecar attached to changed media");
        var preset = new SharingPreset("Voice first", Sources: new() { ["Microphone"] = .5 }, Processing: new(true, .2, true));
        new CreatorSettings(Presets: [preset], Active: preset.Name).Save(fixture.Root);
        Require(CreatorSettings.Load(fixture.Root).ActivePreset.Processing == preset.Processing, "Sharing presets lost effects");
        foreach (var json in new[] { "{\"Active\":null}", "{\"Presets\":[null]}", "{\"Presets\":[{\"Name\":\"Discord free\"}]}" })
        { File.WriteAllText(Path.Combine(fixture.Root, "creator-tools.json"), json); Require(CreatorSettings.Load(fixture.Root).Presets is null, "Corrupt settings accepted"); }
        var native=new SharingPreset("My original",2,20,false,Native:true);
        new CreatorSettings(Presets:[native],Active:native.Name).Save(fixture.Root);
        Require(CreatorSettings.Load(fixture.Root).ActivePreset.Native,"Native preset option was not persisted");
        File.WriteAllText(Path.Combine(fixture.Root,"creator-tools.json"),"{\"Presets\":[{\"Name\":\"Native\",\"Master\":0.5}],\"Active\":\"Native\"}");
        var migrated=CreatorSettings.Load(fixture.Root);Require(migrated.ActivePreset.Name=="Native (saved)"&&migrated.ActivePreset.Master==.5&&migrated.AllPresets.Any(p=>p.Name=="Native"&&p.Native),"Adding Native discarded the existing user preset");
        var library = new ClipLibrary(fixture.Root); new ClipNotes("Game").Write(clip); var renamed = library.Rename(clip, "new");
        Require(!File.Exists(ClipNotes.PathFor(clip)) && ClipNotes.Read(renamed).Game == "Game", "Rename lost notes");
    }
}
