using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;

namespace InstantReplay.Poc.Encoding;

internal static class VideoEncoders
{
    internal static IVideoEncoder Create(CaptureDevice device, RecorderStats stats, int frameRate = VideoFrameRate.Default,
        RecordingQuality quality = RecordingQuality.Balanced, NvencSessionPool? sessions = null) => NvencH264Session.IsNvidia(device)
            ? new NvencVideoEncoder(device, stats, frameRate, quality, sessions)
            : new MediaFoundationSinkWriterEncoder(device, stats, frameRate, quality);
}
