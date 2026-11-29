using System.Security.Cryptography;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;

internal static class VoiceExportSmoke
{
    internal static async Task RunAsync(string source, string evidence)
    {
        if (Directory.Exists(evidence)) throw new IOException("Choose a new evidence folder.");
        Directory.CreateDirectory(evidence);
        var original = SHA256.HashData(File.ReadAllBytes(source));
        var layout = ClipAudioLayout.Read(source) ?? throw new InvalidDataException("Use the three-tone source-track fixture.");
        var mic = layout.Tracks.Single(track => track.Name == "Microphone");
        var edit = new VideoEdit(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4), new VideoCrop(), .5,
            layout.Tracks.ToDictionary(track => track.Stream, track => track.Stream == mic.Stream ? .5 : 1.0));
        var log = new JsonLog(TextWriter.Null);
        var sizes = new List<long>();
        foreach (var rate in new[] { 96000, 128000, 192000 })
        {
            var path = Path.Combine(evidence, $"microphone-{rate}.m4a");
            var result = await AudioClipExporter.ExportAsync(source, path, edit, mic.Stream, rate, log, null, CancellationToken.None);
            Mp4Inspector.InspectAudio(path, requireSignal: true);
            using (var decoded = new DecodedClipAudio(path))
                if (decoded.Tracks.Count != 1 || Math.Abs(decoded.Duration.TotalSeconds - 3) > .07)
                    throw new InvalidDataException("Voice export lost its trim or contains additional sources.");
            var tones = AudioTracksSmoke.Amplitudes(AudioTracksSmoke.FirstAudioSecond(path), [440, 880, 1320]);
            if (Math.Abs(tones[1] - 1000) > 250 || tones[0] > 100 || tones[2] > 100)
                throw new InvalidDataException("Voice export leaked another source or ignored the current gains.");
            sizes.Add(result.Bytes);
            using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        }
        if (sizes[0] >= sizes[2]) throw new InvalidDataException("Small voice compression did not produce a smaller file.");
        var existing = Path.Combine(evidence, "microphone-96000.m4a");
        var existingHash = SHA256.HashData(File.ReadAllBytes(existing));
        try { await AudioClipExporter.ExportAsync(source, existing, edit, mic.Stream, 96000, log, null, CancellationToken.None); throw new InvalidDataException("Overwrite was accepted."); }
        catch (IOException) { }
        if (!SHA256.HashData(File.ReadAllBytes(existing)).AsSpan().SequenceEqual(existingHash)) throw new InvalidDataException("Existing audio changed.");
        using var cancel = new CancellationTokenSource(); var cancelledPath = Path.Combine(evidence, "cancelled.m4a");
        try { await AudioClipExporter.ExportAsync(source, cancelledPath, edit, mic.Stream, 96000, log, new CancelAtProgress(cancel), cancel.Token); throw new InvalidDataException("Cancellation was ignored."); }
        catch (OperationCanceledException) { }
        if (File.Exists(cancelledPath) || Directory.EnumerateFiles(evidence, "*.partial.mp4").Any()) throw new InvalidDataException("Cancellation left output behind.");
        if (!SHA256.HashData(File.ReadAllBytes(source)).AsSpan().SequenceEqual(original)) throw new InvalidDataException("Original clip changed.");
        Console.WriteLine($"PASS trimmed microphone-only M4A at 96/128/192 kb/s; source isolation and gain; sizes {string.Join('/', sizes)}; overwrite refusal, cancellation cleanup and source preservation.");
    }
    private sealed class CancelAtProgress(CancellationTokenSource cancel) : IProgress<int>
    { public void Report(int value) { if (value > 0) cancel.Cancel(); } }
}
