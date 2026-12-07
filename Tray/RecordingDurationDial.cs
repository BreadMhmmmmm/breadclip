using System.Drawing.Drawing2D;
using InstantReplay.Poc;

namespace InstantReplay.Tray;

// Owns presentation only: the existing selector remains the duration/settings authority.
internal sealed class RecordingDurationDial : GlassPanel
{
    private readonly ComboBox _choices;
    private readonly IReadOnlyList<(string Name,int Seconds)> _durations;
    private readonly Func<int> _configuredSeconds;
    private readonly RoundedButton _minus=new("Previous replay length"){Name="ReplayLengthDecrease",AutoSize=false,MinimumSize=Size.Empty,CornerRadius=17,ReplayControlSurface=true};
    private readonly RoundedButton _plus=new("Next replay length"){Name="ReplayLengthIncrease",AutoSize=false,MinimumSize=Size.Empty,CornerRadius=17,ReplayControlSurface=true};
    private readonly SlidingValueLabel _value=new(){Name="ReplayLengthValue",Centered=true,TransitionDuration=MotionTokens.TextGlideMs};
    private readonly Font _numberFont=new("Segoe UI",24,FontStyle.Bold),_smallNumberFont=new("Segoe UI",14.5f,FontStyle.Bold),_unitFont=new(UiFonts.Family,8.5f),_smallUnitFont=new(UiFonts.Family,7.5f);
    private readonly UiMotion _sweep=new(),_thumbMotion=new();
    private double _position,_thumbFeedback,_thumbTarget;
    private double _sweepTarget = double.NaN;
    private bool _dragging,_customPending,_initialized;
    private int _previewIndex=-1,_displaySeconds;
    private int _customEntryDirection;
    private RectangleF _valueClip;
    internal double DisplayPosition=>_position;
    internal bool Animating => _sweep.Running || _value.Animating;
    internal async Task<bool> PresentSettledValueAsync(Func<bool> isCurrent)
    {
        // The selector can notify listeners before it retargets the dial.
        await Task.Yield();
        while (isCurrent() && Visible && Animating) await Task.Delay(12);
        if (!isCurrent() || !Visible) return false;
        Update();
        _value.Update();
        return true;
    }
    private bool Compact => Parent?.Parent is RecordingToolbar {Compact:true} || Width < UiScale.Px(155, 118);
    private int ButtonSize => Compact ? UiScale.Px(24, 24) : UiScale.Px(34, 24);
    // A narrow card gives its spare width to the dial instead of the gaps.
    private bool Narrow => !Compact && Width < UiScale.Px(250, 180);
    private int ButtonGap => Compact ? UiScale.Px(8, 5) : Narrow ? UiScale.Px(8, 6) : UiScale.Px(20, 9);
    internal RectangleF RingBounds
    {
        get
        {
            var sideSpace = ButtonSize + ButtonGap + (Narrow ? UiScale.Px(2, 1) : UiScale.Px(14, 9));
            var maxD = Compact ? UiScale.Px(72, 54) : UiScale.Px(108, 74);
            var topReserve = Compact ? UiScale.Px(24, 18) : UiScale.Px(34, 24);
            var bottomReserve = Compact ? UiScale.Px(12, 8) : UiScale.Px(16, 11);
            var diameter = Math.Max(46, Math.Min(maxD, Math.Min(Height - topReserve - bottomReserve, Width - 2 * sideSpace)));
            var ringTop = topReserve + Math.Max(0f, (Height - topReserve - bottomReserve - diameter) / 2f);
            return new((Width - diameter) / 2f, ringTop, diameter, diameter);
        }
    }
    internal RectangleF ThumbBounds
    {
        get
        {
            var ring = RingBounds;
            var position = double.IsFinite(_position) ? Math.Clamp(_position, 0, 1) : 0;
            var angle = (-90 + 360 * position) * Math.PI / 180;
            var radius = 5f * Math.Clamp(ring.Width / 108f, 0.62f, 1.45f);
            var centerX = ring.Left + ring.Width / 2;
            var centerY = ring.Top + ring.Height / 2;
            return new RectangleF(centerX + (float)Math.Cos(angle) * ring.Width / 2 - radius,
                centerY + (float)Math.Sin(angle) * ring.Height / 2 - radius, radius * 2, radius * 2);
        }
    }
    private int Count => _durations.Count + 1;
    private int CurrentStop => Math.Clamp(_choices.SelectedIndex,0,Count-1);
    private double StopPosition(int index) => (index+1d)/Count;
    internal RecordingDurationDial(ComboBox choices,IReadOnlyList<(string Name,int Seconds)> durations,Func<int> configuredSeconds)
    {
        _choices=choices;_durations=durations;_configuredSeconds=configuredSeconds;
        Name="ReplayDurationDial";AccessibleName="Replay length";AccessibleRole=AccessibleRole.Slider;TabStop=true;
        SetStyle(ControlStyles.Selectable|ControlStyles.ResizeRedraw,true);
        _minus.WithIcon("\uE738",true);_plus.WithIcon("\uE710",true);
        _minus.Borderless = _plus.Borderless = true;
        _minus.Paint += (s, e) => { var b = (Control)s!; var r = new RectangleF(3, 3, b.Width - 6, b.Height - 6); using var p = new GraphicsPath(); p.AddEllipse(r); RecordingControlSurface.PaintNeumorphicCard(e.Graphics, p, r, hover: _minus.HoverAmount); PaintSign(e.Graphics, b.ClientRectangle, WindowTheme.Blend(WindowTheme.Secondary, WindowTheme.Text, _minus.HoverAmount), false); };
        _plus.Paint += (s, e) => { var b = (Control)s!; var r = new RectangleF(3, 3, b.Width - 6, b.Height - 6); using var p = new GraphicsPath(); p.AddEllipse(r); RecordingControlSurface.PaintNeumorphicCard(e.Graphics, p, r, hover: _plus.HoverAmount); PaintSign(e.Graphics, b.ClientRectangle, WindowTheme.Blend(WindowTheme.Secondary, WindowTheme.Text, _plus.HoverAmount), true); };
        _minus.MinimumSize=_plus.MinimumSize=Size.Empty;
        _minus.IconPainter=(g,b,c)=>PaintSign(g,b,WindowTheme.Blend(c, WindowTheme.Text, _minus.HoverAmount),false);
        _plus.IconPainter=(g,b,c)=>PaintSign(g,b,WindowTheme.Blend(c, WindowTheme.Text, _plus.HoverAmount),true);
        _minus.Click+=(_,_)=>Step(-1);_plus.Click+=(_,_)=>Step(1);
        // This label is composited over the dial puck. Keep the WinForms child
        // surface transparent so its compact-window repaint never leaves an
        // opaque control-colour rectangle over the ring.
        _value.BackColor = Color.Transparent;
        _value.Font = _numberFont; _value.ConfigureSubtitle(_unitFont, 18); _value.Cursor = Cursors.Hand;
        _value.Click+=(_,_)=>Choose(Count-1);
        choices.Visible=false;Controls.AddRange([choices,_minus,_plus,_value]);
        choices.SelectedIndexChanged+=(_,_)=>Sync();choices.EnabledChanged+=(_,_)=>Sync();
        Sync();
    }
    private static void PaintSign(Graphics graphics,Rectangle bounds,Color color,bool plus)
    {
        var x=bounds.Left+bounds.Width/2f;
        var y=bounds.Top+bounds.Height/2f;
        using var pen=new Pen(color,1.5f);
        var half=Math.Min(6,bounds.Width*.2f);
        graphics.DrawLine(pen,x-half,y,x+half,y);
        if(plus)graphics.DrawLine(pen,x,y-half,x,y+half);
    }

