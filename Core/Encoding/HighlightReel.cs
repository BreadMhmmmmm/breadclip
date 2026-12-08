using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Muxing;
using InstantReplay.Poc.Platform;
using Vortice;
using Vortice.MediaFoundation;

namespace InstantReplay.Poc.Encoding;

internal sealed record ReelPart(string Path, TimeSpan Start, TimeSpan End);
internal static class HighlightReel
{
    internal const int Width = 1280, Height = 720, Fps = 30;
    internal static TimeSpan Duration(string path)
    {
        using var runtime = new MediaFoundationRuntime(); using var reader = MediaFactory.MFCreateSourceReaderFromURL(path, null);
        return TimeSpan.FromTicks(checked((long)reader.GetPresentationAttribute<ulong>(SourceReaderIndex.MediaSource,
            new MediaAttributeKey<ulong>(new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a")))));
    }
    internal static long Frames(ReelPart part) => Math.Max(1, (long)Math.Round((part.End - part.Start).TotalSeconds * Fps));
    internal static Task<VideoExportResult> ExportAsync(IReadOnlyList<ReelPart> parts, string destination, JsonLog log, IProgress<int>? progress, CancellationToken token)
    {
        var owned = parts.ToArray(); return Task.Run(() => Export(owned, destination, log, progress, token), token);
    }
    private static VideoExportResult Export(ReelPart[] parts, string destination, JsonLog log, IProgress<int>? progress, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (parts.Length is < 2 or > 30) throw new ArgumentException("Select 2–30 clips for a highlight reel.");
        destination = Path.GetFullPath(destination);
        if (File.Exists(destination) || Directory.Exists(destination)) throw new IOException("The reel destination already exists.");
        foreach (var p in parts)
        {
            token.ThrowIfCancellationRequested();
            if (Path.GetFullPath(p.Path).Equals(destination, StringComparison.OrdinalIgnoreCase) || (File.GetAttributes(p.Path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new ArgumentException("Choose regular source clips and a new output file.");
            if (p.Start < TimeSpan.Zero || p.End - p.Start < TimeSpan.FromMilliseconds(100) || p.End > Duration(p.Path) + TimeSpan.FromMilliseconds(1))
                throw new ArgumentException("Each reel section must be at least 0.1 seconds and within its clip.");
        }
        var frames = parts.Sum(Frames); if (frames > Fps * 7200) throw new ArgumentException("Keep a reel within two hours.");
        var temporary = destination + $".{Guid.NewGuid():N}.partial.mp4";
        using var runtime = new MediaFoundationRuntime();
        try
        {
            using var device = new CaptureDevice(); using var manager = MediaFactory.MFCreateDXGIDeviceManager(); manager.ResetDevice(device.NativeDevice).CheckError();
            using var input = Mp4Transcoder.Nv12Type(Width, Height, Fps);
            using var nvenc = NvencH264Session.IsNvidia(device) ? new NvencH264Session(device, Width, Height, Width, Height, Fps, 8_000_000, new(0, 0, Width, Height), false, NvencProfile.OfflineQuality) : null;
            using var output = nvenc?.CreateMediaType() ?? H264Type();
            using var attributes = MediaFactory.MFCreateAttributes(3);
            attributes.Set(SinkWriterAttributeKeys.D3DManager, manager).CheckError(); attributes.Set(SinkWriterAttributeKeys.DisableThrottling, 1u).CheckError();
            attributes.Set(SinkWriterAttributeKeys.ReadwriteEnableHardwareTransforms, nvenc is null ? 1u : 0u).CheckError();
            using var writer = MediaFactory.MFCreateSinkWriterFromURL(temporary, null, attributes);
            var videoStream = writer.AddStream(output);
            if (nvenc is not null) writer.SetInputMediaType(videoStream, output, null);
            else
            {
                using var encodingParameters = MediaFoundationSinkWriterEncoder.CreateMfEncodingParameters(8_000_000u, Fps, offlineQuality: true);
                try { writer.SetInputMediaType(videoStream, input, encodingParameters); }
                catch (SharpGen.Runtime.SharpGenException) { writer.SetInputMediaType(videoStream, input, null); }
            }
            using var pcm = Mp4Remuxer.CreatePcmType(new AudioPcmFormat(48000, 2)); using var aac = Mp4Remuxer.CreateAacType(new AudioPcmFormat(48000, 2), 128_000);
            var audioStream = writer.AddStream(aac); writer.SetInputMediaType(audioStream, pcm, null);
            using var pool = nvenc is null ? new GpuVideoSamplePool(manager, input) : null;
            writer.BeginWriting(); var encoder = nvenc is null ? MediaFoundationSinkWriterEncoder.DescribeEncoder(writer, videoStream) : NvencH264Session.Description;
            if (nvenc is null) MediaFoundationSinkWriterEncoder.RequireHardwareWhenAvailable(encoder);
            long frameIndex = 0; var lastProgress = -1;
            foreach (var part in parts)
            {
                token.ThrowIfCancellationRequested();
                using var readAttributes = MediaFactory.MFCreateAttributes(3);
                readAttributes.Set(SourceReaderAttributeKeys.D3DManager, manager).CheckError(); readAttributes.Set(SourceReaderAttributeKeys.EnableAdvancedVideoProcessing, 1u).CheckError();
                readAttributes.Set(SinkWriterAttributeKeys.ReadwriteEnableHardwareTransforms, 1u).CheckError();
                using var reader = MediaFactory.MFCreateSourceReaderFromURL(part.Path, readAttributes);
                reader.SetStreamSelection(SourceReaderIndex.AllStreams, false); reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);
                using var native = reader.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0); var size = native.GetUInt64(MediaTypeAttributeKeys.FrameSize);
                var w = (int)(size >> 32); var h = (int)(uint)size;
                if (w < 16 || h < 16 || w > 16384 || h > 16384) throw new InvalidDataException("Invalid reel source dimensions.");
                using var nv12 = MediaFactory.MFCreateMediaType(); nv12.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError(); nv12.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.NV12).CheckError();
                reader.SetCurrentMediaType(SourceReaderIndex.FirstVideoStream, nv12); if (part.Start > TimeSpan.Zero) reader.SetCurrentPosition(part.Start.Ticks);
                var ended = false; ulong negotiated = 0;
                IMFSample? Read()
                {
                    while (!ended)
                    {
                        token.ThrowIfCancellationRequested();
                        var sample = reader.ReadSample(SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None, out _, out var flags, out _);
                        if ((flags & SourceReaderFlag.Error) != 0) { sample?.Dispose(); throw new InvalidDataException("Could not decode a reel clip."); }
                        if ((flags & SourceReaderFlag.EndOfStream) != 0) ended = true;
                        if ((flags & SourceReaderFlag.CurrentMediaTypeChanged) != 0 && negotiated != 0)
                        {
                            using var changed = reader.GetCurrentMediaType(SourceReaderIndex.FirstVideoStream);
                            if (changed.GetGUID(MediaTypeAttributeKeys.Subtype) != VideoFormatGuids.NV12 || changed.GetUInt64(MediaTypeAttributeKeys.FrameSize) != negotiated)
                            { sample?.Dispose(); throw new NotSupportedException("A reel source changes its video format."); }
                        }
                        if (sample is not null) return sample;
                    }
                    return null;
                }
                IMFSample? current = Read(), next = null;
                if (current is null) throw new InvalidDataException("A reel clip has no decoded frames.");
                using var firstGuard = current;
                using var type = reader.GetCurrentMediaType(SourceReaderIndex.FirstVideoStream); var decodedSize = type.GetUInt64(MediaTypeAttributeKeys.FrameSize); negotiated = decodedSize;
                using var surface = new DecodedVideoSurface(device, type);
                using var processor = new GpuVideoProcessor(device, (int)(decodedSize >> 32), (int)(uint)decodedSize, Width, Height, Fps, new(0, 0, w & ~1, h & ~1), false, highQuality: true);
                var scale = Math.Min(Width / (double)w, Height / (double)h); var dw = Math.Max(2, (int)(w * scale) & ~1); var dh = Math.Max(2, (int)(h * scale) & ~1);
                var x = (Width - dw) / 2 & ~1; var y = (Height - dh) / 2 & ~1; processor.SetDestination(new(x, y, x + dw, y + dh));
                using var audio = new DecodedClipAudio(part.Path); audio.Seek(part.Start, part.End);
                var partFrames = Frames(part); next = Read();
                try
                {
                    for (long f = 0; f < partFrames; f++, frameIndex++)
                    {
                        token.ThrowIfCancellationRequested(); var sourceTime = part.Start.Ticks + f * TimeSpan.TicksPerSecond / Fps;
                        while (next is not null && next.SampleTime <= sourceTime) { current.Dispose(); current = next; next = Read(); }
                        using (var lease = surface.Read(current)) processor.Process(lease.Texture, lease.Subresource);
                        var time = frameIndex * TimeSpan.TicksPerSecond / Fps; var end = (frameIndex + 1) * TimeSpan.TicksPerSecond / Fps;
                        if (nvenc is not null) { using var encoded = nvenc.Encode(processor.Output, 0, time, end - time); writer.WriteSample(videoStream, encoded); }
                        else Mp4Transcoder.WriteGpuSample(device, pool!, writer, videoStream, processor.Output, time, end - time, token);
                        // One exact 1600-frame PCM block per output video frame. Pad a
                        // missing/silent tail so the next part always starts in sync.
                        var bytes = new byte[1600 * 4]; var packet = audio.ReadPacket(1600, token); packet?.Mixed.CopyTo(bytes, 0);
                        using var audioSample = Mp4Transcoder.PcmSample(bytes, time, end - time); writer.WriteSample(audioStream, audioSample);
                        var percent = (int)((frameIndex + 1) * 99 / frames); if (percent != lastProgress) { progress?.Report(percent); lastProgress = percent; }
                    }
                }
                finally { current.Dispose(); next?.Dispose(); }
            }
            token.ThrowIfCancellationRequested(); nvenc?.Complete(); writer.Finalize(); writer.Dispose(); token.ThrowIfCancellationRequested();
            File.Move(temporary, destination); var bytesWritten = new FileInfo(destination).Length;
            log.Info("highlight_reel_created", new { destination, clips = parts.Length, seconds = frames / (double)Fps, bytes = bytesWritten, encoder }); progress?.Report(100);
            return new(destination, bytesWritten, true, encoder);
        }
        catch { if (File.Exists(temporary)) File.Delete(temporary); throw; }
    }
    private static IMFMediaType H264Type()
    {
        var type = Mp4Transcoder.Nv12Type(Width, Height, Fps); type.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.H264).CheckError(); type.Set(MediaTypeAttributeKeys.AvgBitrate, 8_000_000u).CheckError(); return type;
    }
}
