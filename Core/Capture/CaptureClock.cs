using System.Diagnostics;

namespace InstantReplay.Poc.Capture;

internal sealed class CaptureClock
{
    private long _origin;
    private long _originSystemRelativeTicks;

    public void Start()
    {
        Interlocked.CompareExchange(ref _origin, Stopwatch.GetTimestamp(), 0);
        var origin = Volatile.Read(ref _origin);
        Volatile.Write(ref _originSystemRelativeTicks, ToTimeSpanTicks(origin));
    }

    public TimeSpan Now
    {
        get
        {
            var origin = Volatile.Read(ref _origin);
            return origin == 0 ? TimeSpan.Zero : Stopwatch.GetElapsedTime(origin);
        }
    }

    public TimeSpan FromSystemRelativeTime(TimeSpan timestamp)
    {
        if (Volatile.Read(ref _origin) == 0)
            throw new InvalidOperationException("The capture clock has not started.");
        return timestamp - TimeSpan.FromTicks(Volatile.Read(ref _originSystemRelativeTicks));
    }

    private static long ToTimeSpanTicks(long qpcTimestamp) =>
        checked(qpcTimestamp / Stopwatch.Frequency * TimeSpan.TicksPerSecond +
                qpcTimestamp % Stopwatch.Frequency * TimeSpan.TicksPerSecond / Stopwatch.Frequency);
}
