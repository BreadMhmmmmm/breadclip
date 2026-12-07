using InstantReplay.Poc;
using InstantReplay.Poc.Platform;
using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed record RecordingScreenChoice(string Label, Display[] Screens)
{
    public override string ToString() => Label;
}

internal sealed partial class RecorderWindow
{
    private const string ChooseScreens = "Custom screens…", CustomDuration = "Custom…";
    private bool _syncDuration;
    private bool _syncScreens;
    private bool _updatingDisplayEstimate;
    internal static Display[] ScreenTargets(object? item) => item switch
    {
        Display display => [display], RecordingScreenChoice choice => choice.Screens, _ => []
    };
    internal static void ReloadScreenChoices(ComboBox selector, IReadOnlyList<Display> displays, IReadOnlyList<Display> selectedScreens)
    {
        if(selector.Items.OfType<Display>().SequenceEqual(displays)&&selector.Items.Count>=displays.Count+2&&
            ScreenTargets(selector.SelectedItem).Select(display=>display.Name).SequenceEqual(selectedScreens.Select(display=>display.Name)))return;
        using var selectionUpdate=(selector as ModernComboBox)?.DeferSelectionAnimation();
        selector.Items.Clear();
        foreach (var display in displays) selector.Items.Add(display);
        var selected = selectedScreens.Select(current => displays.FirstOrDefault(display => string.Equals(display.Name, current.Name, StringComparison.OrdinalIgnoreCase)))
            .OfType<Display>().DistinctBy(display => display.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        object? currentChoice = selected.FirstOrDefault() ?? displays.FirstOrDefault();
        if (selected.Length > 1)
        {
            var current = new RecordingScreenChoice($"{selected.Length} screens · selected", selected);
            selector.Items.Add(current); currentChoice = current;
        }
        if (displays.Count > 0) selector.Items.Add(new RecordingScreenChoice("All screens", displays.ToArray()));
        selector.Items.Add(ChooseScreens); selector.SelectedItem = currentChoice;
        if (selector.Parent is RecordingDisplayTile tile) tile.Sync();
    }
    internal static void UpdateQualityChoices(ComboBox quality, IReadOnlyList<Display> displays, RecordingQuality? preferred = null)
    {
        var requested = preferred ?? quality.SelectedItem as RecordingQuality? ?? RecordingQuality.Balanced;
        var choices = RecordingQualities.ForDisplays(displays);

        if (!quality.Items.OfType<RecordingQuality>().SequenceEqual(choices))
        {
            quality.BeginUpdate();
            try
            {
                quality.Items.Clear();
                foreach (var choice in choices) quality.Items.Add(choice);
            }
            finally { quality.EndUpdate(); }
        }
        quality.SelectedItem = choices.LastOrDefault(preset => preset <= requested, choices[0]);
    }

    private async Task RecordingScreenChangedAsync(ComboBox selector)
    {
        if (_syncScreens) return;
        if (selector.SelectedItem is string text && text == ChooseScreens) await ChooseRecordingScreensAsync();
        else
        {
            var quick = ReferenceEquals(selector, _quickTarget);
            var quality = quick ? _quickQuality : _quality;
            var fps = quick ? _quickFps : _fps;
            _updatingDisplayEstimate = quick;
            try
            {
                UpdateQualityChoices(quality, ScreenTargets(selector.SelectedItem), quality.SelectedItem as RecordingQuality? ?? _context.Quality);
                UpdateFpsChoices(quality, fps);
                if (!quick)
                {
                    _qualityTiles?.RefreshFromSource();
                    _fpsTiles?.RefreshFromSource();
                    UpdateLiveProfileSummary();
                }
            }
            finally { _updatingDisplayEstimate = false; }
            if (quick) UpdateSaveEstimate();
            UpdateQuickApply();
            _apply.Enabled = _canConfigure && ScreenTargets(_display.SelectedItem).Length > 0;
        }
    }
    private void ReloadDuration()
    {
        var expected=ReplayDuration.Label(_context.ReplaySeconds);
        if(_duration.SelectedItem is string current && (current==expected||current=="Custom · "+expected))return;
        _syncDuration=true;
        try
        {
            _duration.Items.Clear(); foreach(var duration in Durations) _duration.Items.Add(duration.Name);
            var index=Array.FindIndex(Durations,item=>item.Seconds==_context.ReplaySeconds);
            if(index<0) { index=_duration.Items.Count; _duration.Items.Add($"Custom · {ReplayDuration.Label(_context.ReplaySeconds)}"); }
            _duration.Items.Add(CustomDuration); _duration.SelectedIndex=index;
        }
        finally { _syncDuration=false; }
    }
    private int _durationSelectionVersion;
    private async void DurationChanged()
    {
        if(_syncDuration || _duration.SelectedIndex<0)return;
        var version = ++_durationSelectionVersion;
        if (_duration.SelectedItem is string text && text == CustomDuration)
        {
            // Finish painting the ring and text before native popup layout.
            var panel = CreateDurationPanel();
            _ = panel.Handle;
            if (_duration.Parent is RecordingDurationDial dial && !await dial.PresentSettledValueAsync(IsCurrent))
            {
                panel.Dispose();
                return;
            }
            if (IsCurrent()) ShowDurationDropdown(panel);
            else panel.Dispose();
            bool IsCurrent() => !IsDisposed && version == _durationSelectionVersion && Equals(_duration.SelectedItem, CustomDuration);
            return;
        }
        try
        {
            var seconds=_context.ReplaySeconds;
            if(_duration.SelectedIndex<Durations.Length) seconds=Durations[_duration.SelectedIndex].Seconds;
            if(seconds!=_context.ReplaySeconds)_context.SetReplaySeconds(seconds, deferSave: _duration.Parent is RecordingDurationDial);
        }
        catch(Exception error) { ReportError("duration_change_failed",error); }
        finally
        {
            if(_captureDropdown is {Visible:true,AnchorControl:RecordingDurationDial})_captureDropdown.Close();
            ReloadDuration(); UpdateSaveEstimate();
        }
    }
    private CaptureOptionsDropdown? _captureDropdown;
    internal Task ChooseRecordingScreensAsync()
    {
        try
        {
            var anchor = _quickTarget.Parent is RecordingDisplayTile tile && tile.Visible ? (Control)tile : _quickTarget.Visible ? _quickTarget : _display;
            if(ToggleCaptureDropdown(anchor))return Task.CompletedTask;
            var panel=new DisplaySelectionPanel(_context);
            var popup=OpenCaptureDropdown(anchor,panel);
            panel.Cancelled+=()=>popup.Close();
            panel.Applied+=async()=>
            {
                var selected=panel.SelectedDisplays;popup.Close();
                try{await _context.SelectDisplaysAsync(selected);}
                catch(Exception error){ReportError("display_selection_failed",error);}
                finally{ReloadSettings();}
            };
        }
        catch(Exception error){ReportError("display_selection_failed",error);}
        return Task.CompletedTask;
    }
    private bool ToggleCaptureDropdown(Control anchor)
    {
        if(_captureDropdown is not{} popup||popup.AnchorControl!=anchor)return false;
        if(popup.Visible){popup.Close();return true;}
        return popup.ConsumeAnchorDismissal();
    }
    private CaptureOptionsDropdown OpenCaptureDropdown(Control anchor,UserControl panel)
    {
        _captureDropdown?.Close();_captureDropdown?.Dispose();
        var popup=_captureDropdown=new CaptureOptionsDropdown(panel);
        // Retain ownership after dismissal. Native ToolStrip dismissal still
        // accesses the popup after Closed; dispose on replacement/window teardown.
        popup.ShowAt(anchor);return popup;
    }
    private void ShowShortcutDropdown()
    {
        if(ToggleCaptureDropdown(_shortcutButton))return;
        var panel=new ShortcutSelectionPanel(_context);var popup=OpenCaptureDropdown(_shortcutButton,panel);
        panel.Cancelled+=()=>popup.Close();panel.Applied+=()=>{_shortcutButton.Text=_context.Shortcut.Name;popup.Close();};
    }
    private ReplayDurationPanel CreateDurationPanel() => new(_context, estimateReplay: seconds =>
    {
        var result = ReplayEstimate(seconds);
        return (result.Bytes, result.Screens);
    }) { Width = 420 };

    private void ShowDurationDropdown() => ShowDurationDropdown(CreateDurationPanel());

    private void ShowDurationDropdown(ReplayDurationPanel panel)
    {
        var anchor=_duration.Parent is RecordingDurationDial dial?dial:(Control)_duration;
        if (ToggleCaptureDropdown(anchor)) { panel.Dispose(); return; }
        var popup=OpenCaptureDropdown(anchor,panel);
        if(anchor is RecordingDurationDial durationSlider)
        {
            popup.WheelStep=durationSlider.Step;
            popup.Closed+=(_,_)=>{ReloadDuration();durationSlider.ReleaseCustom();};
        }
        panel.Cancelled+=()=>popup.Close();
        panel.Applied+=()=>
        {
            var seconds=panel.Seconds;
            try{_context.SetReplaySeconds(seconds);}
            catch(Exception error){ReportError("duration_change_failed",error);}
            finally{popup.Close();ReloadDuration();UpdateSaveEstimate();}
        };
    }
    private static string DisplayLabel(Display display) => string.IsNullOrWhiteSpace(display.FriendlyName) ? $"Monitor · {display.Width} × {display.Height}" : display.FriendlyName;
}
