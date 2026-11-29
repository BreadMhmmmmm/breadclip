using System.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using Vortice;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;

internal static class NvencSmoke
{
    internal static void Run(string directory)
    {
        if (Directory.Exists(directory)) throw new IOException("Choose a new evidence directory.");
        Directory.CreateDirectory(directory);
        using var runtime = new MediaFoundationRuntime(); using var device = new CaptureDevice();
        if (!NvencH264Session.IsNvidia(device)) throw new NotSupportedException("This fixture requires NVIDIA as the D3D11 adapter.");
        using var texture = device.NativeDevice.CreateTexture2D(new Texture2DDescription
        {
            Width = 1920, Height = 1080, MipLevels = 1, ArraySize = 1, Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource
        });
        using var view = device.NativeDevice.CreateRenderTargetView(texture);
        var context = device.Context;
        using var encoder = new NvencH264Session(device, 1920, 1080, 1280, 720, 60, 4_000_000, new RawRect(0, 0, 1920, 1080), rgbInput: true);
        using var type = encoder.CreateMediaType();
        using var attributes = MediaFactory.MFCreateAttributes(1);
        attributes.Set(SinkWriterAttributeKeys.ReadwriteDisableConverters, 1u).CheckError();
        var output = Path.Combine(directory, "direct.mp4");
        using var writer = MediaFactory.MFCreateSinkWriterFromURL(output, null, attributes);
        var stream = writer.AddStream(type); writer.SetInputMediaType(stream, type, null); writer.BeginWriting();
        for (var i = 0; i < 120; i++)
        {
            context.ClearRenderTargetView(view, i < 60 ? new Vortice.Mathematics.Color4(1, 0, 0, 1) : new Vortice.Mathematics.Color4(0, 0, 1, 1));
            var time = i * TimeSpan.TicksPerSecond / 60; var end = (i + 1) * TimeSpan.TicksPerSecond / 60;
            using var sample = encoder.Encode(texture, 0, time, end - time); writer.WriteSample(stream, sample);
        }
        encoder.Complete(); writer.Finalize(); writer.Dispose(); encoder.Dispose();
        Mp4Inspector.Inspect(output, expectAudio: false, maximumFrameRate: 60);
        var thumbnail = ClipMediaAnalysis.Thumbnail(output, CancellationToken.None);
        var pixel = thumbnail.Bgra.AsSpan((thumbnail.Width * (thumbnail.Height / 2) + thumbnail.Width / 2) * 4, 4);
        if (pixel[1] > 25 || !(pixel[0] > 220 && pixel[2] < 25 || pixel[2] > 220 && pixel[0] < 25))
            throw new InvalidDataException($"GPU colour conversion did not preserve the red/blue test frame: BGR {pixel[0]},{pixel[1]},{pixel[2]}.");
        var capped = Path.Combine(directory, "capped.mp4");
        var compressed = Mp4Transcoder.CompressAsync(output, capped, 1_000_000, new JsonLog(TextWriter.Null), null, CancellationToken.None).GetAwaiter().GetResult();
        if (!compressed.Reencoded) throw new InvalidDataException("A 60 FPS source bypassed the 30 FPS share cap.");
        Mp4Inspector.Inspect(capped, expectAudio: false, maximumFrameRate: 30);
        using (var reader = MediaFactory.MFCreateSourceReaderFromURL(capped, null))
        {
            reader.SetStreamSelection(SourceReaderIndex.AllStreams, false); reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);
            var count = 0;
            while (true)
            {
                using var sample = reader.ReadSample(SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None, out _, out var flags, out _);
                if (sample is not null) count++;
                if ((flags & SourceReaderFlag.EndOfStream) != 0) break;
            }
            if (count != 60) throw new InvalidDataException($"60-to-30 FPS conversion produced {count} rather than 60 frames in two seconds.");
        }
        if (Process.GetCurrentProcess().Modules.Cast<ProcessModule>().Any(module => module.ModuleName.Equals("nvEncMFTH264x.dll", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("The direct path loaded NVIDIA's Media Foundation encoder wrapper.");
        Console.WriteLine("PASS direct NVENC, D3D11 1080p-to-720p conversion, colour, 120 ordered frames, exact 60-to-30 FPS conversion, MP4 decode, cleanup and no NVIDIA MFT module.");
    }
}
