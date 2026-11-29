using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Platform;

namespace InstantReplay.Poc.Encoding;

internal interface IVideoEncoder
{
    string Description { get; }
    TimeSpan SetupTime { get; }
    TimeSpan FinalizationTime { get; }
    TimeSpan WriterReleaseTime { get; }
    TimeSpan MaximumGpuCopyTime { get; }
    TimeSpan MaximumSubmissionTime { get; }
    Dictionary<string, double> SetupStagesMs { get; }
    (int Width, int Height) OutputSize(int width, int height);
    Task EncodeAsync(IFrameSource source, Display display, string output);
}
