using InstantReplay.Poc;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;

namespace InstantReplay.Tray;

internal sealed partial class RecorderWindow
{
    private PreferenceViewport? _settingsView;
    private SettingRow? _qualityRow, _frameRateRow;
    private ComboSegments? _frameRates;
    private SettingRow? _discordRow;
    private bool? _discordWaiting;
    private readonly RoundedButton _connectDiscord = new("Connect") { Name = "ConnectDiscord", RaisedSurface = true, AccessibleName = "Connect Discord audio" };
    private readonly RoundedButton _discard = new("Discard") { Name = "DiscardSettings", AutoSize = false, MinimumSize = Size.Empty, AccessibleName = "Discard recording setting changes" };

    private void BuildSettings(Control parent)
    {
        var view = _settingsView = new PreferenceViewport(useScrollFrame: false) { Name = "Settings", Dock = DockStyle.Fill };
        view.SetSections([new SettingsBoard(
            [BuildCaptureSettings(), BuildGamingModeSettings(), BuildAudioSettings(), BuildStorageSettings(), BuildShortcutSettings(), BuildStartupSettings(), BuildUpdates()],
            two: [[0, 1, 3, 5], [2, 4, 6]], three: [[0, 1], [2, 3, 4], [5, 6]])]);

        var bar = _settingsApplyBar = new GlassPanel { Name = "SettingsApplyBar", Dock = DockStyle.Bottom, Height = 76, Padding = new(0, 12, 8, 4), Visible = false };
        var note = _settingsApplyNote = new GlassLabel { Name = "SettingsApplyNote", Dock = DockStyle.Fill, ForeColor = WindowTheme.Secondary, TextAlign = ContentAlignment.MiddleLeft };
        _apply.Text = "Apply changes"; _apply.AccessibleName = "Apply recording settings"; _apply.Dock = DockStyle.Right; _apply.AutoSize = false; _apply.MinimumSize = Size.Empty;
        (_apply as RoundedButton)?.WithIcon("\ue73e");
        _discard.Dock = DockStyle.Right; _discard.Click += (_, _) => DiscardSettings();
        bar.Controls.Add(note); bar.Controls.Add(_discard); bar.Controls.Add(_apply);
        if (parent is ScrollableControl scroller) { scroller.AutoScroll = false; scroller.AutoScrollMinSize = Size.Empty; }
        parent.Controls.Add(view); parent.Controls.Add(bar);
        // The segmented buttons show this list; it stays the owner of the value.
        _fps.Visible = false; parent.Controls.Add(_fps);

        ((ModernComboBox)_duration).PickerRequested = ShowDurationDropdown;
        ((ModernComboBox)_display).PickerRequested = async () => await ChooseRecordingScreensAsync();
        ((ModernComboBox)_quickTarget).PickerRequested = async () => await ChooseRecordingScreensAsync();
        _display.Format += (_, args) => { if (args.ListItem is Display display) args.Value = display.Label; };
        _display.SelectedIndexChanged += async (_, _) => { await RecordingScreenChangedAsync(_display); UpdateSettingsPending(); };
        _rescan.Click += (_, _) => ReloadSettings();
        _microphone.CheckedChanged += (_, _) => UpdateSettingsPending();
        foreach (var volume in new[] { _gameVolume, _micVolume, _discordVolume }) volume.ValueChanged += (_, _) => UpdateSettingsPending();
        _apply.Click += async (_, _) => await ApplyPageSettingsAsync();
    }

    private async Task ApplyPageSettingsAsync()
    {
        var targets = ScreenTargets(_display.SelectedItem);
        if (targets.FirstOrDefault() is not { } display) return;
        await _context.ApplySettingsAsync(display, (int)_fps.SelectedItem!, _microphone.Checked, SelectedAudioMix,
            _quality.SelectedItem as RecordingQuality?, targets, null, ConfirmCaptureChange);
        UpdateSettingsPending();
    }

    private AudioMixSettings SelectedAudioMix => new((double)_gameVolume.Value / 100.0, (double)_micVolume.Value / 100.0, (double)_discordVolume.Value / 100.0);

    private void DiscardSettings()
    {
        _loadedQuality = null; _loadedFrameRate = null; ReloadSettings();
        _settingsView?.Focus();
    }

