using InstantReplay.Poc.Encoding;
namespace InstantReplay.Tray;
internal sealed class RecordingQualityTile : GlassPanel
{
    private readonly ComboBox _choice;
    private readonly RoundedButton _resolution=new("1080p"){Name="RecordingResolutionValue",ScaleOnPress=false,StableDisabledAppearance=true,Borderless=true,AutoSize=false,MinimumSize=Size.Empty};
    private readonly SlidingValueLabel _resolutionValue=new(){Centered=true,TransitionDuration=MotionTokens.TextGlideMs,Cursor=Cursors.Hand,UseHighRefresh=false};
    private readonly SlidingValueLabel _detail = new() { Centered = true, TransitionDuration = MotionTokens.TextGlideMs, UseHighRefresh = false };
    private RecordingQuality? _lastQuality, _previousArtwork;
    private readonly UiMotion _artworkMotion = new();
    private readonly UiMotion _railMotion = new();
    private double _railFraction = 1;
    private double _railTarget = 1;
    private bool _railInitialized;
    private readonly double[] _presetWeights = new double[4];
    private readonly double[] _presetTargets = new double[4];
    private Rectangle _artworkBounds;
    private double _artworkProgress = 1;
    private int _artworkDirection;
    private readonly Font _valueFont=new(UiFonts.Family,25,FontStyle.Bold);
    private readonly Font _smallValueFont=new(UiFonts.Family,17.5f,FontStyle.Bold);
    private readonly Font _smallPresetFont=new(UiFonts.Family,8f);
    private readonly Font _presetFont=new(UiFonts.Family,9.5f);
    private readonly Font _cogFont=new("Segoe Fluent Icons",10.5f);
    private readonly Font _wideValueFont=new(UiFonts.Family,30,FontStyle.Bold);
    private static readonly RecordingQuality[] DirectPresets = [RecordingQuality.Compact, RecordingQuality.Balanced, RecordingQuality.Qhd];
    private readonly RoundedButton[] _presets=[new("720p"),new("1080p"),new("1440p"),new("Custom")];
    private readonly NavigationSidebar _presetBar=new(horizontal:true){Name="RecordingPresetChoices",Segmented=true};
    private CaptureOptionsDropdown? _picker;
    private bool _customPicking;
    private RecordingQuality[] _pickerOptions = [];
    private int _pickerRequest;
    internal RecordingQualityTile(ComboBox choice)
    {
        _presetBar.SegmentWeight = control => _presetWeights[Array.IndexOf(_presets, control)];
        _choice=choice;choice.Visible=false;_resolution.Font=_valueFont;Controls.AddRange([choice,_resolution,_resolutionValue,_detail,_presetBar]);
        _resolutionValue.Click+=(_,_)=>_resolution.PerformClick();
        _resolution.IconPainter = (g, _, _) =>
        {
            var iconS = UiScale.Px(16, 12);
            AppIcons.Draw(g, "\uE70D", new((_resolution.Width - iconS) / 2, (_resolution.Height - iconS) / 2, iconS, iconS), WindowTheme.Secondary);
        };
        _resolution.Click+=(_,_)=>ShowPicker(false);
        var dragPreset = false;
        var draggedPreset = false;
        var dragStartX = 0;
        for(var i=0;i<_presets.Length;i++)
        {
            var index = i; var button=_presets[i];button.Name="RecordingPreset"+new[]{"Compact","Balanced","High","Custom"}[i];button.NavigationStyle=true;button.AutoSize=false;button.MinimumSize=Size.Empty;button.ScaleOnPress=false;button.StableDisabledAppearance=true;button.Font=_presetFont;button.Cursor=Cursors.Hand;
            if (i == 3)
            {
                button.Text = "\uE713";
                button.Font = _cogFont;
            }
            button.MouseDown += (_, args) =>
            {
                if (args.Button != MouseButtons.Left || !choice.Enabled || index == DirectPresets.Length) return;
                dragPreset = true;
                draggedPreset = false;
                dragStartX = button.Left + args.X;
                button.Capture = true;
            };
            button.MouseMove += (_, args) =>
            {
                if (!dragPreset || !choice.Enabled) return;
                var barX = button.Left + args.X;
                if (Math.Abs(barX - dragStartX) > 5) draggedPreset = true;
                if (draggedPreset)
                {
                    var minX = _presets[0].Left + _presets[0].Width / 2f;
                    var last = Array.FindLastIndex(DirectPresets, preset => choice.Items.Contains(preset));
                    if (last < 0) return;
                    var maxX = _presets[last].Left + _presets[last].Width / 2f;
                    _presetBar.SetDragPillX(Math.Clamp(barX, minX, maxX));
                }
            };
            void CommitDrag()
            {
                if (!dragPreset) return;
                dragPreset = false;
                button.Capture = false;
                if (!draggedPreset) return;
                // Always snap strictly to the closest direct quality preset (720p / 1080p / 1440p) — never between 1440p and the cog!
                var centerX = _presetBar.DragPillCenterX;
                var targetIndex = 0;
                var bestDist = float.MaxValue;
                for (var k = 0; k < DirectPresets.Length; k++)
                {
                    if (!choice.Items.Contains(DirectPresets[k])) continue;
                    var dist = Math.Abs(centerX - (_presets[k].Left + _presets[k].Width / 2f));
                    if (dist < bestDist) { bestDist = dist; targetIndex = k; }
                }
                if (bestDist == float.MaxValue) return;
                _presetBar.SnapToSelected(_presets[targetIndex]);
                var preset = DirectPresets[targetIndex];
                if (_customPicking && _picker is null) { _pickerRequest++; _customPicking = false; }
                if (Equals(choice.SelectedItem, preset)) Sync();
                else choice.SelectedItem = preset;
                ClearStalePresetHover();
            }
            button.MouseUp += (_, args) => { if (args.Button == MouseButtons.Left) CommitDrag(); };
            button.MouseCaptureChanged += (_, _) => { if (dragPreset && !button.Capture) CommitDrag(); };
            button.Click += (_, _) =>
            {
                if (draggedPreset) { draggedPreset = false; return; }
                if (index == DirectPresets.Length) { ShowPicker(true); return; }
                var preset = DirectPresets[index];
                if (_customPicking && _picker is null) { _pickerRequest++; _customPicking = false; }
                if (Equals(choice.SelectedItem, preset)) Sync();
                else choice.SelectedItem = preset;
                ClearStalePresetHover();
            };
            button.MouseWheel += StepPreset;
            _presetBar.Controls.Add(button);
        }
        _presetBar.MouseWheel += StepPreset;
        _presetBar.MouseLeave += (_, _) => ClearStalePresetHover();
        choice.SelectedIndexChanged+=(_,_)=>Sync();choice.EnabledChanged+=(_,_)=>Sync();Sync();
    }

