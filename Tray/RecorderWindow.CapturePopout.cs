using System.Runtime.InteropServices;
using InstantReplay.Poc;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;

namespace InstantReplay.Tray;

// Duplicate pop-out recording controls synchronized bidirectionally with the main window.
internal sealed partial class RecorderWindow
{
    private RecordingToolbar? _recordingToolbar;
    private CaptureControlsWindow? _captureWindow;
    private Action? _syncPopout;
    private bool _syncingPopout;
    private readonly RoundedButton _capturePopoutButton = new RoundedButton("Pop out recording controls")
        { Name = "PopOutRecordingControls", Borderless = true, HoverGrow = true }.WithIcon("\uE8A0", true);

    internal void ShowCaptureControls()
    {
        if (_captureWindow is { } existing)
        {
            if (existing.WindowState == FormWindowState.Minimized) existing.WindowState = FormWindowState.Normal;
            existing.Activate();
            return;
        }
        if (_recordingToolbar is null || _disposingResources) return;
        _captureDropdown?.Close();

        var window = new CaptureControlsWindow(_context.ClipsDirectory, _context.ReportUiError);
        var (popToolbar, sync, detach) = CreateDuplicateCaptureToolbar();
        window.EditRequested += clip => { _context.ShowWindow(); OpenClip(clip); };
        window.FormClosed += (_, _) =>
        {
            _captureDropdown?.Close();
            detach();
            _syncPopout = null;
            _captureWindow = null;
        };
        _captureWindow = window;
        _syncPopout = sync;
        sync();
        window.AttachToolbar(popToolbar);
        window.Show();
    }

