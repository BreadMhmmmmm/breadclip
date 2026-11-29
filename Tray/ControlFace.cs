namespace InstantReplay.Tray;

// A separate buffered child keeps native hot-state painting behind the custom
// face. The parent retains its native keyboard and accessibility provider.
internal sealed class ControlFace : Control
{
    private readonly Action<Graphics, Rectangle> _draw;
    internal ControlFace(Action<Graphics, Rectangle> draw)
    {
        _draw = draw; Dock = DockStyle.Fill; TabStop = false; AccessibleRole = AccessibleRole.None;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnPaintBackground(PaintEventArgs args) => WindowTheme.PaintCanvas(args.Graphics, this, Parent?.Parent?.BackColor ?? WindowTheme.Surface);
    protected override void OnPaint(PaintEventArgs args) => _draw(args.Graphics, ClientRectangle);
}

internal sealed class ModernSlider : TrackBar
{
    private float TrackMargin => Parent is RecordingChoiceSlider ? Math.Max(6f, 8f * Math.Clamp(Height / 34f, 0.68f, 1.45f)) : 8f;
    private readonly ControlFace _face;
    private bool _dragging;
    private double? _dragFraction;
    private bool _dragged;
    private int _dragStartX;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool SmoothSteps {get;set;}
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool EndpointRequiresEdge {get;set;}
    internal event Action? Settled;
    private double _displayValue, _flowPhase, _lastFlowTime;
    private readonly UiMotion _positionMotion=new();
    internal double DisplayValue=>_displayValue;
    internal Func<int, int>? StepDuration;
    internal void SettleTrackPosition()
    {
        _positionMotion.Stop();
        _displayValue = Value;
    }
    internal double? PresentedFraction;
    internal void InvalidateTrackFace() => _face.Invalidate();

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool ShowNotches {get;set;}
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool MicrophoneGainColors { get; set; }
    private readonly UiMotion _gainColorMotion=new();
    private Color _gainColor=Color.FromArgb(72,209,122);
    internal static Color MicrophoneGainColor(int percent)
    {
        var green=Color.FromArgb(72,209,122);
        if(percent<100)return WindowTheme.Blend(Color.FromArgb(239,190,79),green,Math.Clamp(percent/100d,0,1));
        return WindowTheme.Blend(green,Color.FromArgb(242,92,99),Math.Clamp((percent-100)/100d,0,1));
    }
    private readonly UiMotion _thumbMotion=new();
    private bool _hoverThumb;
    private double _thumbFeedback;
    private void AnimateThumb(double target)
    {
        var from=_thumbFeedback;
        _thumbMotion.Start(140,t=>{_thumbFeedback=from+(target-from)*t;_face.Invalidate();});
    }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool TimelineSurface { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color? AccentTint { get; set; }
    internal RectangleF ThumbBounds
    {
        get
        {
            var margin = TrackMargin;
            var x = margin + (Width - margin * 2f) * (float)(_dragFraction ?? PresentedFraction ??
                ((SmoothSteps ? _displayValue : Value) - Minimum) / Math.Max(1, Maximum - Minimum));
            var y = Height / 2f;
            var scale = Parent is RecordingChoiceSlider ? Math.Clamp(Height / 34f, 0.68f, 1.45f) : 1f;
            var radius = (SmoothSteps ? 6f : 5f) * (Parent is RecordingChoiceSlider ? scale : 1f);
            return new RectangleF(x - radius, y - radius, radius * 2, radius * 2);
        }
    }
    private int? _selectableMaximum;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int? SelectableMaximum
    {
        get=>_selectableMaximum;
        set{_selectableMaximum=value;if(Value>SelectionLimit)Value=SelectionLimit;_face?.Invalidate();}
    }
    private int SelectionLimit=>Math.Clamp(_selectableMaximum??Maximum,Minimum,Maximum);
    internal ModernSlider()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        AutoSize = false; Height = 28; TickStyle = TickStyle.None;
        _face = new ControlFace(Draw) { Cursor = Cursors.Hand };
        Controls.Add(_face); _face.BringToFront();
        ValueChanged+=(_,_)=>{if(Value>SelectionLimit)Value=SelectionLimit;};
        _face.MouseDown += (_, args) =>
        {
            if (args.Button != MouseButtons.Left || !Enabled) return;
            Focus();
            _dragging = _face.Capture = true;
            _dragged = false;
            _dragStartX = args.X;
            AnimateThumb(1.65);
            if (SmoothSteps)
            {
                _positionMotion.Stop();
                _dragFraction = Math.Clamp((args.X - TrackMargin) / Math.Max(1, Width - TrackMargin * 2f), 0, 1);
                _face.Invalidate();
            }
            else SetAt(args.X);
        };
        _face.MouseMove += (_, args) =>
        {
            if (_dragging)
            {
                if (Math.Abs(args.X - _dragStartX) > 3) _dragged = true;
                if (SmoothSteps)
                {
                    _dragFraction = Math.Clamp((args.X - TrackMargin) / Math.Max(1, Width - TrackMargin * 2f), 0, 1);
                    _displayValue = Minimum + _dragFraction.Value * Math.Max(1, Maximum - Minimum);
                    _face.Invalidate();
                    return;
                }
                SetAt(args.X);
                return;
            }
            var m = TrackMargin;
            var thumbX = m + (Width - m * 2f) * (Value - Minimum) / (double)Math.Max(1, Maximum - Minimum);
            var hover=Math.Abs(args.X-thumbX)<=13&&Math.Abs(args.Y-Height/2d)<=13;
            if(hover!=_hoverThumb){_hoverThumb=hover;AnimateThumb(hover?1:0);}
        };
        _face.MouseLeave += (_,_)=>{_hoverThumb=false;if(!_dragging)AnimateThumb(0);};
        _face.MouseUp += (_, args) =>
        {
            if (!_dragging) return;
            _dragging = false;
            _face.Capture = false;
            var releaseX = args.X;
            _dragFraction = null;
            AnimateThumb(_hoverThumb ? 1 : 0);
            if (SmoothSteps)
            {
                var prev = Value;
                SetAt(releaseX);
                if (Value == prev)
                {
                    var from = _displayValue;
                    _positionMotion.Start(180, t => { _displayValue = from + (Value - from) * t; _face.Invalidate(); }, easing: MotionTokens.InspectorEase, interactive: true);
                }
            }
        };
        _face.MouseCaptureChanged += (_, _) => { if (!_face.Capture) { _dragging = false; _dragFraction = null; AnimateThumb(_hoverThumb?1:0); } };
        _face.MouseWheel += (_, args) => { if (args is HandledMouseEventArgs handled) handled.Handled = true; Value = Math.Clamp(Value + Math.Sign(args.Delta) * SmallChange, Minimum, SelectionLimit); };
    }
    private void SetAt(int x)
    {
        var m = TrackMargin;
        var value = Math.Clamp(Minimum + (int)Math.Round((x - m) / Math.Max(1f, Width - m * 2f) * (Maximum - Minimum)), Minimum, SelectionLimit);
        if (EndpointRequiresEdge && value == Maximum && x < Width - m) value = Math.Max(Minimum, Maximum - 1);
        Value=value;
    }
    protected override void WndProc(ref Message message)
    {
        if (Parent is RecordingChoiceSlider && _face is not null &&
            NativeControlPainting.Handle(ref message, ClientRectangle, graphics => Draw(graphics, ClientRectangle))) return;
        base.WndProc(ref message);
    }