    private void ClearStalePresetHover()
    {
        foreach (var preset in _presets)
            if (preset.IsHandleCreated && !preset.Capture && !preset.ClientRectangle.Contains(preset.PointToClient(Cursor.Position)))
                preset.ClearHover();
    }
    private void StepPreset(object? sender, MouseEventArgs args)
    {
        if (args is HandledMouseEventArgs handled) handled.Handled = true;
        StepPreset(Math.Sign(args.Delta));
    }

    private void StepPreset(int direction)
    {
        if (!_choice.Enabled || direction == 0) return;
        var current = Array.FindIndex(_presets, button => button.Emphasized);
        var next = current + direction;
        while (next >= 0 && next < DirectPresets.Length && !_choice.Items.Contains(DirectPresets[next]))
            next += direction;
        if (next < 0 || next >= _presets.Length) return;
        _presets[next].PerformClick();
        if (next < _presets.Length - 1 && _picker is { Visible: true }) _picker.Close();
    }

    private async void ShowPicker(bool custom)
    {
        if(_picker is {Visible:true}){_picker.Close();return;}
        if(_picker?.ConsumeAnchorDismissal()==true)return;
        var request = ++_pickerRequest;
        _picker?.Dispose(); _picker = null;
        _customPicking=custom;Sync();
        if (custom)
        {
            while (!IsDisposed && request == _pickerRequest && _presetBar.Moving) await Task.Delay(12);
            if (IsDisposed || !Visible || request != _pickerRequest) return;
            _presetBar.Update();
        }
        _pickerOptions = PickerOptions(custom);
        if (_pickerOptions.Length == 0) { _customPicking = false; Sync(); return; }
        var content = new RecordingQualityPicker(_pickerOptions, _choice.SelectedItem as RecordingQuality?, quality =>
        {
            if (_choice.Items.Contains(quality)) _choice.SelectedItem = quality;
            _picker?.Close();
        });
        _picker = new CaptureOptionsDropdown(content);
        if (custom) { _picker.WheelTarget = _presetBar; _picker.WheelStep = StepPreset; }
        _picker.Closed+=(_,_)=>{_customPicking=false;if(!IsDisposed&&!Disposing){Sync();ClearStalePresetHover();}};_picker.ShowAt(custom?_presets[3]:_resolution);
    }
    internal void InvalidateSelectionGlow()
    {
        if (!_choice.Enabled) return;
        foreach (var preset in _presets)
            if (preset.Emphasized || _presetBar.Moving) preset.Invalidate();
    }

    private RecordingQuality[] PickerOptions(bool custom) =>
        (custom ? Enum.GetValues<RecordingQuality>() : DirectPresets).Where(preset => _choice.Items.Contains(preset)).ToArray();

