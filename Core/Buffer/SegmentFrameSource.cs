using System.Threading.Channels;
using InstantReplay.Poc.Capture;

namespace InstantReplay.Poc.Buffer;

internal sealed class SegmentFrameSource(TimeSpan start) : IFrameSource, IDisposable
{
    private readonly Channel<CapturedFrame> _frames = Channel.CreateBounded<CapturedFrame>(new BoundedChannelOptions(3)
    {
        SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait
    });
    private bool _completed;

    public ChannelReader<CapturedFrame> Frames => _frames.Reader;
    public TimeSpan StartTimestamp { get; } = start;
    public TimeSpan EndTimestamp { get; private set; }

    public bool TryWrite(CapturedFrame frame) => !_completed && _frames.Writer.TryWrite(frame);

    public void Complete(TimeSpan end, Exception? error = null)
    {
        if (_completed) return;
        _completed = true;
        EndTimestamp = end;
        _frames.Writer.TryComplete(error);
    }

    public void Dispose()
    {
        Complete(EndTimestamp);
        while (_frames.Reader.TryRead(out var frame)) frame.Dispose();
    }
}
