namespace InstantReplay.Tray;

// Reuses the capture selectors' validated choices and change handlers.
internal sealed class RecordingChoiceSlider : GlassPanel
{
    private readonly ComboBox _choices;
    private readonly ModernSlider _slider=new(){Minimum=0,Maximum=1,Value=0,SmallChange=1,LargeChange=1};
    private readonly Font _valueFont=new(UiFonts.Family,24,FontStyle.Bold);
    private readonly Font _smallValueFont=new(UiFonts.Family,18,FontStyle.Bold);
    private readonly Font _wideValueFont=new(UiFonts.Family,27,FontStyle.Bold);
    private readonly Font _stopFont=new(UiFonts.Family,9);
    private readonly SlidingValueLabel _value=new(){Centered=true,TransitionDuration=330};
    private readonly GlassLabel _customLabel=new(){Text="Custom",TextAlign=ContentAlignment.MiddleRight};
    private readonly bool _hasCustom;
    private bool _syncing,_customPending;
    private readonly UiMotion _rangeMotion = new();
    private object[] _stops = [];
    private double[] _oldStopFractions = [];
    private double _rangeProgress = 1, _rangeTarget;
    private int? _displayedFps;

    internal int PaintedStopCount => _stops.Length;
    internal double StopFraction(int index)
    {
        var target = index / (double)Math.Max(1, _stops.Length - 1);
        return index < _oldStopFractions.Length ? _oldStopFractions[index] +
            (target - _oldStopFractions[index]) * _rangeProgress : target;
    }
    
