using InstantReplay.Poc.Audio;
using System.Security.Cryptography;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using Vortice.MediaFoundation;

internal static class CompressionSmoke
{
    public static async Task RunAsync(string source, string directory, long limit = 1_000_000)
    {
        source = Path.GetFullPath(source); directory = Path.GetFullPath(directory);
        if (Directory.Exists(directory) || File.Exists(directory)) throw new IOException("Choose a new evidence directory.");
        Directory.CreateDirectory(directory);
        using var outputLog = File.CreateText(Path.Combine(directory, "compression.jsonl"));
        var log = new JsonLog(outputLog);
        using var original = File.OpenRead(source);
        var originalHash = SHA256.HashData(original);
        bool audio;
        using (var runtime = new MediaFoundationRuntime())
        using (var reader = MediaFactory.MFCreateSourceReaderFromURL(source, null))
        {
            try { using var type = reader.GetNativeMediaType(SourceReaderIndex.FirstAudioStream, 0); audio = true; }
            catch (SharpGen.Runtime.SharpGenException error) when (error.HResult == unchecked((int)0xC00D36B3)) { audio = false; }
        }
        if (original.Length <= limit) throw new ArgumentException("Choose a source larger than the target size to exercise encoding.");
        var output = Path.Combine(directory, "compressed.mp4");
        var result = await Mp4Transcoder.CompressAsync(source, output, limit, log, new ConsoleProgress(), CancellationToken.None);
        if (!result.Reencoded || result.Path != output || result.Bytes > limit || new FileInfo(output).Length != result.Bytes)
            throw new InvalidDataException("The compressor did not produce a measured file within the target.");
        Console.WriteLine($"Compression: {original.Length} -> {result.Bytes} bytes; {result.Encoder}");
        Mp4Inspector.Inspect(output, expectAudio: audio, maximumFrameRate: 60);
        var inputMetadata=ClipMediaAnalysis.ReadMetadata(source,CancellationToken.None);
        var outputMetadata=ClipMediaAnalysis.ReadMetadata(output,CancellationToken.None);
        var scale=Math.Min(1,Math.Min(1920d/inputMetadata.Width,1080d/inputMetadata.Height));
        if(outputMetadata.Width!=Math.Max(2,(int)(inputMetadata.Width*scale)&~1)||outputMetadata.Height!=Math.Max(2,(int)(inputMetadata.Height*scale)&~1))
            throw new InvalidDataException("The compressor silently changed the selected resolution.");
        Console.WriteLine($"PASS selected resolution preserved at {outputMetadata.Width}x{outputMetadata.Height}, {outputMetadata.FrameRate:0.##} FPS");
        var ready = await Mp4Transcoder.CompressAsync(output, Path.Combine(directory, "unnecessary.mp4"), limit, log, null, CancellationToken.None);
        if (ClipAudioLayout.Read(output) is null && (ready.Reencoded || ready.Path != output || File.Exists(Path.Combine(directory, "unnecessary.mp4"))))
            throw new InvalidDataException("Already-small video was unnecessarily encoded or copied.");
        var rejected = false;
        try { await Mp4Transcoder.CompressAsync(source, output, limit, log, null, CancellationToken.None); }
        catch (IOException) { rejected = true; }
        if (!rejected) throw new InvalidDataException("Compression overwrote an existing destination.");
        using var cancellation = new CancellationTokenSource();
        var cancelledPath = Path.Combine(directory, "cancelled.mp4");
        var cancelled = false;
        try { await Mp4Transcoder.CompressAsync(source, cancelledPath, limit, log, new CancelProgress(cancellation), cancellation.Token); }
        catch (OperationCanceledException) { cancelled = true; }
        if (!cancelled || File.Exists(cancelledPath) || Directory.EnumerateFiles(directory, "*.partial.mp4").Any())
            throw new InvalidDataException("Cancelling compression left a final or partial output.");
        original.Position = 0;
        if (!originalHash.AsSpan().SequenceEqual(SHA256.HashData(original))) throw new InvalidDataException("Compression changed the original clip.");
        Console.WriteLine("PASS hardware-policy compression, measured target size, playable video, already-fits reuse, overwrite refusal, cancellation cleanup, and original-file preservation");
    }

    private sealed class CancelProgress(CancellationTokenSource cancellation) : IProgress<VideoExportProgress>
    {
        public void Report(VideoExportProgress value) { if (value.Percent >= 1) cancellation.Cancel(); }
    }

    private sealed class ConsoleProgress : IProgress<VideoExportProgress>
    {
        private int _last = -1;
        public void Report(VideoExportProgress value)
        {
            if (value.Percent / 10 == _last) return;
            _last = value.Percent / 10;
            Console.WriteLine($"{DateTime.UtcNow:O} attempt {value.Attempt}: {value.Percent}%");
        }
    }
}
