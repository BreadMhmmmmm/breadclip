namespace InstantReplay.Tray;

internal sealed partial class RecorderWindow
{
    private GlassLabel? _gamingModeStatus;
    private bool _gamingUiPaused, _refreshLibraryOnReturn;
    private SavedClip? _gamingPausedPreview;

    protected override void OnActivated(EventArgs args)
    {
        base.OnActivated(args);
        _context.RefreshGamingFocus();
        SyncCaptureBarHeight();
    }

    private FormSection BuildGamingModeSettings()
    {
        var section = new FormSection("Gaming Mode", "\ue990");
        var mode = new ModernComboBox { Name = "GamingMode", AccessibleName = "Gaming Mode", Visible = false };
        mode.Items.AddRange(["Off", "Automatic", "On"]);
        mode.SelectedIndex = (int)_context.Creator.GamingMode;

        var modeTiles = new TactileTileGroup("GamingModeTiles", "Gaming Mode")
        {
            PreferredMaxColumns = 3,
            TileHeight = 56
        };
        modeTiles.Controls.Add(mode);
        modeTiles.BindToComboBox(mode, item => item?.ToString() switch
        {
            "Off" => ("Off", "Always animate", "\ue711"),
            "On" => ("Always On", "Max FPS priority", "\ue945"),
            _ => ("Automatic", "Detect games", "\ue990")
        });

        var exclusions = new TextBox
        {
            Name = "GamingExclusions", AccessibleName = "Excluded games", Dock = DockStyle.Fill,
            Text = string.Join(", ", _context.Creator.GamingExclusions ?? []), MaxLength = 3296,
            BackColor = WindowTheme.Input, ForeColor = WindowTheme.Text
        };
        var save = new RoundedButton("Save exclusions") { Name = "SaveGamingExclusions" }.WithIcon("\ue74e");
        _gamingModeStatus = new GlassLabel { Name = "GamingModeStatus", AutoSize = true, ForeColor = WindowTheme.Secondary, Anchor = AnchorStyles.Left };
        var syncing = false;
        mode.SelectedIndexChanged += (_, _) =>
        {
            if (syncing || mode.SelectedIndex < 0) return;
            if (SaveGamingSettings(_context.Creator with { GamingMode = (GamingModePreference)mode.SelectedIndex }))
            {
                UpdateLiveProfileSummary();
                return;
            }
            syncing = true;
            mode.SelectedIndex = (int)_context.Creator.GamingMode;
            syncing = false;
        };
        save.Click += (_, _) =>
        {
            var entries = exclusions.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            SaveGamingSettings(_context.Creator with { GamingExclusions = entries });
        };
        section.Full(modeTiles);
        section.Add("Status", _gamingModeStatus, "\ue946");
        section.Add("Excluded games", exclusions, "\ue8f2");
        section.Add("", save);
        section.Note("Automatic follows the foreground game. Separate excluded titles or executables with commas.");
        UpdateGamingModeStatus();
        return section;
    }

    private bool SaveGamingSettings(CreatorSettings settings)
    {
        try
        {
            _context.SetCreatorSettings(settings);
            UpdateGamingModeStatus();
            return true;
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            ReportError("gaming_mode_settings_failed", error);
            if (_gamingModeStatus is not null) _gamingModeStatus.Text = error.Message;
            return false;
        }
    }

    private void UpdateGamingModeStatus()
    {
        if (_gamingModeStatus is not null)
            _gamingModeStatus.Text = _context.GamingModeActive ? "Active" :
                _context.Creator.GamingMode == GamingModePreference.Auto ? "Waiting for a game" : "Off";
        UpdateLiveProfileSummary();
    }

    internal void ApplyGamingMode()
    {
        if (IsDisposed || _disposingResources) return;
        UpdateGamingModeStatus();
        var paused = _context.GamingUiPaused;
        if (_gamingUiPaused == paused) return;
        _gamingUiPaused = paused;
        _recordingToolbar?.SetGamingPaused(paused);
        _gallery.SetGamingPaused(paused);
        _dashboard.SavedClipsGallery.SetGamingPaused(paused);
        if (paused)
        {
            _hoverPreview.Stop();
            if (_preview.IsPlaying)
            {
                _gamingPausedPreview = _selectedClip;
                _preview.Pause();
            }
        }
        else
        {
            var preview = _gamingPausedPreview;
            _gamingPausedPreview = null;
            if (preview is not null && ReferenceEquals(preview, _selectedClip) && _preview.Visible &&
                WindowState != FormWindowState.Minimized) _preview.Play();
        }
        UpdateMetricsTimer();
        if (!paused && Visible && WindowState != FormWindowState.Minimized)
        {
            UpdateDetectedGame();
            _audioReadAt = DateTime.MinValue;
            if (_refreshLibraryOnReturn)
            {
                _refreshLibraryOnReturn = false;
                _ = RefreshClipsAsync();
            }
        }
    }

    internal void RefreshAfterReplaySave()
    {
        if (_gamingUiPaused) _refreshLibraryOnReturn = true;
        else _ = RefreshClipsAsync();
    }
}