    internal bool IsStepButtonAt(Point screenPoint) =>
        _minus.RectangleToScreen(_minus.ClientRectangle).Contains(screenPoint) ||
        _plus.RectangleToScreen(_plus.ClientRectangle).Contains(screenPoint);

    internal void ReleaseCustom(){_customPending=false;Sync();}
    private void ShowCustom()
    {
        _value.SetValue("Custom", "");
        FitValueTypography();
        AccessibleDescription="Custom replay length. Enter opens the duration picker.";
    }
    private int SecondsAt(int index)=>index>=0&&index<_durations.Count?_durations[index].Seconds:_configuredSeconds();
    private void ShowTime(int seconds)
    {
        if(seconds!=_displaySeconds)_value.SlideDirection=seconds>_displaySeconds?1:-1;_displaySeconds=seconds;
        var unit = seconds < 60 ? (Compact ? "sec" : "seconds") : seconds >= 3600 ? "hours" : Compact ? "mins" : "minutes";
        _value.SetValue(ReplayDuration.Clock(TimeSpan.FromSeconds(seconds)), unit);
        FitValueTypography();
        AccessibleDescription=$"{_value.Text} {unit}. Stops: 30 seconds, 1, 2, 3, 4, 5 minutes, then Custom. Arrow keys adjust; Enter opens Custom.";
    }
    private bool IsCustomPrompt => _customPending || (_choices.SelectedIndex >= 0 && _choices.SelectedIndex == _choices.Items.Count - 1);
    private void Sync()
    {
        if(_choices.SelectedIndex<0)return;
        var index=_customPending?Count-1:CurrentStop;
        if(!_dragging)
        {
            var target=TargetFor(index);
            if(!_initialized||!Visible||!IsHandleCreated){_position=target;_sweepTarget=target;_initialized=true;}
            else AnimateTo(target);
            if(IsCustomPrompt)ShowCustom();
            else ShowTime(SecondsAt(index));
        }
        _minus.Enabled=_choices.Enabled;_plus.Enabled=_choices.Enabled;
        _value.Enabled=_choices.Enabled;Invalidate();
    }
    private bool HasCustomAboveMax => !IsCustomPrompt && _choices.SelectedIndex == _durations.Count && _configuredSeconds() > _durations[^1].Seconds;
    private double TargetFor(int index) =>
        index == Count - 1 && HasCustomAboveMax ? 1d :
        index == Count - 1 && (double.IsNaN(_sweepTarget) ? _position : _sweepTarget) < .5 ? 0 : StopPosition(index);
    private void AnimateTo(double target)
    {
        if (target == _sweepTarget && (_sweep.Running || _position == target)) return;
        _sweepTarget = target;
        var from = _position;
        _sweep.Start(MotionTokens.TextGlideMs, t => { _position = from + (target - from) * t; Invalidate(); },
            easing: MotionTokens.TextGlideEase, interactive: true, highRefresh: true);
    }
    internal void Step(int direction)
    {
        if(direction==0)return;
        var stop=_customPending?Count-1:CurrentStop;
        if (stop == Count - 1 && Math.Sign(direction) == (_customEntryDirection != 0 ? _customEntryDirection : _sweepTarget >= .5 ? 1 : -1)) return;
        _value.SlideDirection = Math.Sign(direction);
        Choose((stop + direction + Count) % Count, entryDirection: Math.Sign(direction));
    }
    private void Choose(int index, int entryDirection = 0)
    {
        if(!_choices.Enabled||_choices.Items.Count==0)return;
        index=Math.Clamp(index,0,Count-1);_customPending=index==Count-1;
        _customEntryDirection = _customPending ? entryDirection : 0;
        var selected = _customPending ? _choices.Items.Count - 1 : index;
        if (_choices.SelectedIndex == selected) Sync();
        else _choices.SelectedIndex = selected;
    }
    private double PositionAt(Point point)
    {
        var ring=RingBounds;var angle=(Math.Atan2(point.Y-(ring.Top+ring.Height/2),point.X-(ring.Left+ring.Width/2))*180/Math.PI+450)%360;
        // The top stop is shared by the two ends of the circular input range.
        return angle/360;
    }
    private bool OverRing(Point point)
    {var ring=RingBounds;var dx=point.X-(ring.Left+ring.Width/2);var dy=point.Y-(ring.Top+ring.Height/2);return Math.Abs(Math.Sqrt(dx*dx+dy*dy)-ring.Width/2)<=14;}
    private void ThumbFeedback(double target)
    {if(_thumbTarget==target)return;_thumbTarget=target;var from=_thumbFeedback;_thumbMotion.Start(140,t=>{_thumbFeedback=from+(target-from)*t;Invalidate();});}
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);if(e.Button!=MouseButtons.Left||!_choices.Enabled||!OverRing(e.Location))return;
        Focus();_dragging=Capture=true;_previewIndex=-1;ThumbFeedback(1);DragAt(e.Location);
    }
    private void DragAt(Point point)
    {
        var raw = PositionAt(point);
        _sweep.Stop();
        _position = raw;
        _sweepTarget = raw;
        var index=((int)Math.Round(raw*Count)-1+Count)%Count;
        if(index!=_previewIndex)
        {
            var prev = _previewIndex;
            _previewIndex=index;
            _value.SlideDirection = prev >= 0 && index < prev ? -1 : 1;
            if(index==Count-1)ShowCustom();
            else ShowTime(SecondsAt(index));
        }
        Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {base.OnMouseMove(e);if(_dragging)DragAt(e.Location);else {var over=OverRing(e.Location);Cursor=over&&_choices.Enabled?Cursors.Hand:Cursors.Default;ThumbFeedback(over?.5:0);}}
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);if(!_dragging||e.Button!=MouseButtons.Left)return;
        var index=_previewIndex;_dragging=false;Capture=false;ThumbFeedback(0);
        if (index >= 0) { AnimateTo(TargetFor(index)); Choose(index); }
        else Sync();
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {base.OnMouseCaptureChanged(e);if(_dragging&&!Capture){_dragging=false;Sync();}}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);if(!_dragging)ThumbFeedback(0);}
    protected override bool IsInputKey(Keys keyData)=>keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End||base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);if(!_choices.Enabled)return;
        switch(e.KeyCode)
        {
            case Keys.Left:case Keys.Down:Step(-1);break;
            case Keys.Right:case Keys.Up:Step(1);break;
            case Keys.Home:Choose(0);break;
            case Keys.End:case Keys.Enter:Choose(Count-1);break;
            default:return;
        }
        e.Handled=e.SuppressKeyPress=true;
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {base.OnMouseWheel(e);if(e is HandledMouseEventArgs handled)handled.Handled=true;Step(Math.Sign(e.Delta));}
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
    private Font CreateFittedValueFont(float targetPixels, float maxTextWidth)
    {
        var px = Math.Max(9f, targetPixels);
        var font = UiScale.PixelFont(px, FontStyle.Bold, familyOverride: "Segoe UI");
        var probeText = string.IsNullOrEmpty(_value.Text) || _value.Text == "5:00" ? "5:00" : _value.Text;
        var samples = probeText == "5:00" ? new[] { "5:00" } : new[] { "5:00", probeText };
        var flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        var widest = 0;
        foreach (var sample in samples)
        {
            widest = Math.Max(widest, TextRenderer.MeasureText(sample, font, new Size(int.MaxValue, int.MaxValue), flags | TextFormatFlags.NoPadding).Width + 6);
            widest = Math.Max(widest, TextRenderer.MeasureText(sample, font, new Size(int.MaxValue, int.MaxValue), flags).Width + 2);
            if (UiFonts.Present(font) is { } alt && !ReferenceEquals(alt, font))
            {
                widest = Math.Max(widest, TextRenderer.MeasureText(sample, alt, new Size(int.MaxValue, int.MaxValue), flags | TextFormatFlags.NoPadding).Width + 6);
                widest = Math.Max(widest, TextRenderer.MeasureText(sample, alt, new Size(int.MaxValue, int.MaxValue), flags).Width + 2);
            }
        }
        if (widest > maxTextWidth && maxTextWidth > 10f)
        {
            var shrunkPx = Math.Max(9f, px * (maxTextWidth / widest) * 0.96f);
            if (Math.Abs(shrunkPx - px) > 0.25f)
                font = UiScale.PixelFont(shrunkPx, FontStyle.Bold, familyOverride: "Segoe UI");
        }
        return font;
    }

    private void FitValueTypography(float? availableTextWidth = null)
    {
        if (_value is null || Width < 2 || Height < 2) return;
        var ring = RingBounds;
        if (!float.IsFinite(ring.Width) || ring.Width < 12f) return;
        var compactText = Compact || ring.Width < 105f * Math.Max(1f, UiScale.DpiScale) * 0.85f;
        var dialScale = Math.Clamp(ring.Width / 108f, 0.62f, 1.45f);
        var puckDiameter = Math.Max(24f, ring.Width - 14f * dialScale - 2f);
        // Fit wide stops like "5:00" inside the circular puck's chord at the text band so '5' and '0' never clip.
        var avail = availableTextWidth ?? (_value.Width > 20 ? _value.Width : puckDiameter * 0.78f);
        var maxTextWidth = Math.Max(14f, avail - 8f);
        var targetPx = UiFonts.PixelsAt100Percent((compactText ? 15f : 23f) * Math.Max(0.70f, dialScale));
        var nextFont = CreateFittedValueFont(targetPx, maxTextWidth);
        if (!ReferenceEquals(_value.Font, nextFont))
            _value.Font = nextFont;
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);if(_value is null)return;var ring=RingBounds;var center=ring.Top+ring.Height/2;
        var size=ButtonSize;var gap=ButtonGap;
        _minus.CornerRadius = _plus.CornerRadius = Math.Max(8, size / 2);
        var buttonY=Math.Clamp((int)center-size/2,0,Math.Max(0,Height-size));
        _minus.SetBounds(Math.Max(0,(int)ring.Left-gap-size),buttonY,size,size);
        _plus.SetBounds(Math.Min(Math.Max(0,Width-size),(int)ring.Right+gap),buttonY,size,size);
        var compactText = Compact || ring.Width < 105f * Math.Max(1f, UiScale.DpiScale) * 0.85f;
        var dialScale = Math.Clamp(ring.Width / 108f, 0.62f, 1.45f);
        var subFont = UiScale.PixelFont(UiFonts.PixelsAt100Percent((compactText ? 7.5f : 8.5f) * Math.Max(0.75f, dialScale)), FontStyle.Regular);
        var subH = Math.Max(11, (int)Math.Round((compactText ? 12 : 16) * dialScale));
        _value.ConfigureSubtitle(subFont, subH);
        var puckRadius = Math.Max(12f, (ring.Width - 14f * dialScale - 2f) / 2f);
        var valueHeight = Math.Max(20, (int)Math.Round((compactText ? 22 : 30) * dialScale));
        var totalHeight = Math.Min(valueHeight + subH, Math.Max(22, (int)Math.Floor(puckRadius * 1.24f)));
        // Keep all four corners of _value strictly inside the circular puck so it can never paint over the green arc.
        var halfH = totalHeight / 2f;
        var inscribedWidth = 2f * (float)Math.Sqrt(Math.Max(16f, (puckRadius - 1f) * (puckRadius - 1f) - halfH * halfH));
        var labelWidth = Math.Max(20, (int)Math.Floor(inscribedWidth));
        FitValueTypography(labelWidth);
        var valueTop = (int)Math.Round(center - totalHeight / 2f);
        _value.SetBounds((int)Math.Round(ring.Left + ring.Width / 2f - labelWidth / 2f), valueTop, labelWidth, totalHeight);
        // The value has its own native paint surface. Keep that surface inside
        // the puck so it cannot cover the live arc or thumb during a resize.
        var clip = RectangleF.Inflate(ring, -7f * dialScale - 1, -7f * dialScale - 1);
        clip.Offset(-_value.Left, -_value.Top);
        if (clip != _valueClip)
        {
            using var outline = new GraphicsPath();
            outline.AddEllipse(clip);
            var previous = _value.Region;
            _value.Region = new Region(outline);
            previous?.Dispose();
            _valueClip = clip;
        }
        _choices.SetBounds(0,0,1,1);
        if(IsCustomPrompt)ShowCustom();
        else if(_initialized)ShowTime(SecondsAt(CurrentStop));
    }
    internal void InvalidateFlow() { if (_choices.Enabled && _position > 0) Invalidate(Rectangle.Ceiling(RectangleF.Inflate(RingBounds, 10, 10))); }
    private bool _disableSheen;
    internal void PaintSurface(Graphics g,bool animated=true)
    {
        WindowTheme.PaintCanvas(g,this,WindowTheme.Surface);
        var ring=RingBounds;
        if (!float.IsFinite(ring.Width) || !float.IsFinite(ring.Height) || ring.Width < 1 || ring.Height < 1) return;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        var s = Math.Clamp(ring.Width / 108f, 0.62f, 1.45f);
        // Braun Concentric Rotary Dial: outer extruded bezel -> debossed accent ring channel -> raised center puck
        var outer = RectangleF.Inflate(ring, 12f * s, 12f * s);
        using (var outerPath = new GraphicsPath())
        {
            outerPath.AddEllipse(outer);
            RecordingControlSurface.PaintNeumorphicCard(g, outerPath, outer, densityScale: s);
        }
        var channel = RectangleF.Inflate(ring, 2.5f * s, 2.5f * s);
        using (var channelPath = new GraphicsPath())
        {
            channelPath.AddEllipse(channel);
            RecordingControlSurface.PaintNeumorphicInset(g, channelPath, channel, densityScale: s);
        }
        var puck = RectangleF.Inflate(ring, -7f * s, -7f * s);
        using (var puckPath = new GraphicsPath())
        {
            puckPath.AddEllipse(puck);
            RecordingControlSurface.PaintNeumorphicCard(g, puckPath, puck, densityScale: s);
        }
        using var track=new Pen(Color.FromArgb(WindowTheme.Light ? 36 : 34, WindowTheme.Text), Math.Max(3f, 4.5f * s));g.DrawEllipse(track,ring);
        if(!animated)return;
        var green=_choices.Enabled?WindowTheme.RecordingActive:WindowTheme.Muted;
        var centerX=ring.Left+ring.Width/2;
        var centerY=ring.Top+ring.Height/2;
        for(var index=0;index<Count;index++)
        {
            var radians=(-90+360*StopPosition(index))*Math.PI/180;
            var dx=(float)Math.Cos(radians);
            var dy=(float)Math.Sin(radians);
            var radius=ring.Width/2;
            var custom = index == Count - 1;
            var r0 = radius + 5f * s;
            var r1 = radius + (custom ? 10.5f : 9.5f) * s;
            using var darkNotch = new Pen(Color.FromArgb(WindowTheme.Light ? 95 : 175, Color.Black), Math.Max(1.4f, (custom ? 2.6f : 2.1f) * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            using var lightNotch = new Pen(Color.FromArgb(WindowTheme.Light ? 210 : 88, WindowTheme.Text), Math.Max(0.9f, (custom ? 1.5f : 1.2f) * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(darkNotch, centerX + dx * r0, centerY + dy * r0, centerX + dx * r1, centerY + dy * r1);
            g.DrawLine(lightNotch, centerX + dx * r0 + 0.8f * s, centerY + dy * r0 + 0.8f * s, centerX + dx * r1 + 0.8f * s, centerY + dy * r1 + 0.8f * s);
        }
        var customFont = UiScale.PixelFont(UiFonts.PixelsAt100Percent((Compact ? 7.5f : 8.5f) * Math.Max(0.75f, s)));
        var customW = (int)Math.Round(62f * s);
        var customH = Math.Max(11, (int)Math.Round(13f * s));
        var customY = Math.Max(0, (int)Math.Round(outer.Top - customH - 8f * s));
        WindowTheme.DrawText(g,"Custom",customFont,new Rectangle((int)centerX-customW/2,customY,customW,customH),
            WindowTheme.Secondary,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        var arcRect = RectangleF.Inflate(ring, -1.5f * s, -1.5f * s);
        using var arc=new Pen(green,Math.Max(3.5f, 5.5f * s)){StartCap=LineCap.Round,EndCap=LineCap.Round};var position = double.IsFinite(_position) ? Math.Clamp(_position, 0, 1) : 0;
        var sweep=(float)(360*position);
        if(sweep>=359.5f)g.DrawEllipse(arc,arcRect);
        else if(sweep>=.5f)g.DrawArc(arc,arcRect,-90,sweep);
        var power = (Parent?.Parent as RecordingToolbar)?.PowerLevel ?? 1;
        if (!_disableSheen && power > 0 && _choices.Enabled && UiMotion.Enabled && !SystemInformation.HighContrast && sweep >= 2)
        {
            try
            {
                // Equal arcs avoid a near-zero tail when a sweep lands just past a six-degree boundary.
                var segments = Math.Max(1, (int)Math.Ceiling(sweep / 12));
                var segmentSweep = sweep / segments;
                using var sheen = new Pen(green, Math.Max(1.8f, 2.75f * s));
                for (var index = 0; index < segments; index++)
                {
                    var offset = index * segmentSweep;
                    sheen.Color = WindowTheme.Blend(green, ReplaySelectionFlow.Colour(green, offset / 360), power);
                    var overlap = index + 1 < segments ? .35f : 0f;
                    g.DrawArc(sheen, ring, -90 + offset, segmentSweep + overlap);
                }
            }
            catch (System.Runtime.InteropServices.ExternalException error) when (error.HResult == unchecked((int)0x8000FFFF))
            {
                // A rejected decorative path must not disable the duration control.
                _disableSheen = true;
                System.Diagnostics.Trace.TraceWarning("Replay duration sheen disabled after a GDI+ paint failure: {0}", error.Message);
            }
        }
        var thumbBounds = ThumbBounds;
        if (SystemInformation.HighContrast)
        {
            using var thumb = new SolidBrush(green);
            g.FillEllipse(thumb, thumbBounds);
        }
        else RecordingControlSurface.PaintKnob(g, thumbBounds, green, _thumbFeedback, (float)(360 * position));
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        PaintSurface(e.Graphics);
        base.OnPaint(e);
    }
    protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(!Visible){_sweep?.Stop();_thumbMotion?.Stop();}else if(_choices is not null)Sync();}
    protected override void Dispose(bool disposing)
    {if(disposing){_sweep.Dispose();_thumbMotion.Dispose();_numberFont.Dispose();_smallNumberFont.Dispose();_unitFont.Dispose();}base.Dispose(disposing);}
}
