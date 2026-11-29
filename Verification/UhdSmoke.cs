using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using Vortice;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;

internal static class UhdSmoke
{
    internal static async Task RunAsync(string directory)
    {
        if (Directory.Exists(directory)) throw new IOException("Choose a new evidence directory.");
        Directory.CreateDirectory(directory);
        using var runtime = new MediaFoundationRuntime(); using var device = new CaptureDevice();
        var profile = RecordingQuality.Uhd.Profile();
        using var texture = device.NativeDevice.CreateTexture2D(new Texture2DDescription
        {
            Width = (uint)profile.Width, Height = (uint)profile.Height, MipLevels = 1, ArraySize = 1, Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource
        });
        using var view = device.NativeDevice.CreateRenderTargetView(texture);
        var output = Path.Combine(directory, "4k.mp4");
        using (var encoder = new NvencH264Session(device, profile.Width, profile.Height, profile.Width, profile.Height, 60, profile.Bitrate,
            new RawRect(0, 0, profile.Width, profile.Height), rgbInput: true))
        using (var type = encoder.CreateMediaType())
        using (var attributes = MediaFactory.MFCreateAttributes(1))
        {
            attributes.Set(SinkWriterAttributeKeys.ReadwriteDisableConverters, 1u).CheckError();
            using var writer = MediaFactory.MFCreateSinkWriterFromURL(output, null, attributes);
            var stream = writer.AddStream(type); writer.SetInputMediaType(stream, type, null); writer.BeginWriting();
            for (var index = 0; index < 60; index++)
            {
                device.Context.ClearRenderTargetView(view, new Vortice.Mathematics.Color4(index / 60f, .2f, 1-index / 60f, 1));
                var time = index * TimeSpan.TicksPerSecond / 60; var end = (index+1) * TimeSpan.TicksPerSecond / 60;
                using var sample = encoder.Encode(texture, 0, time, end-time); writer.WriteSample(stream, sample);
            }
            encoder.Complete(); writer.Finalize();
        }
        Mp4Inspector.Inspect(output, expectAudio: false, maximumFrameRate: 60);
        var thumbnail = ClipMediaAnalysis.Thumbnail(output, CancellationToken.None);
        if (thumbnail.Metadata.Width != 3840 || thumbnail.Metadata.Height != 2160) throw new InvalidDataException("The encoder did not produce 4K.");
        var edited = Path.Combine(directory, "Edit-4k.mp4");
        await Mp4Transcoder.EditAsync(output, edited, new VideoEdit(TimeSpan.FromSeconds(.2), TimeSpan.FromSeconds(.8), new VideoCrop()), new JsonLog(TextWriter.Null), null, CancellationToken.None);
        Mp4Inspector.Inspect(edited, expectAudio: false, maximumFrameRate: 60);
        var result = ClipMediaAnalysis.Thumbnail(edited, CancellationToken.None);
        if (result.Metadata.Width != 3840 || result.Metadata.Height != 2160) throw new InvalidDataException("Editing lost 4K resolution.");
        Console.WriteLine("PASS actual 3840×2160 NVENC GPU encoding at 60 FPS, decode and 4K trimmed export; no display upscaling.");
    }
}