    internal RecordingChoiceSlider(ComboBox choices,bool custom=false)
    {
        _value.Font=_valueFont;
        _hasCustom=custom;_choices=choices;Name=choices.Name+"Slider";AccessibleName=choices.AccessibleName;
        _slider.AccessibleName=choices.AccessibleName;_slider.StepDuration = index => index < _stops.Length && _stops[index] is int rate
            ? rate switch { >= 240 => 82, >= 144 => 105, >= 120 => 130, _ => 160 }
            : 160;
        _slider.ShowNotches=true;_slider.SmoothSteps=true;_slider.EndpointRequiresEdge=custom;
        choices.Visible=false;Controls.AddRange([choices,_slider,_value,_customLabel]);_customLabel.Visible=false;
        choices.SelectedIndexChanged+=(_,_)=>Sync();choices.EnabledChanged+=(_,_)=>{_slider.Enabled=choices.Enabled;};
        _slider.ValueChanged+=(_,_)=>
        {
            if(_syncing||_slider.Value>=Count)return;
            if(_hasCustom&&_slider.Value==Count-1){_customPending=true;_value.Text="Custom";return;}
            _customPending=false;_choices.SelectedIndex=_slider.Value;
        };
        _slider.Settled+=()=>{if(_customPending&&_slider.Value==Count-1)_choices.SelectedIndex=Count-1;};
        _customLabel.Click+=(_,_)=>{if(choices.Items.Count>0)_slider.Value=choices.Items.Count-1;};
        Sync();
    }
    internal void InvalidateFlow() { if (_slider.Enabled && _slider.Value > _slider.Minimum) _slider.Invalidate(true); }
    internal void ReleaseCustom(){_customPending=false;Sync();}
    internal double PowerLevel => (Parent?.Parent as RecordingToolbar)?.PowerLevel ?? 1;
    internal int PulseCount => (_choices.SelectedItem as int?) switch { >= 240 => 3, >= 120 => 2, _ => 1 };
    internal double PulseCyclesPerSecond => (_choices.SelectedItem is int fps ? fps : 60) switch
    {
        <= 30 => .28,
        <= 60 => .42,
        <= 120 => .70,
        <= 144 => .92,
        _ => 1.45
    };
    private int Count=>Math.Max(1,_choices.Items.Count);
    private void Sync()
    {
        if(_choices.SelectedIndex<0)return;
        var stops = _choices.Items.Cast<object>().ToArray();
        var target = _customPending ? Count - 1 : Math.Clamp(_choices.SelectedIndex, 0, Count - 1);
        var currentThumb = _slider.PresentedFraction ?? _slider.DisplayValue / Math.Max(1, _slider.Maximum);
        var end = target / (double)Math.Max(1, Count - 1);
        var rangeChanged = !_stops.SequenceEqual(stops) ||
            _rangeMotion.Running && Math.Abs(end - _rangeTarget) > .0001;
        if (rangeChanged)
        {
            _slider.PresentedFraction = currentThumb;
            var previousFractions = Enumerable.Range(0, _stops.Length).Select(StopFraction).ToArray();
            _oldStopFractions = stops.Select(stop =>
            {
                var oldIndex = Array.IndexOf(_stops, stop);
                return oldIndex >= 0 ? previousFractions[oldIndex] : 1;
            }).ToArray();
            _rangeProgress = 0;
            _stops = stops;
        }
        _syncing = true;
        try
        {
            _slider.Maximum = Math.Max(1, Count - 1);
            _slider.Value = target;
            if (rangeChanged) _slider.SettleTrackPosition();
            if (_choices.SelectedItem is int fps)
            {
                _value.SlideDirection = fps < _displayedFps ? -1 : 1;
                _displayedFps = fps;
            }
            _value.Text = _customPending ? "Custom" : _choices.SelectedItem is int rate
                ? $"{rate} FPS" : _choices.SelectedItem?.ToString()?.Replace("Custom · ", "") ?? "";
        }
        finally { _syncing = false; }
        if (rangeChanged && Visible && IsHandleCreated)
        {
            _rangeTarget = end;
            _rangeMotion.Start(300, progress =>
            {
                _rangeProgress = progress;
                _slider.PresentedFraction = currentThumb + (end - currentThumb) * progress;
                _slider.InvalidateTrackFace();
                Invalidate(new Rectangle(0, _slider.Bottom, Width, Height - _slider.Bottom));
            }, () =>
            {
                _slider.PresentedFraction = null;
                _slider.InvalidateTrackFace();
            }, interactive: true, highRefresh: true);
        }
        else if (rangeChanged)
        {
            _rangeProgress = 1;
            _slider.PresentedFraction = null;
        }
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);if(_slider is null)return;
        var small = Parent?.Parent is RecordingToolbar { Compact: true } || Height < UiScale.Px(115, 86);
        var valueHeight = small ? UiScale.Px(30, 22) : UiScale.Px(46, 30);
        var sliderHeight = small ? UiScale.Px(28, 20) : UiScale.Px(34, 24);
        var gap = small ? UiScale.Px(6, 4) : UiScale.Px(10, 6);
        var stopH = UiScale.Px(18, 13);
        var side = Math.Max(UiScale.Px(8, 5), (int)Math.Round(Width * .08));
        var contentHeight = valueHeight + gap + sliderHeight + UiScale.Px(4, 2) + stopH;
        var top = Math.Max(UiScale.Px(2, 1), (Height - contentHeight) / 2);
        var wide = !small && UiScale.LogicalViewport.Width >= 2350;
        _value.Font = small
            ? UiScale.Font(18f, FontStyle.Bold, minPt: 13f)
            : wide ? UiScale.Font(27f, FontStyle.Bold) : UiScale.Font(24f, FontStyle.Bold, minPt: 16.5f);
        _value.SetBounds(side, top, Math.Max(1, Width - side * 2), valueHeight);
        _slider.SetBounds(side, top + valueHeight + gap, Math.Max(UiScale.Px(20, 16), Width - side * 2 - (_hasCustom ? UiScale.Px(10, 6) : 0)), sliderHeight);
        _customLabel.Visible=false;
        _choices.SetBounds(0,0,1,1);
    }
    internal void PaintSurface(Graphics g)
    {
        WindowTheme.PaintCanvas(g, this, WindowTheme.Surface, Parent?.Parent);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        PaintSurface(e.Graphics);
        if(_choices is null)return;
        var labelY = _slider.Bottom + UiScale.Px(2, 1);
        var stopFont = UiScale.Font(9f, minPt: 6.75f);
        var labelH = UiScale.Px(18, 13);
        var edgeInset = UiScale.Px(8, 6);
        for(var i=0;i<_stops.Length;i++)
        {
            if(_hasCustom&&Width<UiScale.Px(240, 180)&&i>0&&i<Count-1&&(i%2==1||i==Count-2))continue;
            var label=_stops[i] is int fps?fps.ToString():(_stops[i].ToString()??"").Replace(" seconds","s").Replace(" minutes","m").Replace(" minute","m").Replace("Custom…","Custom").Replace("Custom · ","");
            if (_rangeMotion.Running && i > 0 && (StopFraction(i) - StopFraction(i - 1)) * (_slider.Width - edgeInset * 2) < UiScale.Px(23, 16)) continue;
            var at = _slider.Left + edgeInset + (_slider.Width - edgeInset * 2) * StopFraction(i);
            var labelWidth = _hasCustom && i == Count - 1 ? UiScale.Px(44, 34) : UiScale.Px(32, 24);
            var box = new Rectangle((int)Math.Clamp(at - labelWidth / 2d, 2, Math.Max(2, Width - labelWidth - 2)), labelY, labelWidth, labelH);
            var selected = i == _slider.Value;
            WindowTheme.DrawText(e.Graphics,label,stopFont,box,selected ? WindowTheme.Text : WindowTheme.Secondary,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        }
    }
    protected override void Dispose(bool disposing){base.Dispose(disposing);if(disposing){_rangeMotion.Dispose();_smallValueFont.Dispose();_valueFont.Dispose();_wideValueFont.Dispose();_stopFont.Dispose();}}
}