    private (RecordingToolbar Toolbar, Action Sync, Action Detach) CreateDuplicateCaptureToolbar()
    {
        var popSwitch = new RecordingSwitch { Name = "PopoutRecordingSwitch" };
        var popTarget = new ModernComboBox { Name = "PopoutQuickTarget", Embedded = false, LeadingIcon = "\ue7f4" };
        var popGameFocus = new RecordingSwitch(compact: true) { Name = "PopoutGameFocus" };
        var popShortcut = new RoundedButton(_shortcutButton.Text) { Name = "PopoutShortcutButton", AutoSize = false, MinimumSize = Size.Empty, RaisedSurface = true };
        var popQuality = new ModernComboBox { Name = "PopoutQuickQuality" };
        var popFps = new ModernComboBox { Name = "PopoutQuickFps" };
        var popDuration = new ModernComboBox { Name = "PopoutDuration" };
        var popEstimate = new GlassLabel { Name = "PopoutSaveEstimate", AutoEllipsis = true, Margin = Padding.Empty };
        var popApply = new RoundedButton("Apply") { Name = "PopoutQuickApply", AutoSize = false, MinimumSize = Size.Empty, RaisedSurface = true }.WithIcon("\uE73E", true);
        var popSave = new RoundedButton("Save Clip", true)
        {
            Name = "PopoutSaveClip", AutoSize = false, Dock = DockStyle.Fill, Margin = Padding.Empty,
            Font = _primaryButtonFont, AnimatedBorder = true, HoverShimmer = true, EnabledReveal = true,
            HoverGrow = true, CornerRadius = 12
        }.WithIcon(AppIcons.SaveReplay);
        var saveHost = new GlassPanel { Size = new Size(164, 40), Margin = Padding.Empty };
        saveHost.Controls.Add(popSave);

        popTarget.CompactText = item => item is Display display ? DisplayLabel(display) : popTarget.GetItemText(item) ?? "";
        popTarget.Format += (_, args) => { if (args.ListItem is Display display) args.Value = DisplayLabel(display); };
        popQuality.CompactText = item => item is RecordingQuality q ? q.Label() : popQuality.GetItemText(item) ?? "";
        popFps.CompactText = item => item?.ToString() ?? "";

        var popDial = new RecordingDurationDial(popDuration, Durations, () => _context.ReplaySeconds);
        var popToolbar = new RecordingToolbar(
            saveHost,
            new RecordingField("", "", popSwitch, 104),
            new RecordingField("Display", "\uE7F4", new RecordingDisplayTile(popTarget), 200),
            new RecordingField("Game Only", "", popGameFocus, 124),
            new RecordingField("", "", popShortcut, 190),
            new RecordingField("Quality", "\ue7f4", new RecordingQualityTile(popQuality), 300),
            new RecordingField("", "", new RecordingChoiceSlider(popFps), 210),
            new RecordingField("", "", popDial, 280),
            new RecordingEstimate(popEstimate),
            popApply)
        {
            Name = "PopoutCaptureToolbar",
            Compact = true,
            Dock = DockStyle.Top,
            Padding = new Padding(0, 0, 0, 12)
        };

        void CopyItems(ComboBox source, ComboBox dest)
        {
            var same = source.Items.Count == dest.Items.Count;
            for (var i = 0; same && i < source.Items.Count; i++)
                if (!Equals(source.Items[i], dest.Items[i])) same = false;
            if (!same)
            {
                dest.Items.Clear();
                foreach (var item in source.Items) dest.Items.Add(item);
            }
            if (dest.SelectedIndex != source.SelectedIndex && source.SelectedIndex < dest.Items.Count)
                dest.SelectedIndex = source.SelectedIndex;
            dest.Enabled = source.Enabled;
        }

        void SyncFromMain()
        {
            if (_syncingPopout || popToolbar.IsDisposed) return;
            _syncingPopout = true;
            try
            {
                popSwitch.Checked = _recordingSwitch.Checked;
                popSwitch.Enabled = _recordingSwitch.Enabled;
                popGameFocus.Checked = _gameFocus.Checked;
                popGameFocus.Enabled = _gameFocus.Enabled;
                popShortcut.Text = _shortcutButton.Text;
                popShortcut.Enabled = _shortcutButton.Enabled;
                CopyItems(_quickTarget, popTarget);
                CopyItems(_quickQuality, popQuality);
                CopyItems(_quickFps, popFps);
                CopyItems(_duration, popDuration);
                popEstimate.Text = _saveEstimate.Text;
                popApply.Enabled = _quickApply.Enabled;
                popApply.Emphasized = _quickApply is RoundedButton rb && rb.Emphasized;
                popSave.Enabled = _save.Enabled;
                popSave.Text = _save.Text;
                if (_save is RoundedButton mainSave)
                {
                    popSave.ActionShortcut = mainSave.ActionShortcut;
                    popSave.ActionDetail = mainSave.ActionDetail;
                }
                if (_recordingToolbar is not null) popToolbar.SetRecording(_recordingToolbar.Recording);
            }
            finally { _syncingPopout = false; }
        }

        // Pop-out -> main app synchronization
        popSwitch.CheckedChanged += async (_, _) =>
        {
            if (_syncingPopout || _togglingRecording) return;
            var requested = popSwitch.Checked;
            if (requested == _context.RecordingRequested) return;
            _togglingRecording = true;
            _recordingSwitch.Checked = requested;
            try { await _context.SetRecordingAsync(requested); }
            finally
            {
                _togglingRecording = false;
                if (!IsDisposed)
                {
                    _recordingSwitch.Checked = _context.RecordingRequested;
                    SyncFromMain();
                }
            }
        };
        popGameFocus.CheckedChanged += (_, _) =>
        {
            if (_syncingPopout) return;
            _gameFocus.Checked = popGameFocus.Checked;
        };
        popTarget.SelectedIndexChanged += (_, _) =>
        {
            if (_syncingPopout || popTarget.SelectedIndex < 0 || popTarget.SelectedIndex >= _quickTarget.Items.Count) return;
            _quickTarget.SelectedIndex = popTarget.SelectedIndex;
            SyncFromMain();
        };
        popQuality.SelectedIndexChanged += (_, _) =>
        {
            if (_syncingPopout || popQuality.SelectedIndex < 0 || popQuality.SelectedIndex >= _quickQuality.Items.Count) return;
            _quickQuality.SelectedIndex = popQuality.SelectedIndex;
            SyncFromMain();
        };
        popFps.SelectedIndexChanged += (_, _) =>
        {
            if (_syncingPopout || popFps.SelectedIndex < 0 || popFps.SelectedIndex >= _quickFps.Items.Count) return;
            _quickFps.SelectedIndex = popFps.SelectedIndex;
            SyncFromMain();
        };
        popDuration.SelectedIndexChanged += (_, _) =>
        {
            if (_syncingPopout || popDuration.SelectedIndex < 0) return;
            if (popDuration.SelectedItem is string text && text == CustomDuration)
            {
                var panel = CreateDurationPanel();
                var popup = OpenCaptureDropdown(popDial, panel);
                popup.WheelStep = popDial.Step;
                popup.Closed += (_, _) => { SyncFromMain(); popDial.ReleaseCustom(); };
                panel.Cancelled += () => popup.Close();
                panel.Applied += () =>
                {
                    var seconds = panel.Seconds;
                    try { _context.SetReplaySeconds(seconds); }
                    catch (Exception error) { ReportError("duration_change_failed", error); }
                    finally { popup.Close(); ReloadDuration(); UpdateSaveEstimate(); SyncFromMain(); }
                };
                return;
            }
            if (popDuration.SelectedIndex < _duration.Items.Count)
                _duration.SelectedIndex = popDuration.SelectedIndex;
            SyncFromMain();
        };
        popShortcut.Click += (_, _) =>
        {
            if (ToggleCaptureDropdown(popShortcut)) return;
            var panel = new ShortcutSelectionPanel(_context);
            var popup = OpenCaptureDropdown(popShortcut, panel);
            panel.Cancelled += () => popup.Close();
            panel.Applied += () => { _shortcutButton.Text = _context.Shortcut.Name; UpdateSaveEstimate(); SyncFromMain(); popup.Close(); };
        };
        popApply.Click += (_, _) => { _quickApply.PerformClick(); SyncFromMain(); };
        popSave.Click += (_, _) => { _save.PerformClick(); SyncFromMain(); };

        // Main app -> pop-out synchronization (detached on window close so no listeners leak)
        EventHandler mainChanged = (_, _) => SyncFromMain();
        _recordingSwitch.CheckedChanged += mainChanged;
        _recordingSwitch.EnabledChanged += mainChanged;
        _gameFocus.CheckedChanged += mainChanged;
        _quickTarget.SelectedIndexChanged += mainChanged;
        _quickQuality.SelectedIndexChanged += mainChanged;
        _quickFps.SelectedIndexChanged += mainChanged;
        _duration.SelectedIndexChanged += mainChanged;
        _shortcutButton.TextChanged += mainChanged;
        _saveEstimate.TextChanged += mainChanged;
        _save.EnabledChanged += mainChanged;
        _save.TextChanged += mainChanged;

        void Detach()
        {
            _recordingSwitch.CheckedChanged -= mainChanged;
            _recordingSwitch.EnabledChanged -= mainChanged;
            _gameFocus.CheckedChanged -= mainChanged;
            _quickTarget.SelectedIndexChanged -= mainChanged;
            _quickQuality.SelectedIndexChanged -= mainChanged;
            _quickFps.SelectedIndexChanged -= mainChanged;
            _duration.SelectedIndexChanged -= mainChanged;
            _shortcutButton.TextChanged -= mainChanged;
            _saveEstimate.TextChanged -= mainChanged;
            _save.EnabledChanged -= mainChanged;
            _save.TextChanged -= mainChanged;
        }

        WindowTheme.Apply(popToolbar);
        return (popToolbar, SyncFromMain, Detach);
    }
}

