using InstantReplay.Poc.Platform;
using Vortice.MediaFoundation;

namespace InstantReplay.Poc.Encoding;

// One pending decoded frame supplies duration through dropped FPS-cap frames.
// The encoder never retains decoder-owned surfaces after Encode returns.
internal sealed class NvencTranscodeStream : IDisposable
{
    private readonly DecodedVideoSurface _surface;
    private readonly NvencH264Session _encoder;
    private readonly IMFSinkWriter _writer;
    private readonly int _stream, _fps;
    private IMFSample? _pending;
    private long _slot = -1, _end;
    private readonly Func<long, Vortice.RawRect>? _cropAt;
    private readonly Func<long, FilterSection?>? _filterAt;
    private readonly Nv12ColourFilter? _filter;

    internal NvencTranscodeStream(CaptureDevice device, NvencH264Session encoder, IMFSinkWriter writer, int stream, IMFMediaType input, int fps, Func<long, Vortice.RawRect>? cropAt = null, Func<long, FilterSection?>? filterAt = null)
    {
        _surface = new(device, input); _encoder = encoder; _writer = writer; _stream = stream; _fps = VideoFrameRate.Validate(fps);
        _cropAt = cropAt; _filterAt=filterAt; _filter=filterAt is null?null:new(device);
    }
    internal bool Submit(IMFSample sample)
    {
        var time = sample.SampleTime; _end = Math.Max(_end, checked(time + sample.SampleDuration));
        // MF rounds rational frame times down to 100 ns. Allow that one-tick
        // rounding at a slot boundary instead of dropping exact 30/60 FPS frames.
        var slot = checked(time * _fps + _fps - 1) / TimeSpan.TicksPerSecond;
        if (slot <= _slot) return false;
        FlushPending(time); _pending = sample.QueryInterface<IMFSample>(); _slot = slot; return true;
    }
    internal void Complete() => FlushPending(_end);
    private void FlushPending(long end)
    {
        if (_pending is not { } sample) return;
        _pending = null;
        using (sample)
        using (var lease = _surface.Read(sample))
        {
            var duration = end - sample.SampleTime;
            if (duration <= 0) throw new InvalidDataException("Decoded frame timestamps moved backwards.");
            if (_cropAt is not null) _encoder.SetCrop(_cropAt(sample.SampleTime));
            var pixels=_filter is null?(lease.Texture,lease.Subresource):_filter.Apply(lease.Texture,lease.Subresource,_filterAt!(sample.SampleTime));
            using var encoded = _encoder.Encode(pixels.Item1, pixels.Item2, sample.SampleTime, duration);
            _writer.WriteSample(_stream, encoded);
        }
    }

    public void Dispose() { try { _pending?.Dispose(); _pending = null; } finally { try { _surface.Dispose(); } finally { _filter?.Dispose(); } } }
}
