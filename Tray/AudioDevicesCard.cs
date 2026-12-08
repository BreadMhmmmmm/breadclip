using InstantReplay.Poc.Audio;

namespace InstantReplay.Tray;

internal sealed class AudioDevicesCard : GlassPanel
{
    internal const int HomeHeight = 376;
    internal const int InlineHeight = 398;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Compact { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool HomeInline{get;set;}
    private readonly GlassLabel _title = new() { Text = "Your audio", AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
    private readonly GlassLabel _outputCaption = new() { Text = "Windows playback", AutoSize = false };
    private readonly GlassLabel _output = new() { Text = "Loading devices…", AutoEllipsis = true, AutoSize = false };
    private readonly GlassLabel _inputCaption = new() { Text = "Microphone", AutoSize = false };
    private readonly ModernComboBox _input = new() { Name = "MicrophoneDevice", AccessibleName = "Recorder microphone input" };
    private readonly RoundedButton _refresh = new RoundedButton("Refresh audio devices"){Name="RefreshAudioDevices",HoverGrow=true}.WithIcon("\uE72C", true);
    private readonly RoundedButton _apply = new("Apply input") { AutoSize = false, MinimumSize = Size.Empty, Name = "ApplyMicrophoneDevice" };
    private readonly GlassLabel _note = new() { Text = "Apply clears unsaved history.", AutoSize = false };
    private readonly MicrophoneMeter _meter = new();
    private readonly RecordingSwitch _includeMicrophone = new()
    { Name = "QuickIncludeMicrophone", AccessibleName = "Include microphone in clips" };
    private readonly GlassLabel _includeCaption = new() { Text = "Include microphone in clips", AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
    private readonly GlassLabel _gainCaption = new() { Text = "Mic volume", AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
    private readonly GlassLabel _gainValue = new() { Name = "QuickMicrophoneVolumeValue", Text = "100%", AutoSize = false, TextAlign = ContentAlignment.MiddleRight };
    private readonly ModernSlider _gain = new()
    { MicrophoneGainColors=true, Name = "QuickMicrophoneVolume", Minimum = 1, Maximum = 200, Value = 100, SmallChange = 1, LargeChange = 10, AccessibleName = "Microphone volume percent" };
    private bool _syncingGain;
    private double _microphoneGain = 1;
    internal void ConfigureMicrophoneMeter(Func<float> level,Func<bool> active)=>_meter.SetSource(level,active);
    private Font _meta = UiScale.DensityFont(10f, 1f, minPt: 6.75f);
    private Font _heading = UiScale.DensityFont(12f, 1f, FontStyle.Bold, minPt: 8f);
    private readonly Action<string, Exception> _log;
    internal string Summary=>$"{_output.Text} · Mic: {(_input.SelectedItem is AudioInputDevice device?device.Id is null?"Default":device.Name:"Default")}";
    private string? _current;
    private bool _canConfigure, _refreshing, _changingMicrophone,_refreshSpinning;
    private string _audioStatus="Microphone included";
    private Task _refreshTask = Task.CompletedTask;
    internal event Func<string?, Task<bool>>? InputApplyRequested;
    internal event Func<bool, Task<bool>>? MicrophoneApplyRequested;
    internal event Func<int, bool>? MicrophoneGainApplyRequested;

    private float _density=1;
    private int _dividerY;
    private string _fontFamily = UiFonts.StyleFamily;
    private int P(int value)=>(int)Math.Round(value*_density);
    private static int MeasureLineHeight(Font font, int minScaled) =>
        Math.Max(Math.Max(1, minScaled), TextRenderer.MeasureText("Ag", font, Size.Empty, TextFormatFlags.NoPadding).Height + 2);

    internal int RequiredInlineHeight()
    {
        if (!HomeInline) return P(InlineHeight);
        ApplyMaterialPalette();
        var machined = DashboardWidgetSurface.Toaster;
        var titleH = Math.Max(P(33), MeasureLineHeight(_title.Font, P(24)));
        var wellTop = Math.Max(P(57), P(14) + titleH + Math.Max(4, P(8)));
        var outCapH = MeasureLineHeight(_outputCaption.Font, P(18));
        var outCapY = Math.Max(P(72), wellTop + Math.Max(6, P(12)));
        var outH = MeasureLineHeight(_output.Font, P(24));
        var outY = Math.Max(P(92), outCapY + outCapH + Math.Max(1, P(2)));
        var divY = outY + outH + Math.Max(5, P(9));

        var inCapH = MeasureLineHeight(_inputCaption.Font, P(machined ? 16 : 18));
        var meterH = Math.Max(10, P(14));
        var captionRowH = Math.Max(inCapH, meterH);
        var captionTop = Math.Max(P(155) - captionRowH - Math.Max(2, P(4)), divY + Math.Max(5, P(8)));
        var inputTop = Math.Max(P(155), captionTop + captionRowH + Math.Max(3, P(4)));
        var inputH = Math.Max(P(34), _input.PreferredHeight);
        var wellBottom = inputTop + inputH + Math.Max(6, P(9));

        var switchH = Math.Max(24, P(32));
        var includeH = Math.Max(switchH, MeasureLineHeight(_includeCaption.Font, P(24)));
        var includeTop = Math.Max(P(213), wellBottom + Math.Max(8, P(12)));

        var gainLabelH = MeasureLineHeight(_gainCaption.Font, P(22));
        var gainSliderH = Math.Max(22, P(28));
        var gainWellPadTop = Math.Max(6, P(8));
        var gainWellPadBot = Math.Max(5, P(7));
        var noteH = MeasureLineHeight(_note.Font, P(24));
        var applyH = Math.Max(P(30), MeasureLineHeight(_apply.Font, P(24)) + 4);
        var footerH = Math.Max(noteH, applyH);

        var minGainTop = Math.Max(P(264), includeTop + includeH + Math.Max(10, P(16)) + gainWellPadTop);
        var needed = minGainTop + gainLabelH + Math.Max(2, P(4)) + gainSliderH + gainWellPadBot + Math.Max(8, P(14)) + footerH + Math.Max(8, P(12));
        return Math.Max(P(InlineHeight), needed);
    }
    private Font DensityFont(float referencePt, float density, FontStyle style, float minPt)
    {
        Font? preferred = null;
        try { preferred = UiScale.DensityFont(referencePt, density, style, minPt); }
        catch (ArgumentException error) { _log("audio_widget_font_invalid", error); }
        if (preferred is not null && UiScale.IsFontRenderable(preferred)) return preferred;

        try
        {
            var fallback = UiScale.DensityFont(referencePt, density, style, minPt, "Segoe UI");
            if (UiScale.IsFontRenderable(fallback))
            {
                _log("audio_widget_font_fallback", new ArgumentException(
                    $"The selected UI font could not create a GDI font handle at density {density:F3}; using Segoe UI for the Audio widget."));
                return fallback;
            }
        }
        catch (ArgumentException error) { _log("audio_widget_font_fallback_failed", error); }

        var systemFont = SystemFonts.MessageBoxFont;
        if (systemFont is not null && UiScale.IsFontRenderable(systemFont))
        {
            _log("audio_widget_font_system_fallback", new ArgumentException(
                $"UI fonts could not create a GDI font handle at density {density:F3}; using the Windows message font."));
            return systemFont;
        }

        try
        {
            var generic = UiScale.DensityFont(referencePt, density, style, minPt, FontFamily.GenericSansSerif.Name);
            if (UiScale.IsFontRenderable(generic))
            {
                _log("audio_widget_font_generic_fallback", new ArgumentException(
                    $"Windows' message font could not create a GDI font handle at density {density:F3}; using the generic sans-serif font."));
                return generic;
            }
        }
        catch (ArgumentException error) { _log("audio_widget_font_generic_fallback_failed", error); }

        throw new InvalidOperationException("Windows could not provide a renderable font for the Audio widget.");
    }
    internal void SetDensity(float density)
    {
        if (Math.Abs(_density - density) < 0.004f && _fontFamily == UiFonts.StyleFamily) return;
        _density = density;
        _fontFamily = UiFonts.StyleFamily;
        _heading = DensityFont(12f, density, FontStyle.Bold, minPt: 8f);
        _meta = DensityFont(10f, density, FontStyle.Regular, minPt: 6.75f);
        SuspendLayout();
        try
        {
            foreach (var control in new Control[] { _outputCaption, _output, _inputCaption, _input, _note, _includeCaption, _gainCaption, _gainValue }) control.Font = _meta;
            _apply.Font = DensityFont(9.5f, density, FontStyle.Bold, minPt: 6.75f);
            _apply.CornerRadius = Math.Max(6, P(10));
            _title.Font = _heading;
        }
        finally { ResumeLayout(false); }
        PerformLayout(); Invalidate();
    }
    internal AudioDevicesCard(Action<string, Exception> log)
    {
        _log = log; Name = "DashboardAudioDevices";
        _refresh.MinimumSize = Size.Empty;
        _title.Font = _heading; _outputCaption.Font = _inputCaption.Font = _note.Font = _includeCaption.Font = _meta;
        _gainCaption.Font = _gainValue.Font = _meta;
        _note.AutoEllipsis = true;
        _meter.AccessibleDescription = "Selected recording microphone level. Starts with recording.";
        _apply.AccessibleDescription = "Apply input clears unsaved replay history. Saved clips stay intact.";
        _note.AccessibleDescription = "Apply input clears unsaved replay history. Saved clips stay intact.";
        _includeMicrophone.AccessibleDescription = "Include microphone in clips. Changing this while recording clears unsaved replay history. Saved clips are kept.";
        _gain.AccessibleDescription = "Microphone volume · 100% is the original level. Changes apply without restarting capture.";
        Controls.AddRange([_title, _outputCaption, _output, _inputCaption, _input, _refresh, _apply, _note, _meter, _includeCaption, _includeMicrophone, _gainCaption, _gainValue, _gain]);
        _input.SelectedIndexChanged += (_, _) => UpdateApply();
        _refresh.Click += async (_, _) =>
        {
            if(_refreshSpinning)return;_refreshSpinning=true;_refresh.Enabled=false;
            try{await Task.WhenAll(_refresh.SpinIconAsync(),RefreshDevicesAsync());}
            finally{_refreshSpinning=false;if(!IsDisposed)_refresh.Enabled=_canConfigure;}
        };
        _apply.Click += async (_, _) => await ApplySelectedAsync();
        _includeMicrophone.Click += async (_, _) => await ApplyMicrophoneAsync(!_includeMicrophone.Checked);
        _gain.ValueChanged += (_, _) =>
        {
            if (_syncingGain) return;
            if (_canConfigure && MicrophoneGainApplyRequested?.Invoke(_gain.Value) == true)
            { _microphoneGain = _gain.Value / 100d; _gainValue.Text = $"{_gain.Value}%"; }
            else UpdateMicrophoneGain(_microphoneGain);
        };
    }
    internal void UpdateMicrophoneGain(double gain)
    {
        _microphoneGain = AudioMixSettings.ValidateGain(gain);
        var percent = (int)Math.Round(gain * 100);
        _syncingGain = true;
        try
        {
            // Keep older saved 0–400% settings representable without changing them on load.
            _gain.Minimum = Math.Min(1, percent); _gain.Maximum = Math.Max(200, percent);
            _gain.Value = percent; _gainValue.Text = $"{percent}%";
        }
        finally { _syncingGain = false; }
    }
    internal async Task<bool> ApplyMicrophoneAsync(bool included)
    {
        if (!_canConfigure || _changingMicrophone || MicrophoneApplyRequested is not { } apply) return false;
        var previous = _includeMicrophone.Checked;
        _changingMicrophone = true;
        _includeMicrophone.Checked = included;
        try
        {
            var applied = await apply(included);
            if (!IsDisposed && !applied)
            {
                _includeMicrophone.Checked = previous;
                _note.Text = "Mic change failed. Try again.";
            }
            return applied;
        }
        catch (Exception error)
        {
            _log("microphone_toggle_failed", error);
            if (!IsDisposed) { _includeMicrophone.Checked = previous; _note.Text = "Mic change failed. Try again."; }
            return false;
        }
        finally
        {
            _changingMicrophone = false;
            if (!IsDisposed) _includeMicrophone.Enabled = _canConfigure;
        }
    }
    internal async Task<bool> ApplySelectedAsync()
    {
        if (!_canConfigure || _input.SelectedItem is not AudioInputDevice selected) return false;
        _apply.Enabled = false;
        try { return InputApplyRequested is { } apply && await apply(selected.Id); }
        catch (Exception error) { _log("microphone_selection_ui_failed", error); _note.Text = "Input change failed. Refresh devices."; return false; }
        finally { if (!IsDisposed) UpdateApply(); }
    }
    internal void UpdateState(bool enabled, string? selected, bool microphoneEnabled, string status)
    {
        var changed = _current != selected; _current = selected; _canConfigure = enabled;
        _audioStatus=microphoneEnabled?"Microphone included in clips":"Microphone is off";
        if(changed&&HomeInline)_note.Text=_audioStatus;
        _input.Enabled = enabled; _refresh.Enabled = enabled && !_refreshing && !_refreshSpinning;
        _includeMicrophone.Checked = microphoneEnabled;
        _includeMicrophone.Enabled = enabled && !_changingMicrophone;
        _gain.Enabled = enabled;
        _inputCaption.Text = Compact ? microphoneEnabled ? "Microphone" : "Mic · off" : microphoneEnabled ? "Microphone input" : "Microphone input · recording off";
        _input.AccessibleDescription = status;
        if (changed || _input.SelectedItem is null) SelectCurrent();
        _meter.RefreshActivity(); UpdateApply();
    }
    private void SelectCurrent()
    {
        var match = _input.Items.Cast<AudioInputDevice>().FirstOrDefault(device => device.Id == _current);
        if (match is null && _current is not null)
        {
            match = new AudioInputDevice(_current, "Selected microphone unavailable"); _input.Items.Add(match);
        }
        _input.SelectedItem = match;
    }
    private void UpdateApply()
    {
        var pending = _input.SelectedItem is AudioInputDevice device && device.Id != _current;
        _apply.Visible = pending; _note.Visible = HomeInline || pending;
        if(HomeInline&&!_note.Text.StartsWith("Input change failed",StringComparison.Ordinal))_note.Text=pending?"Apply clears unsaved history.":"Mic on/off clears unsaved history.";
        _apply.Enabled = pending && _canConfigure && !_refreshing;
    }
    internal Task RefreshDevicesAsync()
    {
        if (IsDisposed || _input.DroppedDown) return Task.CompletedTask;
        return _refreshTask.IsCompleted ? _refreshTask = RefreshDevicesCoreAsync() : _refreshTask;
    }
    private async Task RefreshDevicesCoreAsync()
    {
        _refreshing = true; _refresh.Enabled = false;
        try
        {
            var devices = await Task.Run(AudioDevices.Enumerate);
            if (IsDisposed) return;
            var pending = _input.SelectedItem as AudioInputDevice;
            if (_output.Text != devices.Playback) _output.Text = devices.Playback;
            _output.AccessibleDescription = devices.Playback;
            var choices = devices.Inputs.ToList();
            if (_current is not null && !choices.Any(device => device.Id == _current))
                choices.Add(new AudioInputDevice(_current, "Selected microphone unavailable"));
            if (_input.Items.Cast<AudioInputDevice>().SequenceEqual(choices)) return;
            _input.BeginUpdate();
            try
            {
                _input.Items.Clear(); _input.Items.AddRange(choices.ToArray()); SelectCurrent();
                if (pending is not null && pending.Id != _current && devices.Inputs.FirstOrDefault(device => device.Id == pending.Id) is { } choice)
                    _input.SelectedItem = choice;
            }
            finally { _input.EndUpdate(); }
        }
        catch (Exception error)
        {
            _log("audio_device_enumeration_failed", error);
            if (!IsDisposed) _output.Text = "Devices unavailable · refresh to retry";
        }
        finally { _refreshing = false; if (!IsDisposed) { _refresh.Enabled = _canConfigure&&!_refreshSpinning; UpdateApply(); } }
    }
    protected override void OnVisibleChanged(EventArgs e)
    { base.OnVisibleChanged(e); if (Visible && _input is not null) _ = RefreshDevicesAsync(); }
    internal void ApplyMaterialPalette()
    {
        var machined = HomeInline && DashboardWidgetSurface.Toaster;
        _title.ForeColor = machined ? DashboardWidgetSurface.ChassisInk : WindowTheme.Text;
        _note.ForeColor = machined ? DashboardWidgetSurface.ChassisInk : WindowTheme.Secondary;
        var deviceFont = machined
            ? UiScale.PixelFont(Math.Max(_meta.Size * .8f, UiFonts.PixelsAt100Percent(7.5f)))
            : _meta;
        _outputCaption.Font = _output.Font = _inputCaption.Font = _input.Font = deviceFont;
        if (HomeInline) _title.Text = machined ? "AUDIO" : "Audio";
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e); if (_input is null) return;
        _outputCaption.ForeColor = _inputCaption.ForeColor = _note.ForeColor = WindowTheme.Secondary;
        _includeMicrophone.Visible = _includeCaption.Visible = HomeInline;
        _gain.Visible = _gainCaption.Visible = _gainValue.Visible = HomeInline;
        _refresh.Borderless = false;
        _refresh.RaisedSurface = HomeInline;
        _refresh.CornerRadius = HomeInline ? 6 : 10;
        if(_note.Text is "Apply clears unsaved history." or "Clears unsaved history.")_note.Text=HomeInline?"Clears unsaved history.":"Apply clears unsaved history.";
        if(HomeInline)
        {
            ApplyMaterialPalette();_apply.Text="Apply";
            var machined = DashboardWidgetSurface.Toaster;
            var titleH = Math.Max(P(33), MeasureLineHeight(_title.Font, P(24)));
            var refreshS = Math.Max(24, P(30));
            _title.SetBounds(P(16), P(14), Math.Max(P(1), Width - refreshS - P(42)), titleH);
            _refresh.SetBounds(Width - refreshS - P(8), P(16), refreshS, refreshS);

            var wellTop = Math.Max(P(57), _title.Bottom + Math.Max(4, P(8)));
            _outputCaption.Visible = true;
            _outputCaption.Text = "Playback";
            var outCapH = MeasureLineHeight(_outputCaption.Font, P(18));
            var outCapY = Math.Max(P(72), wellTop + Math.Max(6, P(12)));
            var outH = MeasureLineHeight(_output.Font, P(24));
            var outY = Math.Max(P(92), outCapY + outCapH + Math.Max(1, P(2)));
            _outputCaption.SetBounds(P(54), outCapY, Math.Max(P(1), Width - P(70)), outCapH);
            _output.SetBounds(P(54), outY, Math.Max(P(1), Width - P(70)), outH);
            _dividerY = _output.Bottom + Math.Max(5, P(9));

            var inputCaptionH = MeasureLineHeight(_inputCaption.Font, P(machined ? 16 : 18));
            var meterHeight = Math.Max(10, P(14));
            var captionRowH = Math.Max(inputCaptionH, meterHeight);
            var captionTop = Math.Max(P(155) - captionRowH - Math.Max(2, P(4)), _dividerY + Math.Max(5, P(8)));
            var meterLeft = Math.Max(P(54), Width - P(138));
            _meter.SetBounds(meterLeft, captionTop + (captionRowH - meterHeight) / 2, P(120), meterHeight);
            _inputCaption.SetBounds(P(54), captionTop + (captionRowH - inputCaptionH) / 2,
                Math.Max(P(1), meterLeft - P(54) - P(6)), inputCaptionH);

            var inputTop = Math.Max(P(155), captionTop + captionRowH + Math.Max(3, P(4)));
            var inputH = Math.Max(P(34), _input.PreferredHeight);
            _input.SetBounds(P(44), inputTop, Math.Max(P(1), Width - P(65)), inputH);
            var wellBottom = _input.Bottom + Math.Max(6, P(9));

            var switchLeft = Width - P(machined ? 105 : 98);
            var includeLeft = P(machined ? 31 : 24);
            var switchH = Math.Max(24, P(32));
            var includeH = Math.Max(switchH, MeasureLineHeight(_includeCaption.Font, P(24)));
            var includeTop = Math.Max(P(213), wellBottom + Math.Max(8, P(12)));
            _includeCaption.SetBounds(includeLeft, includeTop, Math.Max(P(1), switchLeft - includeLeft - P(16)), includeH);
            _includeMicrophone.SetBounds(switchLeft, includeTop + (includeH - switchH) / 2, P(74), switchH);

            var gainLabelH = MeasureLineHeight(_gainCaption.Font, P(22));
            var gainSliderH = Math.Max(22, P(28));
            var gainWellPadTop = Math.Max(6, P(8));
            var gainWellPadBot = Math.Max(5, P(7));
            var noteH = MeasureLineHeight(_note.Font, P(24));
            var applyH = Math.Max(P(30), MeasureLineHeight(_apply.Font, P(24)) + 4);
            var footerH = Math.Max(noteH, applyH);
            var minGainTop = Math.Max(P(264), includeTop + includeH + Math.Max(10, P(16)) + gainWellPadTop);
            var minBottom = minGainTop + gainLabelH + Math.Max(2, P(4)) + gainSliderH + gainWellPadBot + Math.Max(8, P(14)) + footerH + Math.Max(8, P(12));
            var extra = Math.Max(0, Height - minBottom);
            var gainLabelY = minGainTop + extra / 2;
            _gainCaption.SetBounds(P(44), gainLabelY, Math.Max(P(1), Width - P(142)), gainLabelH);
            _gainValue.SetBounds(Width - P(82), gainLabelY, P(66), gainLabelH);
            _gain.SetBounds(P(16), gainLabelY + gainLabelH + Math.Max(2, P(4)), Math.Max(P(1), Width - P(32)), gainSliderH);

            _note.TextAlign = _apply.Visible ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleCenter;
            var preferredNoteTop = P(344) + Math.Max(0, Height - P(InlineHeight));
            var noteTop = Math.Max(preferredNoteTop, _gain.Bottom + gainWellPadBot + Math.Max(8, P(14)));
            noteTop = Math.Min(noteTop, Math.Max(_gain.Bottom + gainWellPadBot + 4, Height - footerH - Math.Max(6, P(8))));
            _note.SetBounds(P(16), noteTop, Math.Max(P(1), Width - (_apply.Visible ? P(120) : P(32))), noteH);
            _apply.SetBounds(Width - P(96), Math.Max(0, noteTop - Math.Max(0, (applyH - noteH) / 2)), P(80), applyH);
            return;
        }
        _note.TextAlign = ContentAlignment.TopLeft;
        _title.Text="Your audio";_apply.Text="Apply input";_outputCaption.Visible=true;
        if (Compact)
        {
            _outputCaption.Text = "Playback";
            _title.SetBounds(20, 10, Width - 86, 30); _refresh.SetBounds(Width - 52, 10, 32, 30);
            if (Width >= 650)
            {
                var half = Width / 2;
                _outputCaption.SetBounds(20, 48, half - 30, 20); _output.SetBounds(20, 74, half - 30, 34);
                _meter.SetBounds(Width-140,51,120,14);
                _inputCaption.SetBounds(half + 10, 48, half-162, 20); _input.SetBounds(half + 10, 74, half - 30, 36);
                _note.SetBounds(20, 114, Math.Max(0, Width - 170), 22); _apply.SetBounds(Width - 142, 110, 122, 30);
            }
            else
            {
                _outputCaption.SetBounds(20, 49, 90, 24); _output.SetBounds(116, 46, Width - 136, 36);
                _inputCaption.SetBounds(20, 95, 90, 24); _input.SetBounds(116, 88, Width - 136, 36);
                _title.Width=Math.Max(1,Width-222); _meter.SetBounds(Width-184,18,120,14);
                _note.SetBounds(20, 140, Math.Max(1, Width - 172), 24); _apply.SetBounds(Width - 142, 136, 122, 30);
            }
            return;
        }
        _title.SetBounds(20, 14, Width - 86, 32); _refresh.SetBounds(Width - 58, 12, 38, 34);
        _outputCaption.SetBounds(20, 53, Width - 40, 20); _output.SetBounds(20, 74, Width - 40, 24);
        _meter.SetBounds(Width-140,105,120,14);
        _inputCaption.SetBounds(20, 102, Math.Max(1,Width-172), 20); _input.SetBounds(20, 125, Width - 40, 36);
        _note.SetBounds(20, Height - 40, Math.Max(1, Width - 158), 32); _apply.SetBounds(Width - 130, Height - 43, 110, 34);
    }
    protected override void OnPaintBackground(PaintEventArgs e)=>PaintSurface(e.Graphics);
    internal void PaintSurface(Graphics graphics)
    {
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        if(HomeInline)
        {
            WindowTheme.ClearCanvas(graphics,WindowTheme.Background);
            DashboardWidgetSurface.PaintShell(graphics, Width, Height, _density);
            var wellWidth = Math.Max(1, Width - P(24));
            var wellTop = Math.Max(P(57), _title.Bottom + Math.Max(4, P(8)));
            DashboardWidgetSurface.PaintWell(graphics, new Rectangle(P(12), wellTop, wellWidth,
                Math.Max(1, _input.Bottom + Math.Max(6, P(9)) - wellTop)), P(12), _density);
            var ruleY = _dividerY > 0 ? _dividerY : _output.Bottom + P(9);
            DashboardWidgetSurface.PaintWidgetRule(graphics, P(24), Width - P(24), ruleY);
            var gainTop = _gainCaption.Top - Math.Max(6, P(8));
            DashboardWidgetSurface.PaintWell(graphics, new Rectangle(P(12), gainTop, wellWidth,
                Math.Max(1, _gain.Bottom + Math.Max(5, P(7)) - gainTop)), P(12), _density);
            var iconSize = P(23);
            var playbackIconY = (_outputCaption.Top + _output.Bottom - iconSize) / 2;
            var micIconY = (_inputCaption.Top + _input.Bottom - iconSize) / 2;
            AppIcons.Draw(graphics, "\uE767", new Rectangle(P(19), playbackIconY, iconSize, iconSize), WindowTheme.Secondary);
            AppIcons.Draw(graphics, "\uE1D6", new Rectangle(P(19), micIconY, iconSize, iconSize), WindowTheme.Secondary);
            AppIcons.Draw(graphics,"\uE767",new Rectangle(P(20), _gainCaption.Top, P(22), _gainCaption.Height),WindowTheme.Secondary);
            return;
        }
        if (Compact && Parent is DashboardUtilityBand) { WindowTheme.PaintCanvas(graphics, this, WindowTheme.Surface); return; }
        WindowTheme.ClearCanvas(graphics, WindowTheme.Background);
        var full = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
        if (SystemInformation.HighContrast) WindowTheme.DrawPanel(graphics, full);
        else { using var shape = WindowTheme.Round(full, 16); RecordingControlSurface.PaintDeck(graphics, shape, full); }
    }
    protected override void Dispose(bool disposing) => base.Dispose(disposing);
}