internal sealed class CaptureControlsWindow : Form
{
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowDisplayAffinity(nint hwnd, uint affinity);
    private readonly Icon _brand = AppBrand.CreateWindowIcon();
    private readonly LatestClipView _latest;
    private readonly GlassPanel _spacer = new() { Dock = DockStyle.Top, Height = 10, Margin = Padding.Empty };
    internal event Action<SavedClip>? EditRequested;
    internal LatestClipView Latest => _latest;
    internal bool CaptureExcluded { get; private set; }

    internal CaptureControlsWindow(string directory, Action<string, Exception> log)
    {
        Name = "CaptureControlsWindow"; Text = "Bread Clip — Pop-out Controls"; Icon = _brand;
        AutoScaleMode = AutoScaleMode.Dpi; StartPosition = FormStartPosition.CenterScreen;
        // Concept C — Vertical Side-Rail HUD with generous full-bleed 16:9 Latest Clip stage
        ClientSize = new(520, 820); MinimumSize = new(460, 740); Padding = new(14, 10, 14, 14);
        _latest = new(directory, log) { DeckSurface = true, Padding = new Padding(12, 8, 12, 10) };
        _latest.EditRequested += clip => EditRequested?.Invoke(clip);
        Controls.Add(_latest);
        Controls.Add(_spacer);
        Shown += (_, _) => WindowDpiLayout.Fit(this, Screen.FromControl(this).WorkingArea, new Size(460, 740));
        FormClosing += (_, _) => _latest.Stop();
        Resize += (_, _) => { if (WindowState == FormWindowState.Minimized) _latest.Preview.Pause(); };
        WindowTheme.Apply(this);
    }

    internal void AttachToolbar(RecordingToolbar toolbar)
    {
        toolbar.Dock = DockStyle.Top;
        toolbar.Height = toolbar.GetPreferredSize(new Size(ClientSize.Width - Padding.Horizontal, 0)).Height;
        Controls.Add(toolbar);
        toolbar.SendToBack();
        _latest.BringToFront();
    }
    internal void SetDirectory(string directory) => _latest.SetDirectory(directory);
    internal IDisposable? PauseFiles(IEnumerable<string> paths) => _latest.PauseFiles(paths);
    protected override void OnHandleCreated(EventArgs e)
    { base.OnHandleCreated(e); WindowTheme.DarkTitleBar(this); CaptureExcluded = SetWindowDisplayAffinity(Handle, 0x11); }
    protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) _brand.Dispose(); }
}
