using System.Diagnostics;
using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

internal sealed class UiMotion : IDisposable
{
    private UiFrameClock? _frames;
    private readonly Stopwatch _clock = new();
    private Action<double>? _update;
    private Action? _complete;
    private Func<double, double>? _easing;
    private int _duration;
    private int _version;
    [DllImport("user32.dll")]
    private static extern bool SystemParametersInfo(uint action, uint parameter, out bool value, uint flags);
    internal static bool AllowWindowsOverride { get; set; }
    internal static bool ForceReduced { get; set; } // Checks only; the app never sets it.
    internal static bool Enabled => !ForceReduced && !SystemInformation.HighContrast && (AllowWindowsOverride || WindowsAnimationsEnabled);
    private static bool WindowsAnimationsEnabled =>
        (!SystemParametersInfo(0x1042, 0, out var enabled, 0) || enabled); // SPI_GETCLIENTAREAANIMATION
    internal bool Running => _frames is not null;
    internal void Start(int milliseconds, Action<double> update, Action? complete = null, Func<double, double>? easing = null, bool interactive = false, bool highRefresh = false)
    {
        Stop();
        if (!Enabled)
        { update(1); complete?.Invoke(); return; }
        _duration = Math.Max(1, milliseconds); _update = update; _complete = complete; _easing = easing;
        var version = _version;
        _clock.Restart(); update(0);
        if (version == _version)
        { _frames = UiFrameClock.Current; _frames.Subscribe(Tick, interactive, highRefresh); }
    }
    private void Tick()
    {
        var version = _version;
        var fraction = Math.Min(1, _clock.Elapsed.TotalMilliseconds / _duration);
        _update?.Invoke(_easing?.Invoke(fraction) ?? MotionTokens.Ease(fraction));
        if (fraction < 1 || version != _version) return;
        var complete = _complete; Stop(); complete?.Invoke();
    }
    internal void Stop() { _version++; var frames = _frames; _frames = null; frames?.Unsubscribe(Tick); _clock.Stop(); _update = null; _complete = null; _easing = null; }
    public void Dispose() => Stop();
}

// Paint-only feedback keeps hit targets and surrounding layout stationary.
// Mouse capture, focus loss and keyboard activation share the same release path.
internal sealed class PressMotion : IDisposable
{
    private readonly UiMotion _motion = new();
    private readonly Control _owner;
    private bool _disposed;
    internal double Progress { get; private set; }
    internal PressMotion(Control owner)
    {
        _owner = owner;
        owner.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) Move(1); };
        owner.MouseUp += (_, _) => Move(0);
        owner.MouseLeave += (_, _) => Move(0);
        owner.MouseCaptureChanged += (_, _) => { if (!owner.Capture) Move(0); };
        owner.KeyDown += (_, e) => { if (e.KeyCode == Keys.Space && !_motion.Running && Progress == 0) Move(1); };
        owner.KeyUp += (_, _) => Move(0);
        owner.LostFocus += (_, _) => Move(0);
        owner.EnabledChanged += (_, _) => { if (!owner.Enabled) Reset(); };
        owner.VisibleChanged += (_, _) => { if (!owner.Visible) Reset(); };
    }
    private void Move(double target)
    {
        if (_disposed) return;
        if (_owner.IsDisposed || !_owner.Visible || !_owner.Enabled) { Reset(); return; }
        var from = Progress;
        _motion.Start(target == 1 ? WindowTheme.PressDuration : WindowTheme.FeedbackDuration,
            t => { Progress = from + (target - from) * t; _owner.Invalidate(); }, interactive: true, highRefresh: true);
    }
    private void Reset() { if (_disposed) return; _motion.Stop(); Progress = 0; _owner.Invalidate(); }
    internal void Apply(Graphics graphics)
    {
        if (!UiMotion.Enabled) return;
        var scale = (float)(1 - (1 - MotionTokens.PressScale) * Progress);
        if (_owner.Width <= 4 || _owner.Height <= 4) return;
        graphics.TranslateTransform(_owner.Width * (1 - scale) / 2, _owner.Height * (1 - scale) / 2);
        graphics.ScaleTransform(scale, scale);
    }
    public void Dispose() { _disposed = true; _motion.Dispose(); }
}

