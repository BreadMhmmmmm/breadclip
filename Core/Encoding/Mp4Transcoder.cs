using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Muxing;
using InstantReplay.Poc.Platform;
using Vortice.MediaFoundation;
using Vortice;
using System.Runtime.InteropServices;
using ID3D11Texture2D = Vortice.Direct3D11.ID3D11Texture2D;
using System.Diagnostics;

namespace InstantReplay.Poc.Encoding;

internal sealed record VideoExportResult(string Path, long Bytes, bool Reencoded, string Encoder);
internal sealed record VideoExportProgress(int Percent, int Attempt);

internal static partial class Mp4Transcoder
{
    // A shared file keeps the mix that every player uses, plus each source on its own track.
    internal static bool AvoidDirectEncoder; // Checks compare both export paths on one computer.
    private const uint SharedMixBits = 128_000, SharedTrackBits = 96_000;
    internal static int AudioBits(int tracks) => tracks > 0 ? (int)(SharedMixBits + tracks * SharedTrackBits) : 96_000;
    // Only where the limit is so small that separate sound would take over a third of the file does it hold the mix alone.
    internal static int SharedTracks(long maximumBytes, TimeSpan duration, int tracks) =>
        tracks > 0 && AudioBits(tracks) * duration.TotalSeconds <= maximumBytes * 8d * .35 ? tracks : 0;
    internal static uint VideoBitrate(long maximumBytes, TimeSpan duration, bool audio, CompressionQuality quality = CompressionQuality.Balanced, int retainedAudioTracks=0, bool fillBudget=false, int maximumFrameRate=60)
    {
        if (maximumBytes is < 1_000_000 or > 500_000_000) throw new ArgumentOutOfRangeException(nameof(maximumBytes), "Choose a target from 1 to 500 MB.");
        if (duration <= TimeSpan.Zero || !double.IsFinite(duration.TotalSeconds)) throw new InvalidDataException("The clip has no valid duration.");
        VideoFrameRate.Validate(maximumFrameRate);
        var frameBudget = fillBudget ? 1 : Math.Sqrt(Math.Min(1, maximumFrameRate / 60d));
        var bits = Math.Floor(maximumBytes * 8.0 * (fillBudget ? .94 : quality.Profile().Budget) / duration.TotalSeconds - (audio ? AudioBits(retainedAudioTracks) : 0));
        if (bits < 64_000) throw new ArgumentException("This limit is too small for the full clip. Trim the clip or choose a larger limit.", nameof(maximumBytes));
        // Upload presets use the available budget up to the encoder's existing UHD ceiling.
        var bitrateCeiling = fillBudget ? CompressionQuality.Uhd.Profile().MaximumBitrate : quality.Profile().MaximumBitrate;
        return (uint)Math.Min(bitrateCeiling * frameBudget, bits);
    }

    internal static Task<VideoExportResult> CompressAsync(string source, string destination, long maximumBytes,
        JsonLog log, IProgress<VideoExportProgress>? progress, CancellationToken cancellationToken,
        CompressionQuality quality = CompressionQuality.HigherDetail, int maximumFrameRate = 30, bool fillBudget = false) =>
        Task.Run(() => Compress(source, destination, maximumBytes, log, progress, cancellationToken, quality,maximumFrameRate,fillBudget), cancellationToken);

