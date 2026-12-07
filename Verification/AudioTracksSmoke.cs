using System.Buffers.Binary;
using System.Security.Cryptography;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Muxing;
using InstantReplay.Poc.Platform;
using Vortice.MediaFoundation;

internal static class AudioTracksSmoke
{
    internal static async Task RunAsync(string source, string evidence)
    {
        if (Directory.Exists(evidence)) throw new IOException("Choose a new evidence directory.");
        Directory.CreateDirectory(evidence);
        using var original = File.OpenRead(source); var hash = SHA256.HashData(original);
        TimeSpan duration;
        using (var runtime = new MediaFoundationRuntime())
        using (var reader = MediaFactory.MFCreateSourceReaderFromURL(source, null))
            duration = TimeSpan.FromTicks(checked((long)reader.GetPresentationAttribute<ulong>(SourceReaderIndex.MediaSource,
                new MediaAttributeKey<ulong>(new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a")))));
        var inputs = new List<AudioInput>();
        var frequencies = new[] { 440, 880, 1320 }; var names = new[] { "Gameplay / apps", "Microphone", "Discord" };
        for (var i = 0; i < 3; i++)
        {
            var format = new AudioPcmFormat(i == 1 ? 44100 : 48000, i == 1 ? 1 : 2);
            var path = Path.Combine(evidence, $"source-{i}.pcm");
            using (var file = File.Create(path))
            {
                var frames = (long)Math.Ceiling(duration.TotalSeconds * format.SampleRate);
                var block = new byte[1024 * format.BlockAlign];
                for (long at = 0; at < frames; at += 1024)
                {
                    var count = (int)Math.Min(1024, frames - at);
                    for (var frame = 0; frame < count; frame++)
                    for (var channel = 0; channel < format.Channels; channel++)
                        BinaryPrimitives.WriteInt16LittleEndian(block.AsSpan((frame * format.Channels + channel) * 2, 2),
                            (short)(4000 * Math.Sin(2 * Math.PI * frequencies[i] * (at + frame) / format.SampleRate)));
                    file.Write(block, 0, count * format.BlockAlign);
                }
            }
            inputs.Add(new AudioInput([new AudioSegment(path, TimeSpan.Zero, duration, new FileInfo(path).Length)], format, i == 0 ? 1 : .5, names[i]));
        }
        var replay = Path.Combine(evidence, "separate-sources.mp4");
        await Mp4Remuxer.SaveAsync([new Segment(source, TimeSpan.Zero, duration)], inputs, replay);
        var layout = ClipAudioLayout.Read(replay) ?? throw new InvalidDataException("Replay lost its source map.");
        if (!layout.Tracks.Select(t => t.Name).SequenceEqual(names)) throw new InvalidDataException("Audio source names or ordering changed.");
        var waveforms = ClipMediaAnalysis.Waveforms(replay, CancellationToken.None);
        if (waveforms.Tracks.Count != 3 || waveforms.Tracks.Any(t => !t.HasSignal)) throw new InvalidDataException("Separate source waveforms are missing.");
        var compatibility = Amplitudes(FirstAudioSecond(replay), frequencies);
        if (Math.Abs(compatibility[0] - 4000) > 500 || Math.Abs(compatibility[1] - 2000) > 500 || Math.Abs(compatibility[2] - 2000) > 500)
            throw new InvalidDataException("The default player track is not the expected complete mix.");
        using (var audio = new DecodedClipAudio(replay))
        {
            CheckSource(audio, 1, frequencies);
            // Change gains without seeking to prove the live provider uses new levels.
            foreach (var (track, index) in audio.Tracks.Select((t, i) => (t, i))) audio.SetGain(track.Stream, index == 0 ? 1 : 0);
            AssertFrequency(ReadSecond(audio), 0, frequencies);
        }
        Console.WriteLine("PASS three named, independently decodable AAC sources; mono/44.1 kHz conversion; real waveforms and live gain changes.");
        using var logFile = File.CreateText(Path.Combine(evidence, "edit.jsonl")); var log = new JsonLog(logFile);
        var edit = new VideoEdit(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4), new VideoCrop(), 1,
            layout.Tracks.Select((track, i) => (track.Stream, Gain: i == 1 ? 1.0 : 0)).ToDictionary(t => t.Stream, t => t.Gain));
        var output = Path.Combine(evidence, "edited-sources.mp4");
        await Mp4Transcoder.EditAsync(replay, output, edit, log, null, CancellationToken.None);
        Mp4Inspector.Inspect(output, expectAudio: true);
        AssertFrequency(FirstAudioSecond(output), 1, frequencies);
        using (var audio = new DecodedClipAudio(output))
        {
            if (audio.Tracks.Count != 3 || Math.Abs(audio.Duration.TotalSeconds - 3) > .06) throw new InvalidDataException("Edited output lost sources or trim duration.");
            audio.Seek(TimeSpan.FromSeconds(.5)); AssertFrequency(ReadSecond(audio), 1, frequencies);
            CheckSource(audio, 0, frequencies); // Muted game source remains recoverable in the edited file.
            CheckSource(audio, 2, frequencies);
        }
        original.Position = 0;
        if (!SHA256.HashData(original).AsSpan().SequenceEqual(hash)) throw new InvalidDataException("Source video changed.");
        var before = SHA256.HashData(File.ReadAllBytes(output)); var refused = false;
        try { await Mp4Transcoder.EditAsync(replay, output, edit, log, null, CancellationToken.None); }
        catch (IOException) { refused = true; }
        if (!refused || !SHA256.HashData(File.ReadAllBytes(output)).AsSpan().SequenceEqual(before)) throw new InvalidDataException("Export overwrote an existing clip.");
        using var cancelled = new CancellationTokenSource();
        var cancelledPath = Path.Combine(evidence, "cancelled.mp4"); var cancelledCleanly = false;
        try { await Mp4Transcoder.EditAsync(replay, cancelledPath, edit, log, new CancelAtProgress(cancelled), cancelled.Token); }
        catch (OperationCanceledException) { cancelledCleanly = true; }
        if (!cancelledCleanly || File.Exists(cancelledPath) || Directory.EnumerateFiles(evidence, "*.partial.mp4").Any())
            throw new InvalidDataException("Multi-track cancellation left an incomplete file.");
        using (File.Open(replay, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        var share = Path.Combine(evidence, "share-separate.mp4");
        var shared = await Mp4Transcoder.CompressAsync(output, share, 5_000_000, log, null, CancellationToken.None);
        if (shared.Path != Path.GetFullPath(share) || !shared.Reencoded || ClipAudioLayout.Read(share) is not { } sharedLayout || !sharedLayout.Tracks.Select(t => t.Name).SequenceEqual(names))
            throw new InvalidDataException("Compression combined the clip's separate audio tracks.");
        using (var sharedAudio = new DecodedClipAudio(share))
        {
            if (sharedAudio.Tracks.Count != 3) throw new InvalidDataException("The compressed copy lost separate source tracks.");
            CheckSource(sharedAudio, 1, frequencies);
        }
        AssertFrequency(FirstAudioSecond(share), 1, frequencies);
        Console.WriteLine("PASS compression keeps every audio track separate, and players hear the chosen mix.");
        Console.WriteLine("PASS edited mix uses selected source gains; all raw sources survive trimming for later tuning; source and existing destination preserved.");
    }
    private sealed class CancelAtProgress(CancellationTokenSource cancel) : IProgress<VideoExportProgress>
    { public void Report(VideoExportProgress progress) { if (progress.Percent > 0) cancel.Cancel(); } }
    private static void CheckSource(DecodedClipAudio audio, int selected, int[] frequencies)
    {
        foreach (var (track, index) in audio.Tracks.Select((t, i) => (t, i))) audio.SetGain(track.Stream, index == selected ? 1 : 0);
        audio.Seek(TimeSpan.FromSeconds(.5)); AssertFrequency(ReadSecond(audio), selected, frequencies);
    }
    private static byte[] ReadSecond(DecodedClipAudio audio)
    {
        var bytes = new byte[48000 * 4];
        if (audio.Read(bytes, 0, bytes.Length) != bytes.Length) throw new InvalidDataException("Audio provider ended early.");
        return bytes;
    }
    private static void AssertFrequency(byte[] bytes, int selected, int[] frequencies)
    {
        var amplitudes = Amplitudes(bytes, frequencies);
        Console.WriteLine($"Source {selected}: tone amplitudes {string.Join(", ", amplitudes.Select(a => a.ToString("F1")))}");
        if (amplitudes[selected] < 2000 || amplitudes.Where((_, i) => i != selected).Any(a => a > amplitudes[selected] * .1))
            throw new InvalidDataException("Per-source gain or resampling affected the wrong audio source.");
    }
    internal static double[] Amplitudes(byte[] bytes, int[] frequencies) => frequencies.Select(frequency =>
        {
            double sine = 0, cosine = 0; var frames = bytes.Length / 4;
            for (var i = 0; i < frames; i++)
            {
                var value = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(i * 4, 2));
                sine += value * Math.Sin(2 * Math.PI * frequency * i / 48000);
                cosine += value * Math.Cos(2 * Math.PI * frequency * i / 48000);
            }
            return Math.Sqrt(sine * sine + cosine * cosine) * 2 / frames;
        }).ToArray();

    internal static byte[] FirstAudioSecond(string path)
    {
        using var runtime = new MediaFoundationRuntime();
        using var reader = MediaFactory.MFCreateSourceReaderFromURL(path, null);
        reader.SetStreamSelection(SourceReaderIndex.AllStreams, false); reader.SetStreamSelection(SourceReaderIndex.FirstAudioStream, true);
        using var type = Mp4Remuxer.CreatePcmType(new AudioPcmFormat(48000, 2)); reader.SetCurrentMediaType(SourceReaderIndex.FirstAudioStream, type);
        reader.SetCurrentPosition(TimeSpan.TicksPerSecond / 2);
        var bytes = new byte[48000 * 4]; var written = 0;
        while (written < bytes.Length)
        {
            using var sample = reader.ReadSample(SourceReaderIndex.FirstAudioStream, SourceReaderControlFlag.None, out var actual, out var flags, out _);
            if (written == 0 && sample is not null) Console.WriteLine($"Default audio stream: {actual}");
            if ((flags & SourceReaderFlag.Error) != 0) throw new InvalidDataException("Default audio decode failed.");
            if (sample is not null && sample.SampleTime >= TimeSpan.TicksPerSecond / 2)
            {
                using var buffer = sample.ConvertToContiguousBuffer(); buffer.Lock(out var pointer, out _, out var length);
                try { var copy = Math.Min(length, bytes.Length - written); System.Runtime.InteropServices.Marshal.Copy(pointer, bytes, written, copy); written += copy; }
                finally { buffer.Unlock(); }
            }
            if ((flags & SourceReaderFlag.EndOfStream) != 0) break;
        }
        if (written != bytes.Length) throw new InvalidDataException("Default audio ended early.");
        return bytes;
    }
}
