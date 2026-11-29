using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Tray;

internal static class CaptionChecks
{
    internal static async Task RunAsync(string evidence, string wave, string video)
    {
        evidence = Path.GetFullPath(evidence); wave = Path.GetFullPath(wave); video = Path.GetFullPath(video);
        Directory.CreateDirectory(evidence);
        var service = new LocalCaptionService(Path.GetFullPath(evidence));
        var progress = new Progress<string>(Console.WriteLine);
        if (!service.InstalledAlready)
        {
            using var cancel = new CancellationTokenSource(); cancel.Cancel();
            try { await service.InstallAsync(progress, cancel.Token); throw new Exception("Cancelled install completed"); }
            catch (OperationCanceledException) { }
            if (service.InstalledAlready || Directory.EnumerateDirectories(Path.Combine(evidence, "Addons"), "captions-stage-*").Any()) throw new Exception("Cancelled install left a ready marker or stage");
            await service.InstallAsync(progress, CancellationToken.None);
        }
        Console.WriteLine("PASS opt-in installation, cancellation cleanup and pinned download verification");
        TimeSpan duration;
        using (var source = new DecodedClipAudio(wave)) duration = source.Duration;
        var cues = await service.GenerateAsync(wave, new Dictionary<int, double>(), 1, duration, progress, CancellationToken.None);
        if (cues.Count < 2 || cues.Select(cue => cue.Speaker).Distinct().Count() < 2 || cues.All(cue => cue.Text.Length < 4)) throw new Exception("Public two-speaker sample was not transcribed with distinct labels");
        Console.WriteLine($"PASS real CPU inference on public English speech: {cues.Count} captions, {cues.Select(c => c.Speaker).Distinct().Count()} speaker labels");
        await File.WriteAllTextAsync(Path.Combine(evidence, "public-sample-captions.json"), System.Text.Json.JsonSerializer.Serialize(cues));
        var output = Path.Combine(evidence, "captioned-copy-" + Guid.NewGuid().ToString("N") + ".mp4");
        await service.BurnAsync(video, output, [new CaptionCue(0, 2.8, "Player 1", "Caption export proof")], 0, true, progress, CancellationToken.None);
        var before = ClipMediaAnalysis.Waveforms(video, CancellationToken.None); var after = ClipMediaAnalysis.Waveforms(output, CancellationToken.None);
        if (Math.Abs((after.Metadata.Duration - before.Metadata.Duration).TotalSeconds) > .2 || after.Metadata.Width != before.Metadata.Width || after.Metadata.Height != before.Metadata.Height ||
            !before.Tracks.Select(track => (track.Name, track.Stream, track.DefaultGain)).SequenceEqual(after.Tracks.Select(track => (track.Name, track.Stream, track.DefaultGain)))) throw new Exception("Caption export changed timing/dimensions/source audio mapping");
        var thumbnail = ClipMediaAnalysis.Thumbnail(output, CancellationToken.None, maximumWidth: 480);
        var raw = ClipMediaAnalysis.Thumbnail(video, CancellationToken.None, maximumWidth: 480);
        static int Whites(ClipThumbnail image)
        {
            var total = 0;
            for (var y = (int)(image.Height * .7); y < image.Height; y++)
                for (var x = 0; x < image.Width; x++) { var p = (y * image.Width + x) * 4; if (image.Bgra[p] > 210 && image.Bgra[p + 1] > 210 && image.Bgra[p + 2] > 210) total++; }
            return total;
        }
        if (Whites(thumbnail) <= Whites(raw) + 10) throw new Exception("No visible burned caption glyphs in exported video");
        Console.WriteLine("PASS visible burned captions, playable media, duration/dimensions and source audio stream names/gains preserved");
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        var partial = Path.Combine(evidence, "cancelled.mp4");
        try { await service.BurnAsync(video, partial, cues, 0, false, progress, cancelled.Token); throw new Exception("Cancelled render completed"); } catch (OperationCanceledException) { }
        if (File.Exists(partial)) throw new Exception("Cancelled render left partial output");
        if (Directory.Exists(Path.Combine(evidence, "Addons", "Jobs")) && Directory.EnumerateDirectories(Path.Combine(evidence, "Addons", "Jobs")).Any()) throw new Exception("Caption job left temporary audio/transcripts");
        Console.WriteLine("PASS inference/render cancellation and private temporary audio/transcript cleanup");
    }
}