    // Compares with what the page shows for the active settings, so a preset this
    // display cannot use does not look like an edit.
    internal (bool Capture, bool Levels) PendingSettings()
    {
        var available = _display.Items.OfType<Display>().ToArray();
        var active = _context.SelectedDisplays.Select(display => display.Name).Where(name => available.Any(display => display.Name.Equals(name, StringComparison.OrdinalIgnoreCase))).ToArray();
        if (active.Length == 0) active = available.Take(1).Select(display => display.Name).ToArray();
        var targets = ScreenTargets(_display.SelectedItem);
        if (targets.Length == 0 || _quality.SelectedItem is not RecordingQuality quality || _fps.SelectedItem is not int fps) return default;
        var displays = available.Where(display => active.Contains(display.Name, StringComparer.OrdinalIgnoreCase)).ToArray();
        var qualities = RecordingQualities.ForDisplays(displays); var activeQuality = qualities.LastOrDefault(preset => preset <= _context.Quality, qualities[0]);
        var rates = FrameRateChoices(activeQuality, displays); var activeRate = rates.LastOrDefault(rate => rate <= _context.FrameRate, rates[0]);
        var capture = !targets.Select(display => display.Name).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(active)
            || quality != activeQuality || fps != activeRate || _microphone.Checked != _context.CaptureMicrophone;
        static bool Differs(decimal shown, double stored) => Math.Abs((double)shown - stored * 100) >= .5;
        return (capture, Differs(_gameVolume.Value, _context.AudioMix.Gameplay) || Differs(_micVolume.Value, _context.AudioMix.Microphone) || Differs(_discordVolume.Value, _context.AudioMix.Discord));
    }

    private bool? _settingsPendingShown;
    private void UpdateSettingsPending()
    {
        if (_settingsApplyBar is not { } bar || _settingsApplyNote is not { } note || IsDisposed) return;
        var (capture, levels) = PendingSettings();
        if (capture || levels)
        {
            note.Text = capture ? "Applying clears replay history you haven't saved. Saved clips are kept." : "New levels apply to the next clip you save.";
            _discard.Enabled = _canConfigure;
        }
        // Visible reads false while the page is hidden, so it cannot tell whether this is a change.
        if (_settingsPendingShown == (capture || levels) && bar.IsHandleCreated) return;
        bar.Visible = capture || levels; _settingsPendingShown = capture || levels;
    }

    internal void UpdateLiveProfileSummary()
    {
        if (IsDisposed) return;
        if (_quality.SelectedItem is RecordingQuality quality)
        {
            var profile = quality.Profile();
            if (_qualityRow is not null) _qualityRow.Description = $"{profile.Height}p at {profile.Bitrate / 1_000_000} Mb/s.";
            if (_frameRateRow is not null && _fps.Items.OfType<int>().DefaultIfEmpty(0).Max() is > 0 and var fastest)
                _frameRateRow.Description = $"Up to {fastest} FPS with this quality and display.";
        }
        _frameRates?.Refresh();
        UpdateSettingsPending();
    }

    internal static ModernCheckBox SettingToggle(string name, bool value) => new() { Name = name, ToggleStyle = true, AutoSize = false, Checked = value };

    private FormSection BuildCaptureSettings()
    {
        var section = new FormSection("Capture", "\ue714");
        var display = new GlassLayout { Name = "SettingsDisplayRow", ColumnCount = 2, RowCount = 1, AccessibleName = "Primary display" };
        display.ColumnStyles.Add(new(SizeType.Percent, 100)); display.ColumnStyles.Add(new(SizeType.AutoSize)); display.RowStyles.Add(new(SizeType.AutoSize));
        _display.Dock = DockStyle.None; _display.Anchor = AnchorStyles.Left | AnchorStyles.Right; _display.Margin = Padding.Empty;
        (_rescan as RoundedButton)?.WithIcon("\ue72c", only: true);
        _rescan.Margin = new(6, 0, 0, 0); _rescan.Anchor = AnchorStyles.None;
        display.Controls.Add(_display, 0, 0); display.Controls.Add(_rescan, 1, 0);
        section.Row(new("Primary display", "", display, 300));
        var screens = new RoundedButton("Choose screens…") { Name = "SelectRecordingScreens", RaisedSurface = true };
        screens.Click += async (_, _) => await ChooseRecordingScreensAsync();
        section.Row(new("Multiple screens", "Record more than one display.", screens));
        section.Row(_qualityRow = new("Quality", "", _quality, 170));
        ((ModernComboBox)_quality).CompactText = item => item is RecordingQuality quality ? quality.Label().Split('·')[0].Trim() : "";
        _frameRates = new("FrameRates", "Frame rate", _fps, item => $"{item}");
        section.Row(_frameRateRow = new("Frame rate", "", _frameRates.Bar, 330, below: true));
        UpdateLiveProfileSummary();
        return section;
    }

