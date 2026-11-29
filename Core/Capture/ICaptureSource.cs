using System.Threading.Channels;
using Windows.Graphics.Capture;

namespace InstantReplay.Poc.Capture;

internal interface IFrameSource
{
    ChannelReader<CapturedFrame> Frames { get; }
    TimeSpan StartTimestamp { get; }
    TimeSpan EndTimestamp { get; }
}

internal interface ICaptureSource : IFrameSource, IDisposable
{
    CaptureClock Clock { get; }
    TimeSpan CurrentTimestamp { get; }
    void Start();
    void Stop();
}

internal sealed class CapturedFrame : IDisposable
{
    private sealed class Shared(Direct3D11CaptureFrame frame)
    {
        public Direct3D11CaptureFrame Frame { get; } = frame;
        public int References = 1;
    }

    private readonly Shared _shared;
    private int _disposed;
    public CapturedFrame(Direct3D11CaptureFrame frame, TimeSpan timestamp)
    {
        _shared = new Shared(frame);
        Timestamp = timestamp;
    }

    private CapturedFrame(Shared shared, TimeSpan timestamp)
    {
        _shared = shared;
        Timestamp = timestamp;
    }

    public Direct3D11CaptureFrame Frame => _shared.Frame;
    public TimeSpan Timestamp { get; }

    public CapturedFrame DuplicateAt(TimeSpan timestamp)
    {
        if (Volatile.Read(ref _disposed) != 0) throw new ObjectDisposedException(nameof(CapturedFrame));
        Interlocked.Increment(ref _shared.References);
        return new CapturedFrame(_shared, timestamp);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0 && Interlocked.Decrement(ref _shared.References) == 0)
            _shared.Frame.Dispose();
    }
}