    private void Sync()
    {
        if (_choice.SelectedIndex < 0) return;
        if (_picker is { Visible: true } && !_pickerOptions.SequenceEqual(PickerOptions(_customPicking)))
            _picker.Close();
        if(_choice.SelectedItem is RecordingQuality quality)
        {var height=quality.Profile().Height;
        var direction = _lastQuality is { } previousQuality && (int)quality < (int)previousQuality ? -1 : 1;
        if (_lastQuality != quality)
        {
            _previousArtwork = _artworkProgress < .5 ? _previousArtwork : _lastQuality;
            _lastQuality = quality;
            _artworkDirection = direction;
            if (_previousArtwork is not null && Visible && IsHandleCreated)
                _artworkMotion.Start(MotionTokens.TextGlideMs, progress => { _artworkProgress = progress; Invalidate(_artworkBounds); },
                    easing: MotionTokens.TextGlideEase, interactive: true);
            else _artworkProgress = 1;
        }
        _detail.SlideDirection = direction;
        _detail.StaggerDelayMs = 20;
        if(_resolutionValue.Text!=$"{height}p")
        {
            _resolutionValue.SlideDirection=int.TryParse(_resolutionValue.Text.TrimEnd('p'),out var previous)&&height<previous?-1:1;
            _resolutionValue.Text=$"{height}p";
        }
        _resolution.Text=_resolutionValue.Text;_resolution.AccessibleName="Recording resolution, "+_resolution.Text;var name=quality.Label().Split('·')[0].Trim();_detail.Text=$"{name} · {quality.Profile().Bitrate/1_000_000} Mb/s";}
        _resolution.Enabled=_choice.Enabled;
        var optionsChanged = false;
        for (var i = 0; i < _presets.Length; i++)
        {
            var button = _presets[i];
            var custom = i == DirectPresets.Length;
            var available = custom || _choice.Items.Contains(DirectPresets[i]);
            var weight = available ? 1d : 0d;
            optionsChanged |= _presetTargets[i] != weight;
            _presetTargets[i] = weight;
            button.Enabled = _choice.Enabled && available;
            button.Emphasized = _customPicking ? custom : _choice.SelectedItem is RecordingQuality selectedQuality &&
                (custom ? !DirectPresets.Contains(selectedQuality) : DirectPresets[i] == selectedQuality);
        }
        var selected=_presets.FirstOrDefault(button=>button.Emphasized);if(selected is not null)_presetBar.Select(selected);
        var target = _presetTargets.Average();
        if (!_railInitialized || !Visible || !IsHandleCreated)
        {
            _railInitialized = true;
            _railMotion.Stop();
            _railFraction = _railTarget = target;
            SettlePresetWeights();
            PerformLayout();
        }
        else if (optionsChanged || Math.Abs(target - _railTarget) > .001)
        {
            var start = _railFraction;
            var startWeights = (double[])_presetWeights.Clone();
            _railTarget = target;
            _railMotion.Start(340, progress =>
            {
                _railFraction = start + (target - start) * progress;
                for (var i = 0; i < _presetWeights.Length; i++)
                    _presetWeights[i] = startWeights[i] + (_presetTargets[i] - startWeights[i]) * progress;
                // The rail's native bounds otherwise ask its parent to remeasure
                // the entire tile (including text and artwork) on every tick.
                SuspendLayout();
                try { LayoutPresetRail(_presetBar.Top, _presetBar.Height); }
                finally { ResumeLayout(performLayout: false); }
            }, SettlePresetWeights, easing: MotionTokens.InspectorEase, interactive: true);
        }
        Invalidate();
        ClearStalePresetHover();
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);if(_choice is null)return;
        var small = Parent?.Parent is RecordingToolbar { Compact: true } || Height < UiScale.Px(124, 92);
        var valueHeight = small ? UiScale.Px(34, 24) : UiScale.Px(52, 34);
        var detailHeight = small ? UiScale.Px(16, 13) : UiScale.Px(24, 16);
        var railHeight = small ? UiScale.Px(28, 22) : UiScale.Px(36, 25);
        var railGap = small ? UiScale.Px(6, 4) : UiScale.Px(14, 7);
        var contentHeight = valueHeight + detailHeight + railGap + railHeight;
        var top = Math.Max(1, (Height - contentHeight) / 2);
        _choice.SetBounds(0,0,1,1);
        var wide = !small && UiScale.LogicalViewport.Width >= 2350 && Width >= UiScale.Px(260, 210);
        _resolutionValue.Font = small
            ? UiScale.Font(17.5f, FontStyle.Bold, minPt: 13f)
            : wide ? UiScale.Font(28f, FontStyle.Bold) : UiScale.Font(25f, FontStyle.Bold, minPt: 16.5f);
        _detail.Font = UiScale.Font(small ? 8.5f : 10f, minPt: 7f);
        var desiredWidth = TextRenderer.MeasureText("2160p", _resolutionValue.Font, Size.Empty, TextFormatFlags.NoPadding).Width + UiScale.Px(8, 5);
        var margin = UiScale.Px(8, 5);
        var usableWidth = Math.Max(1, Width - margin * 2);
        var chevronWidth = UiScale.Px(24, 24);
        var artSize = usableWidth >= UiScale.Px(132, 96)
            ? Math.Min(valueHeight, Math.Min(small ? UiScale.Px(42, 30) : UiScale.Px(50, 34), Math.Max(UiScale.Px(32, 24), usableWidth - desiredWidth - UiScale.Px(28, 22))))
            : 0;
        var artGap = artSize > 0 ? UiScale.Px(6, 4) : 0;
        var valueWidth = Math.Min(desiredWidth, Math.Max(1, usableWidth - chevronWidth - artGap - artSize));
        var groupWidth = valueWidth + chevronWidth + artGap + artSize;
        var left = margin + Math.Max(0, (usableWidth - groupWidth) / 2);
        _resolutionValue.SetBounds(left, top, valueWidth, valueHeight);
        _resolution.SetBounds(_resolutionValue.Right, top, chevronWidth, valueHeight);
        // Keep _detail strictly below _artworkBounds so it never overlaps or crops the bottom of the mascot.
        _detail.SetBounds(margin, top + valueHeight + UiScale.Px(2, 1), usableWidth, detailHeight);
        _artworkBounds = artSize == 0 ? Rectangle.Empty :
            new Rectangle(Math.Min(Width - margin - artSize, _resolution.Right + artGap),
                top + (valueHeight - artSize) / 2, artSize, artSize);
        LayoutPresetRail(top + valueHeight + detailHeight + railGap, railHeight);
        string[] names = ["720p", "1080p", "1440p", "Custom"];
        var presetFont = UiScale.Font(small ? 8f : 9.5f, minPt: 7f);
        var cogFont = UiScale.Font(10.5f, minPt: 7.5f, familyOverride: "Segoe Fluent Icons");
        for (var i = 0; i < 4; i++)
        {
            var button = _presets[i];
            if (i < 3) { button.Font = presetFont; button.Text = names[i]; }
            else { button.Font = cogFont; button.Text = "\uE713"; }
            button.AccessibleName = names[i] + " recording quality";
        }
    }
    private void SettlePresetWeights()
    {
        _presetTargets.CopyTo(_presetWeights, 0);
        _presetBar.PerformLayout();
    }

    private void LayoutPresetRail(int top, int height)
    {
        var fullWidth = Math.Min(Math.Max(1, Width - UiScale.Px(12, 8)), UiScale.Px(288, 198));
        var width = Math.Max(1, (int)Math.Round(fullWidth * _railFraction));
        var oldBounds = _presetBar.Bounds;
        _presetBar.SetBounds((Width - width) / 2, top, width, height);
        if (oldBounds.Size == _presetBar.Size) _presetBar.PerformLayout();
    }

    internal void PaintSurface(Graphics g)
    {
        WindowTheme.PaintCanvas(g, this, WindowTheme.Surface, Parent?.Parent);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        PaintSurface(e.Graphics);
        if (_artworkBounds.IsEmpty || _lastQuality is not { } quality) return;
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var state = e.Graphics.Save();
        // Clip strictly to the artwork bounds so outgoing and incoming icons never leave slivers above or below.
        e.Graphics.SetClip(_artworkBounds, System.Drawing.Drawing2D.CombineMode.Intersect);
        var travel = _artworkBounds.Height + UiScale.Px(6, 4);
        void Draw(RecordingQuality image, double offset)
        {
            var bounds = _artworkBounds;
            bounds.Offset(0, (int)Math.Round(offset * travel));
            AppBrand.DrawQualityBread(e.Graphics, bounds, image);
        }
        if (_artworkProgress < 0.995 && _previousArtwork is { } previous)
            Draw(previous, -_artworkDirection * _artworkProgress);
        Draw(quality, _artworkDirection * (1 - _artworkProgress));
        e.Graphics.Restore(state);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible && _customPicking && _picker is null)
        {
            _pickerRequest++;
            _customPicking = false;
            Sync();
        }
    }
    protected override void Dispose(bool disposing){base.Dispose(disposing);if(disposing){_artworkMotion.Dispose();_railMotion.Dispose();_smallValueFont.Dispose();_smallPresetFont.Dispose();_valueFont.Dispose();_wideValueFont.Dispose();_presetFont.Dispose();_cogFont.Dispose();_picker?.Dispose();foreach(var preset in _presets) if(!preset.IsDisposed) preset.Dispose();}}
}
