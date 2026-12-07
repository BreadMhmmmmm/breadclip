using System.Diagnostics;

namespace InstantReplay.Tray;

// A value that moves like a physical object. A new target starts from the value
// on screen and keeps its speed, so a movement can be caught or reversed at any
// time. The shared frame clock runs only while a spring is moving.
internal sealed class UiSpring : IDisposable
{
    internal const double DefaultResponse = .36;
    private readonly Action<double> _changed;
    private readonly Action? _settled;
    private readonly double _rest;
    private UiFrameClock? _frames;
    private long _last;
    private double _response = DefaultResponse, _damping = 1;
    internal double Value { get; private set; }
    internal double Velocity { get; private set; }
    internal double Target { get; private set; }
    internal bool Running => _frames is not null;

    // Rest is the distance from the target that can no longer be seen.
    internal UiSpring(double value, Action<double> changed, Action? settled = null, double rest = .4)
    {
        Value = Target = value; _changed = changed; _settled = settled; _rest = rest;
    }

    // Start from what is already on screen, without reporting a change.
    internal void Place(double value) { Stop(); Velocity = 0; Value = Target = value; }

    // Follow the pointer exactly, or place the value without moving it.
    internal void Set(double value)
    {
        Stop(); Velocity = 0; Value = Target = value; _changed(value);
    }

    internal void To(double target, double? velocity = null, double response = DefaultResponse, double damping = 1)
    {
        Target = target; _response = Math.Max(.05, response); _damping = damping;
        if (velocity is { } speed) Velocity = speed;
        if (!UiMotion.Enabled) { Finish(); return; }
        if (Running) return;
        if (Math.Abs(Value - target) < _rest && Math.Abs(Velocity) < _rest * 10) { Finish(); return; }
        _last = 0;
        _frames = UiFrameClock.Current; _frames.Subscribe(Tick, interactive: true, highRefresh: true);
    }

    internal void Settle() { if (Running) Finish(); }

    private void Tick()
    {
        var now = Stopwatch.GetTimestamp();
        // A stalled frame slows the movement instead of skipping to its end.
        // Work done before the first frame is not part of the movement.
        var elapsed = _last == 0 ? .008 : Math.Min(.034, (now - _last) / (double)Stopwatch.Frequency);
        _last = now;
        (Value, Velocity) = Step(Value, Velocity, Target, elapsed, _response, _damping);
        if (Math.Abs(Value - Target) < _rest && Math.Abs(Velocity) < _rest * 10) { Finish(); return; }
        _changed(Value);
    }

    internal static (double Value, double Velocity) Step(double value, double velocity, double target, double seconds, double response, double damping)
    {
        var rate = Math.Tau / response; var steps = Math.Max(1, (int)Math.Ceiling(seconds / .004)); var step = seconds / steps;
        for (var i = 0; i < steps; i++)
        {
            velocity += (-rate * rate * (value - target) - 2 * damping * rate * velocity) * step;
            value += velocity * step;
        }
        return (value, velocity);
    }

    private void Finish()
    {
        Stop(); Velocity = 0; Value = Target; _changed(Value); _settled?.Invoke();
    }
    private void Stop() { var frames = _frames; _frames = null; frames?.Unsubscribe(Tick); }
    public void Dispose() => Stop();

    // Where a flick would come to rest, and the resistance past a limit.
    internal static double Project(double velocity, double deceleration = .99) => velocity / 1000 * deceleration / (1 - deceleration);
    internal static double Rubber(double value, double minimum, double maximum, double size)
    {
        if (value >= minimum && value <= maximum) return value;
        var edge = value < minimum ? minimum : maximum; var over = value - edge;
        return edge + over * size * .55 / (size + .55 * Math.Abs(over));
    }
}

// The pointer's recent speed, so a release continues the hand's movement.
internal sealed class PointerSpeed
{
    private readonly Queue<(long Time, double X, double Y)> _samples = new();
    internal void Begin(double x, double y) { _samples.Clear(); Add(x, y); }
    internal void Add(double x, double y)
    {
        _samples.Enqueue((Stopwatch.GetTimestamp(), x, y));
        while (_samples.Count > 2 && Stopwatch.GetElapsedTime(_samples.Peek().Time).TotalMilliseconds > 90) _samples.Dequeue();
    }
    internal (double X, double Y) Read()
    {
        if (_samples.Count < 2) return (0, 0);
        var first = _samples.Peek(); var last = _samples.Last();
        // A pointer held still before release has no speed left.
        if (Stopwatch.GetElapsedTime(last.Time).TotalMilliseconds > 70) return (0, 0);
        var seconds = (last.Time - first.Time) / (double)Stopwatch.Frequency;
        return seconds < .004 ? (0, 0) : ((last.X - first.X) / seconds, (last.Y - first.Y) / seconds);
    }
}