    internal static Task<VideoExportResult> EditAsync(string source, string destination, VideoEdit edit,
        JsonLog log, IProgress<VideoExportProgress>? progress, CancellationToken token) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        source = Path.GetFullPath(source); destination = Path.GetFullPath(destination);
        ValidatePaths(source, destination);
        var temporary = destination + $".{Guid.NewGuid():N}.partial.mp4";
        using var runtime = new MediaFoundationRuntime();
        try
        {
            uint? bitrate = null;
            var encoder = Encode(source, temporary, 0, ref bitrate, 1, log, progress, token, edit);
            token.ThrowIfCancellationRequested();
            var bytes = new FileInfo(temporary).Length;
            File.Move(temporary, destination);
            log.Info("clip_edited", new { source, destination, bytes, edit, encoder });
            progress?.Report(new VideoExportProgress(100, 1));
            return new VideoExportResult(destination, bytes, true, encoder);
        }
        catch (Exception original)
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (Exception cleanup) { throw new AggregateException("Editing failed and its partial file could not be removed.", original, cleanup); }
            throw;
        }
    }, token);

    private static void ValidatePaths(string source, string destination)
    {
        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Export must preserve the original clip.");
        if ((File.GetAttributes(source) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new ArgumentException("Choose a regular saved video file.", nameof(source));
        if (File.Exists(destination) || Directory.Exists(destination)) throw new IOException("The export destination already exists.");
    }

    private static VideoExportResult Compress(string source, string destination, long maximumBytes, JsonLog log,
        IProgress<VideoExportProgress>? progress, CancellationToken cancellationToken, CompressionQuality quality, int maximumFrameRate, bool fillBudget)
    {
        VideoFrameRate.Validate(maximumFrameRate);
        cancellationToken.ThrowIfCancellationRequested();
        source = Path.GetFullPath(source); destination = Path.GetFullPath(destination);
        ValidatePaths(source, destination);
        _ = VideoBitrate(maximumBytes, TimeSpan.FromSeconds(1), audio: false, quality);
        var originalBytes = new FileInfo(source).Length;
        using var runtime = new MediaFoundationRuntime();
        bool retainsSources, fitsProfile;
        using (var probe = MediaFactory.MFCreateSourceReaderFromURL(source, null))
        {
            retainsSources = ClipAudioLayout.Read(source) is not null || ClipAudioLayout.Resolve(source, probe).Count > 1;
            using var video = probe.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0);
            var size = video.GetUInt64(MediaTypeAttributeKeys.FrameSize);
            var rate = video.GetUInt64(MediaTypeAttributeKeys.FrameRate);
            var profile = quality.Profile();
            fitsProfile = (size >> 32) <= (uint)profile.Width && (uint)size <= profile.Height &&
                (uint)rate != 0 && (rate >> 32) / (double)(uint)rate <= maximumFrameRate;
        }
        // Re-encode retained sources with their mix gains baked in before sharing.
        if (originalBytes <= maximumBytes && !retainsSources && fitsProfile)
        {
            progress?.Report(new VideoExportProgress(100, 0));
            return new VideoExportResult(source, originalBytes, false, "Original already fits");
        }
        var temporary = destination + $".{Guid.NewGuid():N}.partial.mp4";
        uint? bitrate = null;
        try
        {
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var encoder = Encode(source, temporary, maximumBytes, ref bitrate, attempt, log, progress, cancellationToken, quality: quality,maximumFrameRate:maximumFrameRate, fillBudget: fillBudget);
                cancellationToken.ThrowIfCancellationRequested();
                var bytes = new FileInfo(temporary).Length;
                if (bytes <= maximumBytes)
                {
                    File.Move(temporary, destination); // Publish only after the measured file fits; never overwrite.
                    progress?.Report(new VideoExportProgress(100, attempt));
                    log.Info("clip_compressed", new { source, destination, originalBytes, outputBytes = bytes, maximumBytes, attempt, encoder, quality = quality.ToString() });
                    return new VideoExportResult(destination, bytes, true, encoder);
                }
                File.Delete(temporary);
                bitrate = (uint)Math.Floor(bitrate!.Value * Math.Min(.85, maximumBytes / (double)bytes * .85));
                if (bitrate < 64_000) break;
                log.Info("compression_size_retry", new { attempt, bytes, maximumBytes, videoBitrate = bitrate });
            }
            throw new IOException("The encoder could not meet this limit. Try a lower resolution, fewer frames per second, or trim the clip.");
        }
        catch (Exception original)
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (Exception cleanup) { throw new AggregateException("Compression failed and its partial file could not be removed.", original, cleanup); }
            throw;
        }
    }

    private static string Encode(string source, string destination, long maximumBytes, ref uint? bitrate, int attempt,
        JsonLog log, IProgress<VideoExportProgress>? progress, CancellationToken token, VideoEdit? edit = null,
        CompressionQuality quality = CompressionQuality.Balanced, int maximumFrameRate = 60, bool fillBudget = false)
    {
        using var device = new CaptureDevice();
        using var manager = MediaFactory.MFCreateDXGIDeviceManager();
        manager.ResetDevice(device.NativeDevice).CheckError();
        using var readAttributes = MediaFactory.MFCreateAttributes(3);
        readAttributes.Set(SourceReaderAttributeKeys.D3DManager, manager).CheckError();
        readAttributes.Set(SourceReaderAttributeKeys.EnableAdvancedVideoProcessing, 1u).CheckError();
        readAttributes.Set(SinkWriterAttributeKeys.ReadwriteEnableHardwareTransforms, 1u).CheckError();
        using var reader = MediaFactory.MFCreateSourceReaderFromURL(source, readAttributes);
        var duration = TimeSpan.FromTicks(checked((long)reader.GetPresentationAttribute<ulong>(SourceReaderIndex.MediaSource,
            new MediaAttributeKey<ulong>(new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a")))));
        reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
        reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);
        using var nativeVideo = reader.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0);
        var packed = nativeVideo.GetUInt64(MediaTypeAttributeKeys.FrameSize);
        var width = (int)(packed >> 32); var height = (int)(uint)packed;
        if (width <= 0 || height <= 0) throw new InvalidDataException("The clip has invalid video dimensions.");
        edit?.Validate(duration, width, height);
        var start = edit?.Start.Ticks ?? 0;
        var end = Math.Min(edit?.End.Ticks ?? duration.Ticks, duration.Ticks);
        var crop = (edit?.Crop ?? new VideoCrop()).Pixels(width, height);
        using var nv12 = MediaFactory.MFCreateMediaType();
        nv12.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError();
        nv12.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.NV12).CheckError();
        reader.SetCurrentMediaType(SourceReaderIndex.FirstVideoStream, nv12);
        AudioPcmFormat? audioFormat = null;
        var sourceLayout=ClipAudioLayout.Read(source);
        using var clipAudio = edit is not null || sourceLayout is not null || ClipAudioLayout.Resolve(source,reader).Count>1 ? new EditedClipAudio(source) : null;
        if (clipAudio is not null)
        {
            audioFormat = clipAudio.Tracks.Count > 0 || edit?.SoundEffects?.Count>0 ? new AudioPcmFormat(48000, 2) : null;
            if(edit is not null)clipAudio.MasterGain = edit.Volume;
            clipAudio.Processing = edit?.Processing ?? clipAudio.Processing;
            clipAudio.Speeds = edit?.Speeds ?? [];
            clipAudio.SoundEffects=edit?.SoundEffects??[];
            if (edit?.TrackGains is not null)
                foreach (var (stream, gain) in edit.TrackGains) clipAudio.SetGain(stream, gain);
            clipAudio.Seek(edit?.Start??TimeSpan.Zero, TimeSpan.FromTicks(end));
        }
        else try
        {
            var sourceAudio = (SourceReaderIndex)(ClipAudioLayout.Read(source)?.MixStream ?? (int)SourceReaderIndex.FirstAudioStream);
            using var nativeAudio = reader.GetNativeMediaType(sourceAudio, 0);
            audioFormat = new AudioPcmFormat((int)nativeAudio.GetUInt32(MediaTypeAttributeKeys.AudioSamplesPerSecond),
                (int)nativeAudio.GetUInt32(MediaTypeAttributeKeys.AudioNumChannels));
            if (audioFormat.Channels is < 1 or > 2 || audioFormat.SampleRate is < 8000 or > 96000)
                throw new NotSupportedException("Compression supports mono or stereo audio from 8 to 96 kHz.");
            using var pcm = Mp4Remuxer.CreatePcmType(audioFormat);
            reader.SetCurrentMediaType(sourceAudio, pcm);
            reader.SetStreamSelection(sourceAudio, true);
        }
        catch (SharpGen.Runtime.SharpGenException error) when (error.HResult == unchecked((int)0xC00D36B3)) { }
        // Hardware decoders negotiate padded texture dimensions on their first
        // decoded sample (for example 1088 for 1080 visible lines). Negotiate the
        // writer from that real type, including its display aperture.
        if (start > 0) reader.SetCurrentPosition(start);
        IMFSample? primed = null;
        SourceReaderFlag primedFlags;
        int primedStream;
        do
        {
            token.ThrowIfCancellationRequested();
            primed = reader.ReadSample(SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None,
                out primedStream, out primedFlags, out _);
            if ((primedFlags & SourceReaderFlag.Error) != 0) { primed?.Dispose(); throw new InvalidDataException("Video decoding failed."); }
            if (primed is null && (primedFlags & SourceReaderFlag.EndOfStream) != 0) throw new InvalidDataException("The clip has no video frames.");
        } while (primed is null);
        using var firstVideo = primed;
        using var videoInput = reader.GetCurrentMediaType(SourceReaderIndex.FirstVideoStream);
        var directNvenc = !AvoidDirectEncoder && NvencH264Session.IsNvidia(device);
        var separate = clipAudio is not null && (clipAudio.Tracks.Count > 1 || sourceLayout is not null) ? clipAudio.Tracks.Count : 0;
        if (edit is null) separate = SharedTracks(maximumBytes, duration, separate);
        var compressionProfile = quality.Profile();
        var maximumHeight = edit is not null ? 2160 : compressionProfile.Height;
        var cropWidth = crop.Right - crop.Left; var cropHeight = crop.Bottom - crop.Top;
        var scale = Math.Min(1.0, Math.Min((edit is null ? compressionProfile.Width : 3840.0) / cropWidth, maximumHeight / (double)cropHeight));
        var outputWidth = Math.Max(2, (int)(cropWidth * scale) & ~1);
        var outputHeight = Math.Max(2, (int)(cropHeight * scale) & ~1);
        var rate = nativeVideo.GetUInt64(MediaTypeAttributeKeys.FrameRate);
        var frameRate = (int)Math.Clamp(Math.Ceiling((rate >> 32) / (double)(uint)rate), 1,
            edit is null ? maximumFrameRate : outputHeight > 1440 ? RecordingQuality.Uhd.MaximumFrameRate() : VideoFrameRate.Maximum);
        bitrate ??= edit is not null
            ? EditVideoBitrate(nativeVideo, source, duration, outputWidth, outputHeight, frameRate)
            : VideoBitrate(maximumBytes, duration, audioFormat is not null, quality, separate, fillBudget: fillBudget, maximumFrameRate: maximumFrameRate);
        if (edit is not null && outputHeight > 1440) bitrate = Math.Max(bitrate ?? 0, RecordingQuality.Uhd.Profile().Bitrate);
        using var outputType = MediaFactory.MFCreateMediaType();
        outputType.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError();
        outputType.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.H264).CheckError();
        outputType.Set(MediaTypeAttributeKeys.AvgBitrate, bitrate.Value).CheckError();
        outputType.Set(MediaTypeAttributeKeys.InterlaceMode, (uint)VideoInterlaceMode.Progressive).CheckError();
        MediaFactory.MFSetAttributeSize(outputType, MediaTypeAttributeKeys.FrameSize, (uint)outputWidth, (uint)outputHeight).CheckError();
        MediaFactory.MFSetAttributeRatio(outputType, MediaTypeAttributeKeys.FrameRate, (uint)frameRate, 1).CheckError();
        MediaFactory.MFSetAttributeRatio(outputType, MediaTypeAttributeKeys.PixelAspectRatio, 1, 1).CheckError();
        var decodedSize = videoInput.GetUInt64(MediaTypeAttributeKeys.FrameSize);
        using var dynamicInput = !directNvenc && (edit?.Crop != new VideoCrop() || edit?.DynamicFraming==true || edit?.Filters is { Count: > 0 } || edit?.HasOverlays==true) ? Nv12Type(outputWidth, outputHeight, frameRate) : null;
        using var dynamicCrop = dynamicInput is null ? null : new GpuVideoProcessor(device, (int)(decodedSize >> 32), (int)(uint)decodedSize, outputWidth, outputHeight, frameRate, crop, false, highQuality: true);
        using var colourFilter = !directNvenc && edit?.Filters is {Count:>0} ? new Nv12ColourFilter(device) : null;
        using var overlay = edit?.HasOverlays == true ? new Nv12Overlay(device, edit, width, height) : null;
        using var dynamicSurface = dynamicInput is null ? null : new DecodedVideoSurface(device, videoInput);
        using var videoSamplesPool = directNvenc ? null : new GpuVideoSamplePool(manager, dynamicInput ?? videoInput);
        using var nvenc = directNvenc ? new NvencH264Session(device, (int)(decodedSize >> 32), (int)(uint)decodedSize,
            outputWidth, outputHeight, frameRate, bitrate.Value, crop, rgbInput: false, profile: NvencProfile.OfflineQuality) : null;
        using var directType = nvenc?.CreateMediaType();
        using var writeAttributes = MediaFactory.MFCreateAttributes(3);
        writeAttributes.Set(SinkWriterAttributeKeys.D3DManager, manager).CheckError();
        writeAttributes.Set(SinkWriterAttributeKeys.ReadwriteEnableHardwareTransforms, directNvenc ? 0u : 1u).CheckError();
        writeAttributes.Set(SinkWriterAttributeKeys.DisableThrottling, 1u).CheckError();
        using var writer = MediaFactory.MFCreateSinkWriterFromURL(destination, null, writeAttributes);
        var videoStream = writer.AddStream(directType ?? outputType);
        if (nvenc is not null)
        {
            writer.SetInputMediaType(videoStream, directType!, null);
        }
        else
        {
            using var encodingParameters = MediaFoundationSinkWriterEncoder.CreateMfEncodingParameters(bitrate.Value, frameRate, offlineQuality: true);
            try { writer.SetInputMediaType(videoStream, dynamicInput ?? videoInput, encodingParameters); }
            catch (SharpGen.Runtime.SharpGenException) { writer.SetInputMediaType(videoStream, dynamicInput ?? videoInput, null); }
        }
        using var nvencVideo = nvenc is null ? null : new NvencTranscodeStream(device, nvenc, writer, videoStream, videoInput,
            edit is null ? frameRate : outputHeight > 1440 ? RecordingQuality.Uhd.MaximumFrameRate() : VideoFrameRate.Maximum,
            edit?.DynamicFraming==true ? time => edit.CropAt(edit.SourceAt(time / (double)TimeSpan.TicksPerSecond)).Pixels(width, height) : null,
            edit?.Filters is { Count: > 0 } ? time=>edit.FilterAt(edit.SourceAt(time/(double)TimeSpan.TicksPerSecond)):null,
            overlay, overlay is null ? null : time => edit!.SourceAt(time / (double)TimeSpan.TicksPerSecond));
        var audioStream = -1;
        var sourceStreams = new List<ClipAudioTrack>();
        // The full mix is the first audio track: browsers and Discord play only that one.
        if (audioFormat is not null)
        {
            using var pcm = Mp4Remuxer.CreatePcmType(audioFormat);
            // Windows prefers the highest-bitrate audio stream as its default.
            // Keep the compatibility mix above the retained sources.
            using var aac = Mp4Remuxer.CreateAacType(audioFormat with { SampleRate = audioFormat.SampleRate is 44100 or 48000 ? audioFormat.SampleRate : 48000 },
                separate == 0 ? 96_000u : edit is null ? SharedMixBits : 192_000u);
            audioStream = writer.AddStream(aac); writer.SetInputMediaType(audioStream, pcm, null);
        }
        if (separate > 0)
        foreach (var track in clipAudio!.Tracks)
        {
            using var pcm = Mp4Remuxer.CreatePcmType(new AudioPcmFormat(48000, 2));
            using var aac = Mp4Remuxer.CreateAacType(new AudioPcmFormat(48000, 2), edit is null ? SharedTrackBits : 128_000);
            var stream = writer.AddStream(aac); writer.SetInputMediaType(stream, pcm, null);
            sourceStreams.Add(new ClipAudioTrack(stream, track.Name, edit is null?1:edit.TrackGains?.GetValueOrDefault(track.Stream, track.Gain) ?? track.Gain));
        }
        writer.BeginWriting();
        if (nvenc is null && dynamicCrop is null && edit?.Crop != new VideoCrop() && edit is not null) ConfigureCrop(writer, videoStream, crop, outputWidth, outputHeight);
        var encoder = nvenc is null ? MediaFoundationSinkWriterEncoder.DescribeEncoder(writer, videoStream) : NvencH264Session.Description;
        if (nvenc is null) MediaFoundationSinkWriterEncoder.RequireHardwareWhenAvailable(encoder);
        log.Info("compression_started", new { attempt, encoder, outputWidth, outputHeight, videoBitrate = bitrate, maximumBytes });
        var mapping = new Dictionary<int, int> { [primedStream] = videoStream };
        var ended = new HashSet<int>();
        if ((primedFlags & SourceReaderFlag.EndOfStream) != 0) ended.Add(primedStream);
        var lastProgress = -1;
        var audioPacket = clipAudio?.ReadPacket(token: token);
        IMFSample? preStartFallback = null;
        var videoSamples = 0;
        try
        {
            WriteEditedAudio(firstVideo.SampleTime);
            if (Submit(firstVideo, videoStream)) videoSamples++;
            firstVideo.Dispose();
            while (ended.Count < (audioStream >= 0 && clipAudio is null ? 2 : 1))
            {
                token.ThrowIfCancellationRequested();
                using var sample = reader.ReadSample(SourceReaderIndex.AnyStream, SourceReaderControlFlag.None, out var actual, out var flags, out var timestamp);
                if ((flags & SourceReaderFlag.Error) != 0) throw new InvalidDataException("Decoding the selected clip failed.");
                if (!mapping.TryGetValue(actual, out var stream))
                {
                    using var type = reader.GetNativeMediaType((SourceReaderIndex)actual, 0);
                    stream = type.GetGUID(MediaTypeAttributeKeys.MajorType) == MediaTypeGuids.Video ? videoStream : audioStream;
                    mapping.Add(actual, stream);
                }
                if ((flags & SourceReaderFlag.CurrentMediaTypeChanged) != 0)
                {
                    // Decoders commonly complete color/stride negotiation on their
                    // first sample. Accept that when the actual sample layout agrees.
                    using var current = reader.GetCurrentMediaType((SourceReaderIndex)actual);
                    var compatible = stream == videoStream
                        ? current.GetGUID(MediaTypeAttributeKeys.Subtype) == VideoFormatGuids.NV12 &&
                          current.GetUInt64(MediaTypeAttributeKeys.FrameSize) == videoInput.GetUInt64(MediaTypeAttributeKeys.FrameSize)
                        : audioFormat is not null && current.GetGUID(MediaTypeAttributeKeys.Subtype) == AudioFormatGuids.Pcm &&
                          current.GetUInt32(MediaTypeAttributeKeys.AudioSamplesPerSecond) == audioFormat.SampleRate &&
                          current.GetUInt32(MediaTypeAttributeKeys.AudioNumChannels) == audioFormat.Channels &&
                          current.GetUInt32(MediaTypeAttributeKeys.AudioBitsPerSample) == 16;
                    if (!compatible)
                    {
                        log.Info("compression_format_changed", new { stream, actual, timestamp,
                            subtype = current.GetGUID(MediaTypeAttributeKeys.Subtype),
                            videoSize = stream == videoStream ? current.GetUInt64(MediaTypeAttributeKeys.FrameSize) : 0,
                            expectedVideoSize = videoInput.GetUInt64(MediaTypeAttributeKeys.FrameSize) });
                        throw new NotSupportedException("The clip changes media format while playing.");
                    }
                }
                if (sample is not null && sample.SampleTime >= 0)
                {
                    if (stream == videoStream) WriteEditedAudio(sample.SampleTime);
                    if (Submit(sample, stream) && stream == videoStream) videoSamples++;
                }
                if ((flags & SourceReaderFlag.EndOfStream) != 0) ended.Add(actual);
                if (timestamp >= end) ended.Add(actual);
                var percent = (int)Math.Clamp((timestamp - start) * 100.0 / (end - start), 0, 99);
                if (percent > lastProgress) { lastProgress = percent; progress?.Report(new VideoExportProgress(percent, attempt)); }
            }
            if (videoSamples == 0 && preStartFallback is not null)
            {
                using var fallback = preStartFallback;
                preStartFallback = null;
                fallback.SampleTime = start;
                fallback.SampleDuration = Math.Max(1, end - start);
                if (Submit(fallback, videoStream)) videoSamples++;
            }
            if (videoSamples == 0) throw new InvalidDataException("The clip has no decodable video frames.");
        }
        finally { preStartFallback?.Dispose(); }
        WriteEditedAudio(long.MaxValue);
        token.ThrowIfCancellationRequested(); nvencVideo?.Complete(); nvenc?.Complete(); writer.Finalize(); token.ThrowIfCancellationRequested();
        writer.Dispose();
        if (sourceStreams.Count > 0) ClipAudioLayout.AppendFromSink(destination, audioStream, sourceStreams, edit?.Volume??1, edit?.Processing??clipAudio?.Processing);
        return encoder;

        void WriteEditedAudio(long until)
        {
            if (edit is not null && until != long.MaxValue) until = (long)Math.Round(edit.OutputAt(until / (double)TimeSpan.TicksPerSecond) * TimeSpan.TicksPerSecond);
            while (audioPacket is not null && audioPacket.Time <= until)
            {
                token.ThrowIfCancellationRequested();
                using (var mixed = PcmSample(audioPacket.Mixed, audioPacket.Time, audioPacket.Duration))
                    writer.WriteSample(audioStream, mixed);
                for (var i = 0; i < sourceStreams.Count; i++)
                {
                    using var raw = PcmSample(edit is null?ApplySharedGain(audioPacket.Sources[i],clipAudio!.Tracks[i].Gain*clipAudio.MasterGain):audioPacket.Sources[i], audioPacket.Time, audioPacket.Duration);
                    writer.WriteSample(sourceStreams[i].Stream, raw);
                }
                audioPacket = clipAudio!.ReadPacket(token: token);
            }
        }

        bool Submit(IMFSample sample, int stream)
        {
            var time = sample.SampleTime; var stop = checked(time + sample.SampleDuration);
            if (stop <= start)
            {
                if (stream == videoStream && videoSamples == 0)
                {
                    preStartFallback?.Dispose();
                    preStartFallback = sample.QueryInterface<IMFSample>();
                }
                return false;
            }
            if (time >= end) return false;
            if (stream == videoStream && !ReferenceEquals(sample, preStartFallback)) { preStartFallback?.Dispose(); preStartFallback = null; }
            sample.SampleTime = edit is null ? Math.Max(time, start) - start : (long)Math.Round(edit.OutputAt(Math.Max(time, start) / (double)TimeSpan.TicksPerSecond) * TimeSpan.TicksPerSecond);
            var mappedEnd = edit is null ? Math.Min(stop, end) - start : (long)Math.Round(edit.OutputAt(Math.Min(stop, end) / (double)TimeSpan.TicksPerSecond) * TimeSpan.TicksPerSecond);
            var mappedDuration = mappedEnd - sample.SampleTime;
            if (stream == videoStream && mappedDuration < 10_000 && (videoSamples > 0 || mappedDuration <= 0)) return false;
            sample.SampleDuration = Math.Max(1, mappedDuration);
            if (stream == videoStream && nvencVideo is not null) return nvencVideo.Submit(sample);
            if (stream == videoStream && dynamicCrop is not null)
            {
                using var decoded = dynamicSurface!.Read(sample);
                dynamicCrop.SetCrop(edit!.CropAt(Math.Max(time, start) / (double)TimeSpan.TicksPerSecond).Pixels(width, height));
                var filtered=colourFilter is null?(decoded.Texture,decoded.Subresource):colourFilter.Apply(decoded.Texture,decoded.Subresource,edit.FilterAt(Math.Max(time,start)/(double)TimeSpan.TicksPerSecond));
                var at = Math.Max(time, start) / (double)TimeSpan.TicksPerSecond;
                if (overlay is not null) filtered = overlay.Hide(filtered.Item1, filtered.Item2, at, owned: !ReferenceEquals(filtered.Item1, decoded.Texture));
                dynamicCrop.Process(filtered.Item1, filtered.Item2);
                overlay?.Write(dynamicCrop.Output, at);
                WriteGpuSample(device, videoSamplesPool!, writer, stream, dynamicCrop.Output, sample.SampleTime, sample.SampleDuration, token);
                return true;
            }
            if (stream == videoStream)
            {
                using var buffer = sample.GetBufferByIndex(0);
                using var dxgi = buffer.QueryInterfaceOrNull<IMFDXGIBuffer>();
                if (dxgi is not null)
                {
                    // Do not let the writer retain the decoder's finite surface pool.
                    // Copy the decoded NV12 texture on the GPU into an owned sample.
                    var wait = Stopwatch.GetTimestamp();
                    IMFSample? copy;
                    while ((copy = videoSamplesPool!.TryAllocate()) is null)
                    {
                        token.ThrowIfCancellationRequested();
                        if (Stopwatch.GetElapsedTime(wait) > TimeSpan.FromSeconds(5)) throw new IOException("The export encoder stopped releasing video surfaces.");
                        Thread.Sleep(5);
                    }
                    using (copy)
                    using (var targetBuffer = copy.GetBufferByIndex(0))
                    using (var targetDxgi = targetBuffer.QueryInterface<IMFDXGIBuffer>())
                    using (var sourceTexture = new ID3D11Texture2D(dxgi.GetResource(typeof(ID3D11Texture2D).GUID)))
                    using (var targetTexture = new ID3D11Texture2D(targetDxgi.GetResource(typeof(ID3D11Texture2D).GUID)))
                    {
                        device.CopyTexture(sourceTexture, dxgi.SubresourceIndex, targetTexture);
                        targetBuffer.CurrentLength = buffer.CurrentLength;
                        copy.DeleteAllItems();
                        sample.CopyAllItems(copy);
                        copy.SampleTime = sample.SampleTime; copy.SampleDuration = sample.SampleDuration;
                        writer.WriteSample(stream, copy);
                    }
                    return true;
                }
            }
            writer.WriteSample(stream, sample);
            return true;
        }
    }

    private static uint EditVideoBitrate(IMFMediaType nativeVideo, string source, TimeSpan duration, int outputWidth, int outputHeight, int frameRate)
    {
        uint sourceBitrate = 0;
        try { sourceBitrate = nativeVideo.GetUInt32(MediaTypeAttributeKeys.AvgBitrate); }
        catch (SharpGen.Runtime.SharpGenException) { }
        if (sourceBitrate == 0)
        {
            var seconds = Math.Max(0.1, duration.TotalSeconds);
            sourceBitrate = (uint)Math.Clamp(new FileInfo(source).Length * 8.0 / seconds, 1_000_000, 80_000_000);
        }
        uint baseFloor = outputHeight <= 720 ? 8_000_000u : outputHeight <= 1080 ? 18_000_000u : outputHeight <= 1440 ? 28_000_000u : 50_000_000u;
        var fpsFloor = (uint)Math.Round(baseFloor * Math.Clamp(frameRate / 60d, 0.5, 2.5));
        return Math.Clamp(Math.Max(fpsFloor, sourceBitrate), 4_000_000u, 80_000_000u);
    }

    internal static IMFSample PcmSample(byte[] pcm, long time, long duration)
    {
        using var buffer = MediaFactory.MFCreateMemoryBuffer(pcm.Length);
        buffer.Lock(out var pointer, out _, out _);
        try { Marshal.Copy(pcm, 0, pointer, pcm.Length); } finally { buffer.Unlock(); }
        buffer.CurrentLength = pcm.Length;
        var sample = MediaFactory.MFCreateSample();
        try { sample.AddBuffer(buffer); sample.SampleTime = time; sample.SampleDuration = duration; return sample; }
        catch { sample.Dispose(); throw; }
    }
    internal static IMFMediaType Nv12Type(int width, int height, int fps)
    {
        var type = MediaFactory.MFCreateMediaType();
        type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError(); type.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.NV12).CheckError();
        MediaFactory.MFSetAttributeSize(type, MediaTypeAttributeKeys.FrameSize, (uint)width, (uint)height).CheckError();
        MediaFactory.MFSetAttributeRatio(type, MediaTypeAttributeKeys.FrameRate, (uint)fps, 1).CheckError();
        MediaFactory.MFSetAttributeRatio(type, MediaTypeAttributeKeys.PixelAspectRatio, 1, 1).CheckError();
        type.Set(MediaTypeAttributeKeys.InterlaceMode, (uint)VideoInterlaceMode.Progressive).CheckError(); return type;
    }
    internal static void WriteGpuSample(CaptureDevice device, GpuVideoSamplePool pool, IMFSinkWriter writer, int stream, ID3D11Texture2D texture, long time, long duration, CancellationToken token)
    {
        var wait = Stopwatch.GetTimestamp(); IMFSample? sample;
        while ((sample = pool.TryAllocate()) is null) { token.ThrowIfCancellationRequested(); if (Stopwatch.GetElapsedTime(wait).TotalSeconds > 5) throw new IOException("The export encoder stopped releasing surfaces."); Thread.Sleep(5); }
        using (sample)
        using (var buffer = sample.GetBufferByIndex(0))
        using (var dxgi = buffer.QueryInterface<IMFDXGIBuffer>())
        using (var target = new ID3D11Texture2D(dxgi.GetResource(typeof(ID3D11Texture2D).GUID)))
        {
            device.CopyTexture(texture, 0, target); buffer.CurrentLength = checked((int)(texture.Description.Width * texture.Description.Height * 3 / 2)); sample.SampleTime = time; sample.SampleDuration = duration; writer.WriteSample(stream, sample);
        }
    }

    private static void ConfigureCrop(IMFSinkWriter writer, int stream, RawRect crop, int width, int height)
    {
        using var extended = writer.QueryInterface<IMFSinkWriterEx>();
        for (var index = 0; ; index++)
        {
            IMFTransform transform;
            try { extended.GetTransformForStream(stream, index, out _, out transform); }
            catch (SharpGen.Runtime.SharpGenException error) when (error.ResultCode == ResultCode.Invalidindex)
            { throw new NotSupportedException("The Windows video processor does not expose GPU cropping on this device.", error); }
            using (transform)
            using (var processor = transform.QueryInterfaceOrNull<IMFVideoProcessorControl>())
            {
                if (processor is null) continue;
                processor.SetSourceRectangle(crop);
                processor.SetDestinationRectangle(new RawRect(0, 0, width, height));
                return;
            }
        }
    }

}