    private FormSection BuildAudioSettings()
    {
        var section = new FormSection("Audio", "\ue767");
        section.Row(new("Include microphone in clips", "", _microphone));
        section.Row(new("Game and apps", "", AudioLevel(_gameVolume), 270));
        section.Row(new("My microphone", "", AudioLevel(_micVolume), 270));
        var level = AudioLevel(_discordVolume); level.Dock = DockStyle.Top; level.Margin = Padding.Empty; level.AutoSize = true;
        _connectDiscord.Anchor = AnchorStyles.Right; _connectDiscord.Margin = Padding.Empty;
        _connectDiscord.Click += async (_, _) => await ConnectDiscordAsync();
        var host = new GlassLayout { Name = "DiscordLevel", ColumnCount = 1, RowCount = 2 };
        host.ColumnStyles.Add(new(SizeType.Percent, 100)); host.RowStyles.Add(new(SizeType.AutoSize)); host.RowStyles.Add(new(SizeType.AutoSize));
        host.Controls.Add(level, 0, 0); host.Controls.Add(_connectDiscord, 0, 1);
        section.Row(_discordRow = new("Discord", "", host, 270));
        UpdateDiscordRow();
        const string summary = "Keep your microphone apart from game sound.";
        var guide = new RoundedButton("Show steps") { Name = "SeparateAudioSteps", RaisedSurface = true, AccessibleName = "Show SteelSeries Sonar steps" };
        var sonar = new SettingRow("Using SteelSeries Sonar?", summary, guide);
        guide.Click += (_, _) =>
        {
            var open = sonar.Description == summary;
            sonar.Description = open ? "1. Set your game's output to Sonar Gaming.\n2. Choose Sonar Microphone as the Bread Clip input.\n3. Turn off mic monitoring in Sonar, or send it to a device that isn't being captured.\nGame Only records just the selected game instead of everything you hear." : summary;
            guide.Text = open ? "Hide steps" : "Show steps"; guide.AccessibleName = guide.Text.Replace("steps", "SteelSeries Sonar steps");
        };
        section.Row(sonar);
        return section;
    }

    private bool _discordMissing;
    private async Task ConnectDiscordAsync()
    {
        // Without Discord, applying would find nothing new and say nothing.
        try { _discordMissing = ProcessLoopback.FindDiscord() is null; }
        catch (Exception error) when (error is not OutOfMemoryException) { _discordMissing = false; } // Applying reports the lookup error.
        UpdateDiscordRow();
        if (!_discordMissing) await ApplyPageSettingsAsync();
    }
    // Discord is found when recording starts, so connecting later restarts capture.
    private void UpdateDiscordRow()
    {
        if (_discordRow is not { } row) return;
        var waiting = _context.IsRecording && !_context.DiscordConnected;
        row.Description = _context.DiscordConnected ? "Recorded separately. Adjust individual voices in Discord."
            : waiting ? _discordMissing ? "Discord isn't running. Open it, then press Connect again." : "Not connected. Open Discord, then connect." : "Connects when recording starts, if Discord is open.";
        _connectDiscord.Enabled = _canConfigure;
        if (_discordWaiting == waiting) return;
        _discordWaiting = waiting;
        foreach (Control child in row.Input!.Controls) child.Visible = child == _connectDiscord == waiting;
        row.Remeasure();
    }

    internal static Control AudioLevel(NumericUpDown number, string unit = "%")
    {
        var slider = new ModernSlider { Minimum = (int)number.Minimum, Maximum = (int)number.Maximum, Value = (int)number.Value, AccessibleName = number.AccessibleName, MinimumSize = new(60, 0), Anchor = AnchorStyles.Left | AnchorStyles.Right, Enabled = number.Enabled };
        var syncing = false;
        slider.ValueChanged += (_, _) => { if (!syncing) number.Value = slider.Value; };
        number.EnabledChanged += (_, _) => slider.Enabled = number.Enabled;
        number.ValueChanged += (_, _) => { syncing = true; try { slider.Value = (int)number.Value; } finally { syncing = false; } };
        // The slider absorbs narrow columns so the value is never cut off.
        var row = new GlassLayout { Name = "AudioLevelRow", ColumnCount = 3, RowCount = 1 };
        row.ColumnStyles.Add(new(SizeType.Percent, 100)); row.ColumnStyles.Add(new(SizeType.AutoSize)); row.ColumnStyles.Add(new(SizeType.AutoSize)); row.RowStyles.Add(new(SizeType.AutoSize));
        number.Anchor = AnchorStyles.None; number.Width = 84;
        row.Controls.Add(slider, 0, 0); row.Controls.Add(number, 1, 0);
        row.Controls.Add(new GlassLabel { Text = unit, AutoSize = true, Anchor = AnchorStyles.None, Margin = new(4, 0, 0, 0) }, 2, 0);
        return row;
    }