    private void Draw(Graphics g, Rectangle bounds)
    {
        WindowTheme.PaintCanvas(g, this, Parent?.BackColor ?? WindowTheme.Surface, TimelineSurface && Parent is WaveformTimeline ? Parent : null);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var replaySlider = Parent is RecordingChoiceSlider && !WindowTheme.Light && !SystemInformation.HighContrast;
        var s = Parent is RecordingChoiceSlider ? Math.Clamp(Height / 34f, 0.68f, 1.45f) : 1f;
        var margin = TrackMargin;
        var y = Height / 2f; var x = margin + (Width - margin * 2f) * (float)(_dragFraction ?? PresentedFraction ??
            ((SmoothSteps ? _displayValue : Value) - Minimum) / Math.Max(1, Maximum - Minimum));
        var trackColor = TimelineSurface ? WindowTheme.TimelineBorder : WindowTheme.Border;
        var activeColor = Enabled ? TimelineSurface ? WindowTheme.TimelineAccent : WindowTheme.Accent
            : TimelineSurface ? WindowTheme.TimelineMuted : WindowTheme.Muted;
        if (Enabled && !TimelineSurface && AccentTint is {} tint) activeColor=EditorTrackColors.OnSurface(tint);
        if (Enabled && TimelineSurface && Parent is WaveformTimeline timeline) activeColor = timeline.VolumeColor(this);
        if (Enabled && MicrophoneGainColors)
            activeColor = SystemInformation.HighContrast ? SystemColors.Highlight : _gainColor;
        var thumbColor = Enabled ? TimelineSurface ? WindowTheme.TimelineText : WindowTheme.Text
            : TimelineSurface ? WindowTheme.TimelineMuted : WindowTheme.Muted;
        if (Enabled && TimelineSurface && Parent is WaveformTimeline) thumbColor=activeColor;
        if(Enabled&&MicrophoneGainColors)thumbColor=activeColor;
        if (replaySlider) thumbColor = activeColor;
        using var track = new Pen(trackColor, Math.Max(3f, 4f * s)) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
        if (Parent is AudioDevicesCard { HomeInline: true } && !SystemInformation.HighContrast)
        {
            var grooveHeight = Math.Max(6f, Height * .36f);
            var groove = new RectangleF(margin - 2, y - grooveHeight / 2, Math.Max(4, Width - margin * 2 + 4), grooveHeight);
            DashboardWidgetSurface.PaintWell(g, groove, grooveHeight / 2);
            if (x > margin)
            {
                var fill = new RectangleF(margin, groove.Top + 2, x - margin, Math.Max(2, groove.Height - 4));
                using var shape = WindowTheme.Round(fill, fill.Height / 2);
                var fillColor = MicrophoneGainColors ? activeColor : DashboardWidgetSurface.Signal;
                using var ink = new System.Drawing.Drawing2D.LinearGradientBrush(fill,
                    WindowTheme.Blend(fillColor, DashboardWidgetSurface.WellColor, .35), fillColor, 0f);
                g.FillPath(ink, shape);
            }
        }
        else if (replaySlider && !SystemInformation.HighContrast)
        {
            var grooveH = Math.Max(7f, 10f * s);
            var groove = new RectangleF(margin, y - grooveH / 2f, Math.Max(4f, Width - margin * 2f), grooveH);
            using var groovePath = WindowTheme.Round(groove, grooveH / 2f);
            RecordingControlSurface.PaintNeumorphicInset(g, groovePath, groove, densityScale: s);
            var fillPad = Math.Max(1.4f, 2f * s);
            if (x > margin + fillPad + 1f)
            {
                var fillH = Math.Max(4f, grooveH - fillPad * 2f);
                var fillRect = new RectangleF(margin + fillPad, y - fillH / 2f, Math.Max(4f, x - margin - fillPad), fillH);
                using var fillPath = WindowTheme.Round(fillRect, fillH / 2f);
                using var fillBrush = new SolidBrush(activeColor);
                g.FillPath(fillBrush, fillPath);
            }
        }
        else
        {
            using var active = new Pen(activeColor, 4) { StartCap = track.StartCap, EndCap = track.EndCap };
            g.DrawLine(track, margin, y, Math.Max(margin, Width - margin), y);
            if(SelectionLimit<Maximum)
            {
                var cap=margin+(Width-margin*2f)*(SelectionLimit-Minimum)/(float)Math.Max(1,Maximum-Minimum);
                using var unavailable=new Pen(WindowTheme.Blend(trackColor,WindowTheme.Surface,.65),4);
                g.DrawLine(unavailable,cap,y,Math.Max(cap,Width-margin),y);
            }
            g.DrawLine(active, margin, y, Math.Max(margin, x), y);
        }
        if (Parent is RecordingChoiceSlider replay && replay.PowerLevel > 0 && Enabled && UiMotion.Enabled && !SystemInformation.HighContrast && x > margin + 3f)
        {
            var now = UiFrameClock.DecorationSeconds;
            _flowPhase = (_flowPhase + Math.Clamp(now - _lastFlowTime, 0, .15) * replay.PulseCyclesPerSecond) % 1;
            _lastFlowTime = now;
            using var surface = new System.Drawing.Drawing2D.LinearGradientBrush(
                new RectangleF(margin, y - 2f * s, Math.Max(2f, x - margin), 4f * s), activeColor, activeColor, 0f);
            surface.InterpolationColors = new System.Drawing.Drawing2D.ColorBlend
            {
                Positions = [0, .125f, .25f, .375f, .5f, .625f, .75f, .875f, 1],
                Colors = Enumerable.Range(0, 9).Select(i => WindowTheme.Blend(activeColor, ReplaySelectionFlow.Colour(activeColor, i / 8d * replay.PulseCount, _flowPhase), replay.PowerLevel)).ToArray()
            };
            using var current = new Pen(surface, Math.Max(2f, 3f * s));
            g.DrawLine(current, margin, y, x, y);
        }
        if (ShowNotches)
        {
            using var notch = new Pen(Enabled ? WindowTheme.Secondary : WindowTheme.Muted, Math.Max(1f, 1.3f * s));
            var range = Parent as RecordingChoiceSlider;
            var count = range?.PaintedStopCount ?? Maximum - Minimum + 1;
            var lastX = float.NegativeInfinity;
            for (var index = 0; index < count; index++)
            {
                var fraction = range?.StopFraction(index) ?? index / (double)Math.Max(1, count - 1);
                var xAt = margin + (Width - margin * 2f) * (float)fraction;
                if (xAt - lastX < 2) continue;
                g.DrawLine(notch, xAt, y + 6f * s, xAt, y + 10f * s);
                lastX = xAt;
            }
        }
        var thumbBounds = ThumbBounds;
        if (!SystemInformation.HighContrast && (Parent is RecordingChoiceSlider || MicrophoneGainColors))
            RecordingControlSurface.PaintKnob(g, thumbBounds, thumbColor, _thumbFeedback, 90f);
        else
        {
            using var thumb = new SolidBrush(thumbColor);
            g.FillEllipse(thumb, thumbBounds);
        }
        if (Focused && ShowFocusCues) { using var focus = new Pen(TimelineSurface ? WindowTheme.TimelineAccent : WindowTheme.Accent); g.DrawEllipse(focus, x - 7, y - 7, 14, 14); }
    }
    protected override void OnValueChanged(EventArgs args)
    {
        base.OnValueChanged(args);
        if(SmoothSteps&&_positionMotion is not null)
        {
            var start=_displayValue;var target=Value;
            _positionMotion.Start(StepDuration?.Invoke(target) ?? 160,t=>{_displayValue=start+(target-start)*t;_face?.Invalidate();},()=>Settled?.Invoke());
        }
        else _displayValue=Value;
        if(MicrophoneGainColors&&_gainColorMotion is not null)
        {
            var start=_gainColor;var target=MicrophoneGainColor(Value);
            _gainColorMotion.Start(160,t=>{_gainColor=WindowTheme.Blend(start,target,t);_face?.Invalidate();});
        }
        _face?.Invalidate();
    }
    protected override void OnEnabledChanged(EventArgs args) { base.OnEnabledChanged(args); _face?.Invalidate(); }
    protected override void OnGotFocus(EventArgs args) { base.OnGotFocus(args); _face.Invalidate(); }
    protected override void OnLostFocus(EventArgs args) { base.OnLostFocus(args); _face.Invalidate(); }
    protected override void Dispose(bool disposing){if(disposing){_thumbMotion.Dispose();_gainColorMotion.Dispose();_positionMotion.Dispose();}base.Dispose(disposing);}
}
