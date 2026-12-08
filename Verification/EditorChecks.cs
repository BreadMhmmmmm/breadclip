using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Tray;

internal static class EditorChecks
{
    internal static void Validation()
    {
        var duration = TimeSpan.FromSeconds(10);
        foreach (var edit in new[] {
            new VideoEdit(TimeSpan.FromSeconds(-1), duration, new()),
            new VideoEdit(TimeSpan.Zero, TimeSpan.FromSeconds(11), new()),
            new VideoEdit(duration, TimeSpan.FromSeconds(2), new()),
            new VideoEdit(TimeSpan.Zero, duration, new VideoCrop(.8, 0, .2, 1)),
            new VideoEdit(TimeSpan.Zero, duration, new VideoCrop(double.NaN, 0, 1, 1)),
            new VideoEdit(TimeSpan.Zero, duration, new VideoCrop(0, 0, .001, 1)),
            new VideoEdit(TimeSpan.Zero, duration, new(), double.NaN) })
        {
            try { edit.Validate(duration, 1920, 1080); }
            catch (ArgumentException) { continue; }
            throw new InvalidDataException("Invalid trim/crop/volume was accepted.");
        }
        var crop = new VideoCrop(.101, .201, .799, .899).Pixels(1920, 1080);
        if ((crop.Left | crop.Top | crop.Right | crop.Bottom) % 2 != 0) throw new InvalidDataException("H.264 crop edges were not chroma-aligned.");
        var slightlyOver = new VideoEdit(TimeSpan.Zero, TimeSpan.FromSeconds(10.0005), new(),
            Zooms: [new ZoomKeyframe(10.0005, 1.5)],
            Speeds: [new SpeedSection(2, 10.0005, 0.5)],
            ZoomRanges: [new ZoomSection(1, 10.0005, 1.5)],
            Filters: [new FilterSection(0, 10.0005, VideoFilter.Vivid)]);
        slightlyOver.Validate(duration, 1920, 1080);
    }
    internal static void Quality()
    {
        using var fixture = new Fixture(); var path = Path.Combine(fixture.Root, "settings.json");
        var log = new JsonLog(TextWriter.Null);
        foreach (var quality in Enum.GetValues<RecordingQuality>())
        {
            RecorderPreferences.Save(path, 60, quality: quality);
            RecorderPreferences.Save(path, Math.Min(144, quality.MaximumFrameRate()));
            if (RecorderPreferences.LoadQuality(path, log) != quality) throw new InvalidDataException("FPS changes lost the saved quality preset.");
            foreach(var fps in InstantReplay.Poc.VideoFrameRate.Presets.Where(fps=>fps<=quality.MaximumFrameRate()))
            {
                var expected=(uint)Math.Round(quality.Profile().Bitrate*(fps/60d));
                if(quality.BitrateFor(fps)!=expected)throw new InvalidDataException($"{quality} at {fps} FPS reduced the video data per frame.");
                var estimated=RecorderWindow.EstimatedReplayBytes(quality,fps,180,0);
                if(estimated!=(long)Math.Ceiling(expected/8d*180*1.01))throw new InvalidDataException("Replay estimate differs from the encoder bitrate.");
            }
            var profile = quality.Profile();
            if (profile.Bitrate == 0 || profile.Width > 3840 || profile.Height > 2160) throw new InvalidDataException("Invalid encoding profile.");
        }
        if (RecordingQuality.Uhd.Profile() != (3840, 2160, 50_000_000u) || RecordingQuality.Uhd.MaximumFrameRate() != 60)
            throw new InvalidDataException("4K dimensions/bitrate/FPS cap changed.");
        var validUhd = File.ReadAllText(path);
        var rateRejected = false;
        try { RecorderPreferences.Save(path, 240); }
        catch (ArgumentException) { rateRejected = true; }
        if (!rateRejected || File.ReadAllText(path) != validUhd) throw new InvalidDataException("Unsupported 4K/240 FPS overwrote valid settings.");
        foreach (var unsupported in new[] { 120, 144, 240 })
        {
            try { RecordingQuality.Uhd.ValidateFrameRate(unsupported); }
            catch (ArgumentOutOfRangeException) { continue; }
            throw new InvalidDataException("4K accepted an unsupported frame rate.");
        }
        File.WriteAllText(path, "{\"frameRate\":30}");
        if (RecorderPreferences.LoadQuality(path, log) != RecordingQuality.Balanced) throw new InvalidDataException("Older settings lost their default quality.");
        var before = File.ReadAllText(path); var rejected = false;
        try { RecorderPreferences.Save(path, 30, quality: (RecordingQuality)99); }
        catch (ArgumentException) { rejected = true; }
        if (!rejected || before != File.ReadAllText(path)) throw new InvalidDataException("Invalid quality overwrote preferences.");
    }
}