// Retarget without restarting the clock or losing velocity on each wheel event.
internal sealed class ScrollMotion : IDisposable
{
    private readonly Stopwatch _clock = new();
    private readonly Action<int> _apply;
    private readonly Action? _settled;
    private readonly bool _interactive, _highRefresh;
    private double _position, _target, _velocity;
    private int _lastApplied;
    private bool _running;
    private UiFrameClock? _frames;
    internal bool Running => _running;
    internal ScrollMotion(Action<int> apply, Action? settled = null, bool interactive = false, bool highRefresh = false)
    { _apply = apply; _settled = settled; _interactive = interactive; _highRefresh = highRefresh; }
    internal void Move(int current, double delta, int maximum)
    {
        if (!Running) { _position = _target = current; _lastApplied=current;_velocity = 0; }
        _target = Math.Clamp(_target + delta, 0, maximum);
        if (!UiMotion.Enabled) { Stop(); _position = _target; _apply((int)_target); _settled?.Invoke(); return; }
        if (!Running)
        {
            _running=true; _clock.Restart();
            _frames = UiFrameClock.Current; _frames.Subscribe(Tick, _interactive, _highRefresh);
        }
    }
    private void Tick()
    {
        var dt = Math.Min(0.032, _clock.Elapsed.TotalSeconds); _clock.Restart();
        // Critically-damped Apple-style smooth scroll glide (calm, fluid, never jarring or teleporting).
        const double speed = 15.5;
        var distance = _position - _target;
        var impulse = (_velocity + speed * distance) * dt;
        var decay = Math.Exp(-speed * dt);
        _position = _target + (distance + impulse) * decay;
        _velocity = (_velocity - speed * impulse) * decay;
        if (Math.Abs(_target - _position) < .4 && Math.Abs(_velocity) < 8)
        { _position = _target; Stop(); }
        var next=(int)Math.Round(_position);
        if (next != _lastApplied)
        {
            _lastApplied = next;
            _apply(next);
        }
        if (!Running) _settled?.Invoke();
    }
    internal void Stop()
    { var frames = _frames; _frames = null; frames?.Unsubscribe(Tick); _running=false; _clock.Stop(); _velocity=0; }
    public void Dispose() => Stop();
}

internal class SmoothPanel : GlassPanel
{
    // Buffer the moving native child controls together; buffering the parent
    // alone leaves blank child HWNDs visible between their separate paints.
    protected override CreateParams CreateParams
    {get{var p=base.CreateParams;p.ExStyle|=0x02000000;return p;}} // WS_EX_COMPOSITED
    internal event Action? ScrollStarting;
    internal event Action? ScrollPositionChanged;
    private readonly ScrollMotion _motion;
    private bool _applyingScroll;
    protected SmoothPanel(bool nativeScrollPaint) : this() { _nativeScrollPaint = nativeScrollPaint; }
    private readonly bool _nativeScrollPaint;
    internal SmoothPanel()
    {
        AutoScroll = true; DoubleBuffered = true;
        _motion = new ScrollMotion(position =>
        {
            _applyingScroll = true;
            try
            {
                if (_nativeScrollPaint) ApplyWheelOffset(position);
                else FloatingScrollSurface.UpdateScroll(this, () => AutoScrollPosition = new Point(0, position));
                ScrollPositionChanged?.Invoke();
            }
            finally { _applyingScroll = false; }
        }, WheelSettled, interactive: true, highRefresh: true);
    }
    protected override void OnHandleCreated(EventArgs args) { base.OnHandleCreated(args); WindowTheme.DarkScrollbars(this); }
    protected override void OnMouseWheel(MouseEventArgs args)
    {
        if (args is HandledMouseEventArgs handled) handled.Handled = true;
        ScrollWheel(args.Delta);
    }
    internal virtual int WheelOffset => -AutoScrollPosition.Y;
    protected virtual void ApplyWheelOffset(int position) => AutoScrollPosition = new Point(0, position);
    protected virtual void WheelSettled() { }
    internal void ScrollWheel(int delta)
    {
        var maximum = Math.Max(0, DisplayRectangle.Height - ClientSize.Height);
        if (maximum == 0) return;
        ScrollStarting?.Invoke();
        _motion.Move(WheelOffset, -delta, maximum);
    }
    protected void StopWheelMotion() => _motion.Stop();
    internal void ScrollTo(int position)
    {
        ScrollStarting?.Invoke();_motion.Stop();WheelSettled();void Apply()=>AutoScrollPosition=new(0,Math.Clamp(position,0,Math.Max(0,DisplayRectangle.Height-ClientSize.Height)));
        FloatingScrollSurface.UpdateScroll(this,Apply);ScrollPositionChanged?.Invoke();
    }
    protected override void OnVisibleChanged(EventArgs args) { if (!Visible) _motion.Stop(); base.OnVisibleChanged(args); }
    protected override void OnResize(EventArgs args) { _motion?.Stop(); base.OnResize(args); }
    protected override void OnScroll(ScrollEventArgs args) { if (!_applyingScroll) { ScrollStarting?.Invoke();_motion.Stop(); } base.OnScroll(args);ScrollPositionChanged?.Invoke(); Invalidate(true); }
    protected override void Dispose(bool disposing) { if (disposing) _motion.Dispose(); base.Dispose(disposing); }
}
