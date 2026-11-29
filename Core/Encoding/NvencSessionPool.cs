using InstantReplay.Poc.Platform;
using Vortice;

namespace InstantReplay.Poc.Encoding;

// Owned by one fixed-profile RollingRecorder. Its two encoder tasks may overlap
// at a segment boundary; each lease exclusively owns its native session.
internal sealed class NvencSessionPool(CaptureDevice device, int inputWidth, int inputHeight,
    int frameRate, RecordingQuality quality) : IDisposable
{
    private readonly object _gate = new();
    private readonly Stack<NvencH264Session> _idle = new(2);
    private int _leased;
    private bool _disposed;
    internal int SessionCreations { get; private set; }

    internal Lease Rent()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_leased >= 2) throw new InvalidOperationException("At most two segment encoders may overlap.");
            NvencH264Session session;
            if (_idle.TryPop(out var available)) session = available;
            else
            {
                var profile = quality.Profile();
                var scale = Math.Min(1, Math.Min(profile.Width / (double)inputWidth, profile.Height / (double)inputHeight));
                session = new NvencH264Session(device, inputWidth, inputHeight, (int)(inputWidth * scale) & ~1,
                    (int)(inputHeight * scale) & ~1, frameRate, quality.BitrateFor(frameRate),
                    new RawRect(0, 0, inputWidth, inputHeight), rgbInput: true);
                SessionCreations++;
            }
            session.BeginSegment();
            _leased++;
            return new Lease(this, session);
        }
    }

    private void Return(NvencH264Session session, bool reusable)
    {
        lock (_gate)
        {
            _leased--;
            if (reusable && !_disposed) { _idle.Push(session); return; }
        }
        session.Dispose();
    }

    public void Dispose()
    {
        List<Exception>? errors = null;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            while (_idle.TryPop(out var session))
                try { session.Dispose(); } catch (Exception error) { (errors ??= []).Add(error); }
        }
        if (errors is not null) throw new AggregateException("NVENC session pool cleanup failed.", errors);
    }

    internal sealed class Lease(NvencSessionPool owner, NvencH264Session session) : IDisposable
    {
        internal NvencH264Session Session { get; } = session;
        internal bool Reusable { get; set; }
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            owner.Return(Session, Reusable);
        }
    }
}
