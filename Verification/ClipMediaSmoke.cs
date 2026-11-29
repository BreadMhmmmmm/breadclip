using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using InstantReplay.Poc.Diagnostics;

internal static class ClipMediaSmoke
{
    internal static void Run(string source, string directory)
    {
        if (Directory.Exists(directory)) throw new IOException("Choose a new evidence directory.");
        Directory.CreateDirectory(directory);
        var clock = Stopwatch.StartNew();
        var thumbnail = ClipMediaAnalysis.Thumbnail(source, CancellationToken.None);
        var thumbnailMs = clock.Elapsed.TotalMilliseconds;
        if (thumbnail.Width > 320 || thumbnail.Height > 180 || thumbnail.Bgra.Length != thumbnail.Width * thumbnail.Height * 4 || thumbnail.Bgra.All(value => value == 0))
            throw new InvalidDataException("Thumbnail is empty or exceeds its pixel budget.");
        using (var bitmap = new Bitmap(thumbnail.Width, thumbnail.Height, PixelFormat.Format32bppRgb))
        {
            var bits = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try { for (var y = 0; y < bitmap.Height; y++) Marshal.Copy(thumbnail.Bgra, y * bitmap.Width * 4, bits.Scan0 + y * bits.Stride, bitmap.Width * 4); }
            finally { bitmap.UnlockBits(bits); }
            bitmap.Save(Path.Combine(directory, "thumbnail.png"), ImageFormat.Png);
        }
        clock.Restart();
        var waveform = ClipMediaAnalysis.Waveforms(source, CancellationToken.None);
        if (waveform.Tracks.Count != 1 || waveform.Tracks[0].Name != "Mixed audio" || !waveform.Tracks[0].HasSignal)
            throw new InvalidDataException("The real audio track was not represented honestly or contains no expected signal.");
        foreach (var track in waveform.Tracks)
            if (track.Peaks.Length is < 1024 or > 60000 || track.Peaks.Any(peak => !float.IsFinite(peak) || peak < 0 || peak > 1))
                throw new InvalidDataException("Waveform peaks violate their memory or amplitude bounds.");
        var waveformMs = clock.Elapsed.TotalMilliseconds;
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        var cancelledCount = 0;
        try { ClipMediaAnalysis.Thumbnail(source, cancelled.Token); } catch (OperationCanceledException) { cancelledCount++; }
        try { ClipMediaAnalysis.Waveforms(source, cancelled.Token); } catch (OperationCanceledException) { cancelledCount++; }
        if (cancelledCount != 2) throw new InvalidDataException("Cancelled library analysis still started decoding.");
        Console.WriteLine($"Thumbnail {thumbnail.Width}×{thumbnail.Height}, {thumbnailMs:F1} ms; waveform {waveform.Tracks[0].Peaks.Length} bins, {waveformMs:F1} ms; duration {waveform.Metadata.Duration.TotalSeconds:F3}s.");
        Console.WriteLine("PASS real bounded thumbnail, real mixed-track waveform, finite PCM peaks and cancellation");
    }
}
