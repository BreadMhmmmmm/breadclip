using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using SharpGen.Runtime.Win32;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using Vortice.Direct3D11;
using Vortice.Mathematics;
using Vortice.MediaFoundation;

internal static class ReorderedVideoSmoke
{
    // CODECAPI_AVEncMPVDefaultBPictureCount, Windows SDK codecapi.h.
    private static readonly Guid BPictureCount = new("8d390aac-dc5c-4200-b57f-814d04babab2");
    [DllImport("propsys.dll", ExactSpelling = true)]
    private static extern int PSCreateMemoryPropertyStore(in Guid iid, out nint store);

    public static async Task RunAsync(string directory, bool softwareFixture = false)
    {
        directory = Path.GetFullPath(directory);
        if (Directory.Exists(directory) || File.Exists(directory)) throw new IOException("Use a new evidence directory.");
        Directory.CreateDirectory(directory);
        using var runtime = new MediaFoundationRuntime();
        var sources = Directory.CreateDirectory(Path.Combine(directory, "sources")).FullName;
        var path = Path.Combine(sources, "000000.mp4");
        await GenerateAsync(path, directory, softwareFixture);
        Mp4Inspector.Inspect(path, expectAudio: false);
        var times = new List<long>();
        var decodeTimes = new List<long?>();
        using (var reader = MediaFactory.MFCreateSourceReaderFromURL(path, null))
        {
            while (true)
            {
                using var sample = reader.ReadSample(SourceReaderIndex.FirstVideoStream,
                    SourceReaderControlFlag.None, out _, out var flags, out _);
                if ((flags & SourceReaderFlag.Error) != 0) throw new InvalidDataException("Fixture source reading failed.");
                if (sample is not null)
                {
                    times.Add(sample.SampleTime);
                    var result = sample.GetUInt64(SampleAttributeKeys.DecodeTimestamp, out var decode);
                    if (result != Vortice.MediaFoundation.ResultCode.Attributenotfound) result.CheckError();
                    decodeTimes.Add(result.Success ? unchecked((long)decode) : null);
                }
                if ((flags & SourceReaderFlag.EndOfStream) != 0) break;
            }
        }
        var reordered = times.Zip(times.Skip(1)).Any(pair => pair.Second < pair.First);
        File.WriteAllText(Path.Combine(directory, "source-timing.json"), JsonSerializer.Serialize(new
        {
            requestedBFrames = 2, samples = times.Count, presentationTimes = times,
            decodeTimes, reordered
        }, new JsonSerializerOptions { WriteIndented = true }));
        if (times.Count != 90) throw new InvalidDataException("The fixture did not preserve all ninety input frames.");
        if (!reordered) throw new NotSupportedException("INCONCLUSIVE: the selected encoder did not emit reordered sample times.");
        for (var index = 1; index < 3; index++) File.Copy(path, Path.Combine(sources, $"{index:D6}.mp4"));
        var paths = Directory.GetFiles(sources, "*.mp4").OrderBy(path => path, StringComparer.Ordinal).ToArray();
        var hashes = paths.Select(path => SHA256.HashData(File.ReadAllBytes(path))).ToArray();
        var output = Path.Combine(directory, "remux.mp4");
        var rejected = false;
        try { await RemuxChecks.RunAsync(sources, output); }
        catch (NotSupportedException error) when (error.Message == "Replay export does not support H.264 segments with reordered frame timing.")
        {
            rejected = true;
        }
        if (!rejected) throw new InvalidDataException("The reordered-frame fixture did not exercise the unsupported-timing guard.");
        if (File.Exists(output)) throw new IOException("Rejected reordered video published a replay.");
        for (var index = 0; index < paths.Length; index++)
            if (!SHA256.HashData(File.ReadAllBytes(paths[index])).AsSpan().SequenceEqual(hashes[index]))
                throw new IOException("Rejected reordered video changed a source segment.");
        Console.WriteLine("PASS unsupported reordered H.264 is rejected before publication; source hashes unchanged. " +
            "This is a rejection check, not B-frame remux support.");
    }

