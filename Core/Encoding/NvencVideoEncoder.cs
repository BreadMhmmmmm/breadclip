using System.Diagnostics;
using System.Threading.Channels;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using Vortice;
using Vortice.MediaFoundation;

namespace InstantReplay.Poc.Encoding;

internal sealed class NvencVideoEncoder(CaptureDevice device, RecorderStats stats,
    int frameRate = VideoFrameRate.Default, RecordingQuality quality = RecordingQuality.Balanced,
    NvencSessionPool? sessions = null) : IVideoEncoder
{
    private readonly int _frameRate = quality.ValidateFrameRate(frameRate);
    public string Description => NvencH264Session.Description;
    public TimeSpan SetupTime { get; private set; }
    public TimeSpan FinalizationTime { get; private set; }
    public TimeSpan WriterReleaseTime { get; private set; }
    public TimeSpan MaximumGpuCopyTime { get; private set; }
    public TimeSpan MaximumSubmissionTime { get; private set; }
    public Dictionary<string, double> SetupStagesMs { get; } = [];
    public (int Width, int Height) OutputSize(int width, int height)
    {
        var profile = quality.Profile();
        var scale = Math.Min(1, Math.Min(profile.Width / (double)width, profile.Height / (double)height));
        return ((int)(width * scale) & ~1, (int)(height * scale) & ~1);
    }
    public async Task EncodeAsync(IFrameSource source, Display display, string output)
    {
        if (File.Exists(output)) throw new IOException($"Output already exists: {output}");
        var partial = $"{output}.{Guid.NewGuid():N}.partial.mp4";
        var start = Stopwatch.GetTimestamp();
        try
        {
            using var runtime = new MediaFoundationRuntime();
            SetupStagesMs["mediaFoundation"] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var size = OutputSize(display.Width, display.Height);
            var stage = Stopwatch.GetTimestamp();
            using var lease = sessions?.Rent();
            using var ownedEncoder = lease is null ? new NvencH264Session(device, display.Width, display.Height, size.Width, size.Height,
                _frameRate, quality.BitrateFor(_frameRate), new RawRect(0, 0, display.Width, display.Height), rgbInput: true) : null;
            var encoder = lease?.Session ?? ownedEncoder!;
            SetupStagesMs["directNvenc"] = Stopwatch.GetElapsedTime(stage).TotalMilliseconds;
            using var type = encoder.CreateMediaType();
            using var attributes = MediaFactory.MFCreateAttributes(1);
            attributes.Set(SinkWriterAttributeKeys.ReadwriteDisableConverters, 1u).CheckError();
            stage = Stopwatch.GetTimestamp();
            using var writer = MediaFactory.MFCreateSinkWriterFromURL(partial, null, attributes);
            var stream = writer.AddStream(type); writer.SetInputMediaType(stream, type, null); writer.BeginWriting();
            SetupStagesMs["mp4Passthrough"] = Stopwatch.GetElapsedTime(stage).TotalMilliseconds;
            SetupTime = Stopwatch.GetElapsedTime(start);
            await VideoFramePump.RunAsync(source, (frame, duration, _) =>
            {
                using var texture = D3DTextureInterop.GetTexture(frame.Frame.Surface);
                var submitted = Stopwatch.GetTimestamp();
                using var sample = encoder.Encode(texture, 0, (frame.Timestamp - source.StartTimestamp).Ticks, duration.Ticks);
                writer.WriteSample(stream, sample);
                var elapsed = Stopwatch.GetElapsedTime(submitted);
                if (elapsed > MaximumSubmissionTime) MaximumSubmissionTime = elapsed;
                if (encoder.LastPreprocessTime > MaximumGpuCopyTime) MaximumGpuCopyTime = encoder.LastPreprocessTime;
                stats.Submitted(elapsed); return ValueTask.CompletedTask;
            });
            stage = Stopwatch.GetTimestamp();
            if (lease is null) encoder.Complete();
            writer.Finalize();
            FinalizationTime = Stopwatch.GetElapsedTime(stage);
            stage = Stopwatch.GetTimestamp(); writer.Dispose(); ownedEncoder?.Dispose();
            WriterReleaseTime = Stopwatch.GetElapsedTime(stage);
            File.Move(partial, output);
            if (lease is not null) lease.Reusable = true;
        }
        catch (Exception original)
        {
            try { if (File.Exists(partial)) File.Delete(partial); }
            catch (Exception cleanup) { throw new AggregateException("Encoding failed and its incomplete MP4 could not be removed.", original, cleanup); }
            if (original is ChannelClosedException { InnerException: null }) throw new IOException("No capture frames were available for encoding.", original);
            throw;
        }
    }
}
