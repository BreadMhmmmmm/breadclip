using System.Security.Cryptography;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using Vortice.MediaFoundation;
using System.Runtime.InteropServices;

internal static class EditorSmoke
{
    internal static async Task RunAsync(string source, string directory)
    {
        if (Directory.Exists(directory)) throw new IOException("Choose a new evidence directory.");
        Directory.CreateDirectory(directory);
        using var original = File.OpenRead(source);
        var hash = SHA256.HashData(original);
        using var file = File.CreateText(Path.Combine(directory, "edit.jsonl"));
        var log = new JsonLog(file);
        var edit = new VideoEdit(TimeSpan.FromSeconds(1.25), TimeSpan.FromSeconds(4.75), new VideoCrop(.25, .25, .75, .75), 0);
        var output = Path.Combine(directory, "edited.mp4");
        var result = await Mp4Transcoder.EditAsync(source, output, edit, log, null, CancellationToken.None);
        Mp4Inspector.Inspect(output, expectAudio: true);
        Mp4Inspector.InspectAudio(output, requireSilence: true);
        using (var runtime = new MediaFoundationRuntime())
        {
            var before = Frame(source, edit.Start.Ticks, 1920, 1080);
            var after = Frame(output, 0, 960, 540);
            long difference = 0; var values = 0;
            for (var y = 16; y < 524; y += 17)
            for (var x = 16; x < 944; x += 17)
            for (var color = 0; color < 3; color++)
            {
                difference += Math.Abs(before[((y + 270) * 1920 + x + 480) * 4 + color] - after[(y * 960 + x) * 4 + color]); values++;
            }
            var mean = difference / (double)values;
            Console.WriteLine($"Crop pixels: mean RGB error {mean:F2}/255 against the source's selected rectangle.");
            if (mean > 20) throw new InvalidDataException("Crop pixels do not match the selected source area.");
        }
        using (var runtime = new MediaFoundationRuntime())
        using (var reader = MediaFactory.MFCreateSourceReaderFromURL(output, null))
        using (var type = reader.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0))
        {
            var size = type.GetUInt64(MediaTypeAttributeKeys.FrameSize);
            var duration = reader.GetPresentationAttribute<ulong>(SourceReaderIndex.MediaSource,
                new MediaAttributeKey<ulong>(new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a")));
            if ((size >> 32) != 960 || (uint)size != 540 || Math.Abs((long)duration - edit.End.Ticks + edit.Start.Ticks) > 500_000)
                throw new InvalidDataException($"Trim/crop dimensions or duration differ: {size >> 32}×{(uint)size}, {duration} ticks.");
        }
        var rejected = false;
        try { await Mp4Transcoder.EditAsync(source, output, edit, log, null, CancellationToken.None); }
        catch (IOException) { rejected = true; }
        if (!rejected) throw new InvalidDataException("Edit overwrote existing output.");
        using var cancel = new CancellationTokenSource();
        var cancelled = false;
        try { await Mp4Transcoder.EditAsync(source, Path.Combine(directory, "cancelled.mp4"), edit, log, new CancelAtProgress(cancel), cancel.Token); }
        catch (OperationCanceledException) { cancelled = true; }
        if (!cancelled || File.Exists(Path.Combine(directory, "cancelled.mp4")) || Directory.EnumerateFiles(directory, "*.partial.mp4").Any())
            throw new InvalidDataException("Cancellation did not remove owned edit files.");
        original.Position = 0;
        if (!SHA256.HashData(original).AsSpan().SequenceEqual(hash)) throw new InvalidDataException("Editing changed the original.");
        Console.WriteLine($"PASS 1.25–4.75s trim, centered 960×540 GPU crop, muted audio, hardware policy, overwrite refusal, cancellation cleanup and original preservation; {result.Encoder}");
    }
    private sealed class CancelAtProgress(CancellationTokenSource cancel) : IProgress<VideoExportProgress>
    { public void Report(VideoExportProgress value) { if (value.Percent > 0) cancel.Cancel(); } }

    internal static byte[] Frame(string path, long at, int width, int height)
    {
        using var attributes = MediaFactory.MFCreateAttributes(1);
        attributes.Set(SourceReaderAttributeKeys.EnableVideoProcessing, 1u).CheckError();
        using var reader = MediaFactory.MFCreateSourceReaderFromURL(path, attributes);
        reader.SetStreamSelection(SourceReaderIndex.AllStreams, false); reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);
        using var type = MediaFactory.MFCreateMediaType();
        type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError();
        type.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.Rgb32).CheckError();
        reader.SetCurrentMediaType(SourceReaderIndex.FirstVideoStream, type);
        if (at > 0) reader.SetCurrentPosition(at);
        while (true)
        {
            using var sample = reader.ReadSample(SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None, out _, out var flags, out _);
            if (sample is not null && sample.SampleTime + sample.SampleDuration > at)
            {
                using var current = reader.GetCurrentMediaType(SourceReaderIndex.FirstVideoStream);
                var stride = unchecked((int)current.GetUInt32(MediaTypeAttributeKeys.DefaultStride));
                using var buffer = sample.ConvertToContiguousBuffer(); buffer.Lock(out var data, out _, out var length);
                try
                {
                    if (Math.Abs(stride) < width * 4 || length < Math.Abs(stride) * height) throw new InvalidDataException("Unexpected RGB layout.");
                    var bytes = new byte[width * height * 4];
                    for (var y = 0; y < height; y++) Marshal.Copy(data + (stride >= 0 ? y : height - 1 - y) * Math.Abs(stride), bytes, y * width * 4, width * 4);
                    return bytes;
                }
                finally { buffer.Unlock(); }
            }
            if ((flags & SourceReaderFlag.EndOfStream) != 0) throw new InvalidDataException("No comparison frame found.");
        }
    }
}