    private FormSection BuildStorageSettings()
    {
        var section = new FormSection("Storage", "\ue8b7");
        // The field shows one line; the tip shows the whole path.
        var tip = new ToolTip(); Disposed += (_, _) => tip.Dispose();
        _clipsFolderPath.TextChanged += (_, _) => tip.SetToolTip(_clipsFolderPath, _clipsFolderPath.Text);
        _clipsFolderPath.Text = _context.ClipsDirectory; _clipsFolderPath.Multiline = false;
        var open = new RoundedButton("Open") { Name = "OpenClipsFolder", RaisedSurface = true, AccessibleName = "Open clips folder" }.WithIcon("\ue8b7");
        open.Click += (_, _) => _context.OpenClipsFolder();
        _changeClipsFolder.Name = "ChangeClipsFolder"; _changeClipsFolder.Text = "Change…"; _changeClipsFolder.RaisedSurface = true; _changeClipsFolder.WithIcon("\ue70f");
        _changeClipsFolder.Click += async (_, _) => await ChangeClipsFolderAsync();
        _changeClipsFolder.AccessibleName = "Change clips folder";
        section.Row(new("Clips folder", "New clips go here. Existing clips stay where they are.", InputWithActions("ClipsFolderRow", _clipsFolderPath, _changeClipsFolder, open), -1, below: true));
        return section;
    }

    private static GlassLayout InputWithActions(string name, TextBox box, params Button[] actions)
    {
        var row = new GlassLayout { Name = name, ColumnCount = actions.Length + 1, RowCount = 1 };
        row.ColumnStyles.Add(new(SizeType.Percent, 100)); row.RowStyles.Add(new(SizeType.AutoSize));
        row.Controls.Add(new FramedTextBox(box) { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = Padding.Empty, AutoSize = true }, 0, 0);
        for (var i = 0; i < actions.Length; i++)
        {
            row.ColumnStyles.Add(new(SizeType.AutoSize)); actions[i].Anchor = AnchorStyles.None; actions[i].Margin = new(8, 0, 0, 0);
            row.Controls.Add(actions[i], i + 1, 0);
        }
        return row;
    }

    private FormSection BuildShortcutSettings()
    {
        var section = new FormSection("Shortcuts", "\ue765");
        var change = new RoundedButton(_context.Shortcut.Name) { Name = "ChangeSaveShortcut", RaisedSurface = true, AccessibleName = "Change save shortcut" }.WithIcon("\ue70f");
        _shortcutNote.TextChanged += (_, _) => change.Text = _context.Shortcut.Name;
        change.Click += (_, _) => { using var dialog = new ShortcutDialog(_context); dialog.ShowDialog(this); };
        section.Row(new("Save replay", "Saves your chosen length. Ctrl+Alt+F2 to F6 save 1 to 5 minutes.", change));
        BuildHighlightSettings(section);
        return section;
    }

    private FormSection BuildStartupSettings()
    {
        var section = new FormSection("Startup", "\ue7f4");
        const string quiet = "Opens quietly in the system tray.";
        var windows = SettingToggle("StartWithWindows", false); var syncing = false;
        var windowsRow = new SettingRow("Start Bread Clip when I sign in", quiet, windows);
        try { windows.Checked = WindowsStartup.IsEnabled(_context.AppDirectory); }
        catch (Exception error)
        {
            windows.Enabled = false; _context.ReportUiError("windows_startup_check_failed", error);
            windowsRow.Description = "Windows startup could not be checked. Restart Bread Clip to try again.";
        }
        windows.CheckedChanged += (_, _) =>
        {
            if (syncing) return;
            try { WindowsStartup.SetEnabled(windows.Checked, _context.AppDirectory); windowsRow.Description = quiet; }
            catch (Exception error)
            {
                syncing = true; try { windows.Checked = !windows.Checked; } finally { syncing = false; }
                _context.ReportUiError("windows_startup_change_failed", error);
                windowsRow.Description = "Could not change Windows startup: " + error.Message;
            }
        };
        section.Row(windowsRow);
        var record = SettingToggle("RecordOnLaunch", _context.RecordOnLaunch); var updating = false;
        record.CheckedChanged += (_, _) =>
        {
            if (updating) return;
            try { _context.SetRecordOnLaunch(record.Checked); }
            catch (Exception error)
            {
                updating = true; try { record.Checked = _context.RecordOnLaunch; } finally { updating = false; }
                MessageBox.Show(this, error.Message, "Could not save startup preference", MessageBoxButtons.OK, MessageBoxIcon.Hand);
            }
        };
        section.Row(new("Start recording when I open Bread Clip", "", record));
        return section;
    }
}
