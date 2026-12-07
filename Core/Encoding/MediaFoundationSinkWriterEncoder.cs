using System.Diagnostics;
using System.Threading.Channels;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using Vortice.Direct3D11;
using Vortice.MediaFoundation;

namespace InstantReplay.Poc.Encoding;

internal sealed class MediaFoundationSinkWriterEncoder(CaptureDevice device, RecorderStats stats,
    int frameRate = VideoFrameRate.Default, RecordingQuality quality = RecordingQuality.Balanced) : IVideoEncoder
{
    private readonly int _frameRate = quality.ValidateFrameRate(frameRate);
    private static readonly Lazy<string[]> HardwareEncoders = new(FindHardwareEncoders);
    public string Description { get; private set; } = "Media Foundation H.264";
    public TimeSpan SetupTime { get; private set; }
    public TimeSpan FinalizationTime { get; private set; }
    public TimeSpan WriterReleaseTime { get; private set; }
    public TimeSpan MaximumGpuCopyTime { get; private set; }
    public TimeSpan MaximumSubmissionTime { get; private set; }
    public Dictionary<string, double> SetupStagesMs { get; } = [];

    public (int Width, int Height) OutputSize(int width, int height)
    {
        var profile = quality.Profile();
        var scale = Math.Min(1.0, Math.Min(profile.Width / (double)width, profile.Height / (double)height));
        return ((int)(width * scale) & ~1, (int)(height * scale) & ~1);
    }

    public async Task EncodeAsync(IFrameSource source, Display display, string output)
    {
        if (File.Exists(output)) throw new IOException($"Output already exists: {output}");
        var partialOutput = $"{output}.{Guid.NewGuid():N}.partial.mp4";
        var setupStart = Stopwatch.GetTimestamp();
        var stageStart = setupStart;
        SetupStagesMs.Clear();
        MediaFactory.MFStartup().CheckError();
        try
        {
            RecordSetupStage("mediaFoundation", ref stageStart);
            var size = OutputSize(display.Width, display.Height);
            using var manager = MediaFactory.MFCreateDXGIDeviceManager();
            manager.ResetDevice(device.NativeDevice).CheckError();
            using var attributes = MediaFactory.MFCreateAttributes(3);
            attributes.Set(SinkWriterAttributeKeys.D3DManager, manager).CheckError();
            attributes.Set(SinkWriterAttributeKeys.ReadwriteEnableHardwareTransforms, 1u).CheckError();
            attributes.Set(SinkWriterAttributeKeys.DisableThrottling, 1u).CheckError();

            using var outputType = CreateVideoType(VideoFormatGuids.H264, size.Width, size.Height);
            outputType.Set(MediaTypeAttributeKeys.AvgBitrate, quality.BitrateFor(frameRate)).CheckError();
            // AMD/Intel hardware encoders consume NV12. Convert on our GPU
            // explicitly instead of relying on the sink's RGB conversion chain.
            using var inputType = CreateVideoType(VideoFormatGuids.NV12, size.Width, size.Height);
            using var processor = new GpuVideoProcessor(device,display.Width,display.Height,size.Width,size.Height,_frameRate,new(0,0,display.Width,display.Height),rgbInput:true);
            RecordSetupStage("deviceAndMediaTypes", ref stageStart);
            using var samples = new GpuVideoSamplePool(manager, inputType);
            RecordSetupStage("sampleAllocator", ref stageStart);
            long releaseStart;
            {
                using var writer = MediaFactory.MFCreateSinkWriterFromURL(partialOutput, null, attributes);
                var stream = writer.AddStream(outputType);
                RecordSetupStage("sinkWriter", ref stageStart);
                writer.SetInputMediaType(stream, inputType, null);
                RecordSetupStage("inputType", ref stageStart);
                PreserveFrameCadence(writer, stream);
                RecordSetupStage("videoProcessor", ref stageStart);
                writer.BeginWriting();
                RecordSetupStage("beginWriting", ref stageStart);
                Description = DescribeEncoder(writer, stream);
                RequireHardwareWhenAvailable(Description);
                RecordSetupStage("encoderIdentification", ref stageStart);
                SetupTime = Stopwatch.GetElapsedTime(setupStart);

                await VideoFramePump.RunAsync(source, (frame, duration, last) =>
                    WriteFrameAsync(writer, stream, samples, processor, frame, duration, source.StartTimestamp, last));
                var finalizationStart = Stopwatch.GetTimestamp();
                writer.Finalize();
                FinalizationTime = Stopwatch.GetElapsedTime(finalizationStart);
                releaseStart = Stopwatch.GetTimestamp();
            }
            WriterReleaseTime = Stopwatch.GetElapsedTime(releaseStart);
            File.Move(partialOutput, output);
        }
        catch (ChannelClosedException ex) when (ex.InnerException is null)
        {
            TryDeletePartial(partialOutput, ex);
            throw new IOException("No capture frames were available for encoding.", ex);
        }
        catch (Exception ex)
        {
            TryDeletePartial(partialOutput, ex);
            throw;
        }
        finally
        {
            MediaFactory.MFShutdown().CheckError();
        }
    }

    private void RecordSetupStage(string name, ref long start)
    {
        var end = Stopwatch.GetTimestamp();
        SetupStagesMs.Add(name, Stopwatch.GetElapsedTime(start, end).TotalMilliseconds);
        start = end;
    }

    private static void PreserveFrameCadence(IMFSinkWriter writer, int stream)
    {
        using var extended = writer.QueryInterface<IMFSinkWriterEx>();
        for (var index = 0; ; index++)
        {
            IMFTransform transform;
            try { extended.GetTransformForStream(stream, index, out _, out transform); }
            catch (SharpGen.Runtime.SharpGenException error) when (error.ResultCode == Vortice.MediaFoundation.ResultCode.Invalidindex)
            {
                return;
            }
            using (transform)
            {
                using var processor = transform.QueryInterfaceOrNull<IMFVideoProcessorControl>();
                if (processor is null) continue;
                using var attributes = transform.Attributes;
                // Keep the supplied timestamps/durations instead of encoding repeated frames
                // to pad sparse capture delivery to the media type's nominal frame-rate cap.
                attributes.Set(MediaAttributeKeys.XvpDisableFrcGuid, 1u).CheckError();
            }
        }
    }

    private static void TryDeletePartial(string path, Exception original)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception cleanup) { throw new AggregateException("Encoding failed and its incomplete MP4 could not be removed.", original, cleanup); }
    }

    private IMFMediaType CreateVideoType(Guid subtype, int width, int height)
    {
        var type = MediaFactory.MFCreateMediaType();
        type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError();
        type.Set(MediaTypeAttributeKeys.Subtype, subtype).CheckError();
        type.Set(MediaTypeAttributeKeys.InterlaceMode, (uint)VideoInterlaceMode.Progressive).CheckError();
        MediaFactory.MFSetAttributeSize(type, MediaTypeAttributeKeys.FrameSize, (uint)width, (uint)height).CheckError();
        MediaFactory.MFSetAttributeRatio(type, MediaTypeAttributeKeys.FrameRate, (uint)_frameRate, 1).CheckError();
        MediaFactory.MFSetAttributeRatio(type, MediaTypeAttributeKeys.PixelAspectRatio, 1, 1).CheckError();
        return type;
    }

    private async ValueTask WriteFrameAsync(IMFSinkWriter writer, int stream, GpuVideoSamplePool samples, GpuVideoProcessor processor,
        CapturedFrame frame, TimeSpan duration, TimeSpan startOffset, bool finalFrame)
    {
        using var capturedTexture = D3DTextureInterop.GetTexture(frame.Frame.Surface);
        var sample = samples.TryAllocate();
        if (sample is null && finalFrame)
        {
            // Keep the segment endpoint intact, while bounding shutdown delay if the encoder stalls.
            var wait = Stopwatch.StartNew();
            while (sample is null && wait.Elapsed < TimeSpan.FromSeconds(2))
            {
                await Task.Delay(5);
                sample = samples.TryAllocate();
            }
            if (sample is null) throw new IOException("The encoder stopped releasing video surfaces.");
        }
        if (sample is null)
        {
            stats.DroppedForBackpressure();
            return;
        }
        using var ownedSample = sample;
        using var buffer = sample.GetBufferByIndex(0);
        using var dxgi = buffer.QueryInterface<IMFDXGIBuffer>();
        using var texture = new ID3D11Texture2D(dxgi.GetResource(typeof(ID3D11Texture2D).GUID));
        // Native allocation recycles the texture only after the writer releases its sample.
        var copyStart = Stopwatch.GetTimestamp();
        processor.Process(capturedTexture,0);
        device.CopyTexture(processor.Output, 0, texture);
        var copyTime = Stopwatch.GetElapsedTime(copyStart);
        if (copyTime > MaximumGpuCopyTime) MaximumGpuCopyTime = copyTime;
        buffer.CurrentLength = checked((int)(texture.Description.Width * texture.Description.Height * 3 / 2));
        sample.SampleTime = (frame.Timestamp - startOffset).Ticks;
        sample.SampleDuration = duration.Ticks;
        var start = Stopwatch.GetTimestamp();
        writer.WriteSample(stream, sample);
        var submissionTime = Stopwatch.GetElapsedTime(start);
        if (submissionTime > MaximumSubmissionTime) MaximumSubmissionTime = submissionTime;
        stats.Submitted(submissionTime);
    }

    internal static string DescribeEncoder(IMFSinkWriter writer, int stream)
    {
        using var extended = writer.QueryInterface<IMFSinkWriterEx>();
        for (var index = 0; index < 8; index++)
        {
            IMFTransform transform;
            try
            {
                extended.GetTransformForStream(stream, index, out _, out transform);
            }
            catch (SharpGen.Runtime.SharpGenException) { break; }
            using (transform)
            {
                try
                {
                    using var current = transform.GetOutputCurrentType(0);
                    if (current.GetGUID(MediaTypeAttributeKeys.Subtype) != VideoFormatGuids.H264) continue;
                    using var attributes = transform.Attributes;
                    var name = TryReadAttributeString(attributes, TransformAttributeKeys.MftFriendlyNameAttribute)
                        ?? TryReadAttributeString(attributes, TransformAttributeKeys.MftEnumHardwareUrlAttribute);
                    if (name is not null) return name;
                }
                catch (SharpGen.Runtime.SharpGenException) { /* This transform may not expose a negotiated type or name. */ }
            }
        }
        return "Media Foundation H.264 (transform name unavailable)";
    }

    private static string? TryReadAttributeString(IMFAttributes attributes, Guid key)
    {
        try
        {
            var value = attributes.GetString(key);
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
        catch (SharpGen.Runtime.SharpGenException) { return null; }
    }

    internal static void RequireHardwareWhenAvailable(string selected) =>
        ValidateHardwareSelection(selected, HardwareEncoders.Value);

    internal static void ValidateHardwareSelection(string selected, IReadOnlyCollection<string> available)
    {
        if (available.Count == 0) throw new NotSupportedException("No hardware H.264 encoder could be identified. Install or update the graphics manufacturer's driver. Bread Clip requires hardware video encoding.");
        if (!available.Contains(selected, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException($"A hardware H.264 encoder is available, but Media Foundation selected {selected}.");
    }

    private static string[] FindHardwareEncoders()
    {
        var output = new RegisterTypeInfo { GuidMajorType = MediaTypeGuids.Video, GuidSubtype = VideoFormatGuids.H264 };
        using var hardware = MediaFactory.MFTEnumEx(TransformCategoryGuids.VideoEncoder,
            (uint)(EnumFlag.EnumFlagHardware | EnumFlag.EnumFlagAsyncmft | EnumFlag.EnumFlagSortandfilter), null, output);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var encoder in hardware)
        {
            using (encoder)
            {
                if (TryReadAttributeString(encoder, TransformAttributeKeys.MftFriendlyNameAttribute) is { } friendly)
                    names.Add(friendly);
                if (TryReadAttributeString(encoder, TransformAttributeKeys.MftEnumHardwareUrlAttribute) is { } hardwareUrl)
                    names.Add(hardwareUrl);
            }
        }
        return [.. names];
    }
}