    private static async Task GenerateAsync(string path, string directory, bool softwareFixture)
    {
        using var device = softwareFixture ? null : new CaptureDevice();
        using var manager = softwareFixture ? null : MediaFactory.MFCreateDXGIDeviceManager();
        if (manager is not null) manager.ResetDevice(device!.NativeDevice).CheckError();
        Marshal.ThrowExceptionForHR(PSCreateMemoryPropertyStore(typeof(IPropertyStore).GUID, out var pointer));
        using var encoderProperties = new IPropertyStore(pointer);
        var key = new PropertyKey(BPictureCount, 0);
        encoderProperties.SetValue(ref key, new Variant { Value = 2u });
        encoderProperties.Commit();
        using var attributes = MediaFactory.MFCreateAttributes(4);
        if (manager is not null) attributes.Set(SinkWriterAttributeKeys.D3DManager, manager).CheckError();
        attributes.Set(SinkWriterAttributeKeys.ReadwriteEnableHardwareTransforms, softwareFixture ? 0u : 1u).CheckError();
        attributes.Set(SinkWriterAttributeKeys.DisableThrottling, 1u).CheckError();
        attributes.Set(SinkWriterAttributeKeys.EncoderConfig, encoderProperties).CheckError();
        using var output = VideoType(VideoFormatGuids.H264);
        output.Set(MediaTypeAttributeKeys.AvgBitrate, 500_000u).CheckError();
        output.Set(MediaTypeAttributeKeys.Mpeg2Profile, 77u).CheckError(); // Main permits B pictures.
        using var input = VideoType(VideoFormatGuids.Argb32);
        using var pool = manager is null ? null : new GpuVideoSamplePool(manager, input);
        using var writer = MediaFactory.MFCreateSinkWriterFromURL(path, null, attributes);
        var stream = writer.AddStream(output);
        writer.SetInputMediaType(stream, input, null);
        writer.BeginWriting();
        using var extended = writer.QueryInterface<IMFSinkWriterEx>();
        string? encoderName = null;
        string? hardwareUrl = null;
        Guid? encoderClsid = null;
        string? registeredEncoderName = null;
        for (var index = 0; index < 8; index++)
        {
            IMFTransform transform;
            try { extended.GetTransformForStream(stream, index, out _, out transform); }
            catch (SharpGen.Runtime.SharpGenException error) when (error.ResultCode == Vortice.MediaFoundation.ResultCode.Invalidindex) { break; }
            using (transform)
            using (var media = transform.GetOutputCurrentType(0))
            {
                if (media.GetGUID(MediaTypeAttributeKeys.Subtype) != VideoFormatGuids.H264) continue;
                using var properties = transform.Attributes;
                encoderName = properties.GetString(TransformAttributeKeys.MftFriendlyNameAttribute);
                try { hardwareUrl = properties.GetString(TransformAttributeKeys.MftEnumHardwareUrlAttribute); }
                catch (SharpGen.Runtime.SharpGenException error) when (error.ResultCode == Vortice.MediaFoundation.ResultCode.Attributenotfound) { }
                break;
            }
        }
        if (softwareFixture)
        {
            // The instantiated MFT need not retain its registration CLSID attribute.
            // Hardware transforms are disabled; match the name to Windows' registration.
            var expectedClsid = new Guid("6ca50344-051a-4ded-9779-a43305165e35");
            var encodedType = new RegisterTypeInfo { GuidMajorType = MediaTypeGuids.Video, GuidSubtype = VideoFormatGuids.H264 };
            using var registered = MediaFactory.MFTEnumEx(TransformCategoryGuids.VideoEncoder,
                (uint)(EnumFlag.EnumFlagSyncmft | EnumFlag.EnumFlagAsyncmft | EnumFlag.EnumFlagLocalmft | EnumFlag.EnumFlagSortandfilter), null, encodedType);
            var candidates = new List<(Guid Clsid, string Name)>();
            foreach (var activation in registered)
            {
                using (activation)
                {
                    candidates.Add((activation.GetGUID(TransformAttributeKeys.MftTransformClsidAttribute),
                        activation.GetString(TransformAttributeKeys.MftFriendlyNameAttribute)));
                }
            }
            var expected = candidates.SingleOrDefault(candidate => candidate.Clsid == expectedClsid);
            // The software MFT may expose neither registration attribute on its live
            // instance. Accept that only when Windows offers exactly one software candidate.
            if (expected.Clsid == expectedClsid && (expected.Name == encoderName ||
                string.IsNullOrWhiteSpace(encoderName) && candidates.Count == 1))
            {
                encoderClsid = expectedClsid;
                registeredEncoderName = expected.Name;
            }
            if (!string.IsNullOrWhiteSpace(hardwareUrl) || encoderClsid != expectedClsid)
                throw new NotSupportedException("The software fixture requires Windows' built-in H.264 encoder.");
        }
        else if (string.IsNullOrWhiteSpace(hardwareUrl)) throw new NotSupportedException("A hardware encoder is required for this fixture.");
        File.WriteAllText(Path.Combine(directory, "encoder.json"), JsonSerializer.Serialize(new
        {
            encoderName, hardwareUrl, registeredEncoderClsid = encoderClsid, registeredEncoderName,
            softwareFixture, width = 320, height = 180, frameRate = 30, frames = 90,
            requestedBFrames = 2, profile = "Main", screenCapture = false
        }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Synthetic fixture encoder: {registeredEncoderName ?? encoderName}; requested two B frames.");
        using var context = device?.NativeDevice.ImmediateContext;
        for (var index = 0; index < 90; index++)
        {
            var wait = Stopwatch.StartNew();
            IMFSample? allocated = null;
            while (pool is not null && (allocated = pool.TryAllocate()) is null)
            {
                if (wait.Elapsed > TimeSpan.FromSeconds(2)) throw new IOException("Fixture encoder stopped releasing surfaces.");
                await Task.Delay(5);
            }
            using var sample = allocated ?? CreateSoftwareSample(index);
            if (allocated is not null)
            {
                using var buffer = sample.GetBufferByIndex(0);
                using var dxgi = buffer.QueryInterface<IMFDXGIBuffer>();
                using var texture = new ID3D11Texture2D(dxgi.GetResource(typeof(ID3D11Texture2D).GUID));
                using var view = device!.NativeDevice.CreateRenderTargetView(texture);
                context!.ClearRenderTargetView(view, new Color4(index / 90.0f, 0.25f, 1 - index / 90.0f, 1));
                buffer.CurrentLength = 320 * 180 * 4;
            }
            sample.SampleTime = index * TimeSpan.TicksPerSecond / 30;
            sample.SampleDuration = (index + 1) * TimeSpan.TicksPerSecond / 30 - sample.SampleTime;
            writer.WriteSample(stream, sample);
        }
        writer.Finalize();
    }

    private static IMFSample CreateSoftwareSample(int index)
    {
        var pixels = new byte[320 * 180 * 4];
        for (var offset = 0; offset < pixels.Length; offset += 4)
        {
            pixels[offset] = (byte)(255 - index * 255 / 90);
            pixels[offset + 1] = 64;
            pixels[offset + 2] = (byte)(index * 255 / 90);
            pixels[offset + 3] = 255;
        }
        using var buffer = MediaFactory.MFCreateMemoryBuffer(pixels.Length);
        buffer.Lock(out var destination, out _, out _);
        try { Marshal.Copy(pixels, 0, destination, pixels.Length); }
        finally { buffer.Unlock(); }
        buffer.CurrentLength = pixels.Length;
        var sample = MediaFactory.MFCreateSample();
        try { sample.AddBuffer(buffer); return sample; }
        catch { sample.Dispose(); throw; }
    }

    private static IMFMediaType VideoType(Guid subtype)
    {
        var type = MediaFactory.MFCreateMediaType();
        type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError();
        type.Set(MediaTypeAttributeKeys.Subtype, subtype).CheckError();
        MediaFactory.MFSetAttributeSize(type, MediaTypeAttributeKeys.FrameSize, 320, 180).CheckError();
        MediaFactory.MFSetAttributeRatio(type, MediaTypeAttributeKeys.FrameRate, 30, 1).CheckError();
        MediaFactory.MFSetAttributeRatio(type, MediaTypeAttributeKeys.PixelAspectRatio, 1, 1).CheckError();
        type.Set(MediaTypeAttributeKeys.InterlaceMode, (uint)VideoInterlaceMode.Progressive).CheckError();
        return type;
    }
}
