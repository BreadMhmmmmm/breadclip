namespace InstantReplay.Poc.Audio;

// Anchor to capture QPC once, then follow the endpoint's sample counter.
// Per-packet QPC jitter must not create silence or discard contiguous PCM.
internal sealed class AudioPacketClock(int sampleRate)
{
    private long? _anchorPosition;
    private long _previousEnd;
    private long _anchorFrame;

    internal TimeSpan Timestamp(long position, int frames, TimeSpan qpcTime, bool discontinuity)
    {
        if (position < 0 || frames <= 0) throw new InvalidDataException("Invalid audio device sample position.");
        if (_anchorPosition is null || discontinuity || position < _previousEnd)
        {
            _anchorPosition = position;
            _anchorFrame = checked((long)Math.Round(qpcTime.Ticks * (double)sampleRate / TimeSpan.TicksPerSecond,
                MidpointRounding.AwayFromZero));
        }
        _previousEnd = checked(position + frames);
        var frame = checked(_anchorFrame + position - _anchorPosition.Value);
        return TimeSpan.FromTicks(checked(frame * TimeSpan.TicksPerSecond / sampleRate));
    }
}
