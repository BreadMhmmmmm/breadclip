using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using Vortice.MediaFoundation;

internal static class EncoderShutdownProbe
{
    internal static void Run(string directory)
    {
        if (Directory.Exists(directory)) throw new IOException("Choose a new directory.");
        Directory.CreateDirectory(directory);
        using var runtime = new MediaFoundationRuntime();
        using var device = new CaptureDevice();
        using var manager = MediaFactory.MFCreateDXGIDeviceManager(); manager.ResetDevice(device.NativeDevice).CheckError();
        using var attributes = MediaFactory.MFCreateAttributes(3);
        attributes.Set(SinkWriterAttributeKeys.D3DManager, manager).CheckError();
        attributes.Set(SinkWriterAttributeKeys.ReadwriteEnableHardwareTransforms, 1u).CheckError();
        attributes.Set(SinkWriterAttributeKeys.DisableThrottling, 1u).CheckError();
        using var input = Video(VideoFormatGuids.Argb32); using var output = Video(VideoFormatGuids.H264);
        output.Set(MediaTypeAttributeKeys.AvgBitrate, 1_000_000u).CheckError();
        using var pool = new GpuVideoSamplePool(manager, input);
        using var writer = MediaFactory.MFCreateSinkWriterFromURL(Path.Combine(directory, "probe.mp4"), null, attributes);
        var stream = writer.AddStream(output); writer.SetInputMediaType(stream, input, null); writer.BeginWriting();
        Console.WriteLine(MediaFoundationSinkWriterEncoder.DescribeEncoder(writer, stream));
        using var extended = writer.QueryInterface<IMFSinkWriterEx>();
        IMFTransform? encoder = null;
        for (var i = 0; i < 8; i++)
        {
            extended.GetTransformForStream(stream, i, out _, out var transform);
            using var type = transform.GetOutputCurrentType(0);
            if (type.GetGUID(MediaTypeAttributeKeys.Subtype) == VideoFormatGuids.H264) { encoder = transform; break; }
            transform.Dispose();
        }
        using var heldEncoder = encoder ?? throw new InvalidDataException("No encoder found.");
        using var shutdown = encoder.QueryInterfaceOrNull<IMFShutdown>();
        if (shutdown is null) { Console.WriteLine("Encoder has no IMFShutdown."); return; }
        State("after BeginWriting");
        for (var i = 0; i < 6; i++)
        {
            using var sample = pool.TryAllocate() ?? throw new IOException("No sample.");
            using var buffer = sample.GetBufferByIndex(0); buffer.CurrentLength = 1280 * 720 * 4;
            sample.SampleTime = i * TimeSpan.TicksPerSecond / 30; sample.SampleDuration = TimeSpan.TicksPerSecond / 30;
            writer.WriteSample(stream, sample);
        }
        writer.Finalize(); State("after Finalize");
        extended.Dispose(); writer.Dispose(); State("after writer Release");
        shutdown.Shutdown(); State("after explicit Shutdown");
        void State(string stage)
        {
            try { Console.WriteLine($"{stage}: {shutdown.ShutdownStatus}"); }
            catch (Exception error) { Console.WriteLine($"{stage}: {error.GetType().Name} HRESULT 0x{error.HResult:X8}"); }
        }
    }
    private static IMFMediaType Video(Guid subtype)
    {
        var type = MediaFactory.MFCreateMediaType();
        type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError(); type.Set(MediaTypeAttributeKeys.Subtype, subtype).CheckError();
        type.Set(MediaTypeAttributeKeys.InterlaceMode, (uint)VideoInterlaceMode.Progressive).CheckError();
        MediaFactory.MFSetAttributeSize(type, MediaTypeAttributeKeys.FrameSize, 1280, 720).CheckError();
        MediaFactory.MFSetAttributeRatio(type, MediaTypeAttributeKeys.FrameRate, 30, 1).CheckError();
        MediaFactory.MFSetAttributeRatio(type, MediaTypeAttributeKeys.PixelAspectRatio, 1, 1).CheckError(); return type;
    }
}
