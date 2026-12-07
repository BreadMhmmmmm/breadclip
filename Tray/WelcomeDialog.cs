using InstantReplay.Poc;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;

namespace InstantReplay.Tray;

internal sealed class WelcomeDialog : Form
{
    internal const string WindowTitle = "Welcome to Bread Clip";
    private readonly string _directory, _preferences;
    private readonly TrayApplicationContext? _context;
    private bool Reviewing => _context is not null;
    private readonly CancellationTokenSource _cancel = new();
    private readonly Panel _body = new GlassPanel { Dock = DockStyle.Fill };
    private readonly SmoothPanel[] _pages = Enumerable.Range(0, StepTitles.Length).Select(_ => new SmoothPanel { Dock = DockStyle.Fill, Visible = false }).ToArray();
    private const int OverlayStep = 2, OverlayStyleStep = 3, DisplayStep = 4, QualityStep = 5, FrameRateStep = 6, DurationStep = 7, MicStep = 8, ShortcutStep = 9, StorageStep = 10, ReadyStep = 11;
    private enum OverlayChoice { ScreenUi, PetUi, Both }
    private readonly MicrophoneMeter _levels = new() { FollowTheme = true, Dock = DockStyle.Fill, Height = 18, Margin = new Padding(4, 18, 4, 6) };
    private float _micPeak;
    private readonly ComboBox _durationStops = Combo("SetupDurationStop", "Replay length");
    private readonly GlassLabel _estimate = Copy("");
    private readonly ThemePresetPicker _themes = new(compact: true);
    private readonly AppearancePreferences _originalAppearance;
    private AppearancePreferences _appearance;
    private DesktopCompanionPreferences _companion;
    private OverlayChoice _overlayChoice;
    private readonly List<Button> _overlayOptions = [];
    private readonly List<Action> _overlayStyleRefresh = [];
    private GlassPanel _setupIndicatorGroup = null!, _setupPetGroup = null!;
    private GlassLabel _overlayStyleTitle = null!, _overlayStyleNote = null!;
    private DisplaySelectionPanel _monitors = null!;
    private CancellationTokenSource? _microphonePreview;
    private Task _microphoneTask = Task.CompletedTask;
    private readonly NumericUpDown _duration = new ModernNumberBox { Minimum = 1, Maximum = ReplayDuration.MaximumSeconds, AccessibleName = "Replay duration in seconds", Name = "SetupDuration" };
    private readonly GlassLabel _disk = Copy("");
    private readonly ExportProgressBar _driveUsage = new() { Dock = DockStyle.Fill, Height = 15, AccessibleName = "Clip drive space used" };
    private readonly UiMotion _progressMotion = new();
    private ControlFace _progress = null!, _illustration = null!;
    private GlassPanel _setupRight = null!;
    private double _progressStep;
    private int _progressTarget;
    private bool _completed, _committing;
    internal bool WantsTour { get; private set; }
    private readonly GlassLabel _stepLabel = new() { AutoSize = true, TextAlign = ContentAlignment.MiddleRight };
    private readonly GlassLabel _checks = Copy("Check your graphics encoder before choosing capture settings.");
    private readonly Dictionary<string, Label> _summary = [];
    private readonly GlassLabel _finalEstimate = Copy("");
    private readonly ExportProgressBar _finalSizeBar = new() { Dock = DockStyle.Fill, Height = 12, AccessibleName = "Estimated size per save" };
    private readonly ModernCheckBox _windowsStart = new() { Text = "Start Bread Clip when I sign in to Windows",
        AutoSize = true, Checked = true, Name = "SetupWindowsStartup" };
    private CaptureOptionsDropdown? _editPopup;
    private int _reviewEditStep = -1, _previousIllustrationStep;
    private readonly UiMotion _illustrationMotion = new();
    private double _illustrationBlend = 1;
    private readonly Font _pageTitle = new(UiFonts.Family, 21, FontStyle.Bold);
    private readonly Font _railTitle = new(UiFonts.Family, 17, FontStyle.Bold);
    private readonly Font _railCopy = new(UiFonts.Family, 11);
    private readonly Font _featureTitle = new(UiFonts.Family, 11, FontStyle.Bold);
    private readonly Font _summaryValue = new(UiFonts.Family, 10, FontStyle.Bold);
    private readonly GlassLabel _error = Copy("");
    private readonly RoundedButton _next = new("Get started", true) { Name = "SetupNext" };
    private readonly RoundedButton _back = new("Back") { Name = "SetupBack", Visible = false };
    private readonly RoundedButton _retry = new("Check this PC") { Name = "SetupCheck" };
    private readonly ComboBox _display = Combo("SetupDisplay", "Display to record");
    private readonly ComboBox _quality = Combo("SetupQuality", "Recording quality");
    private readonly ComboBox _fps = Combo("SetupFps", "Recording FPS");
    private readonly ComboBox _input = Combo("SetupMicrophone", "Microphone input");
    private readonly ModernCheckBox _mic = new() { Text = "Include my microphone", AutoSize = true, Name = "SetupIncludeMicrophone" };
    private readonly ModernCheckBox _start = new() { Text = "Record when Bread Clip opens", AutoSize = false, Dock = DockStyle.Fill, Height = 30, Checked = true, Name = "SetupStartRecording" };
    private readonly TextBox _folder = new() { ReadOnly = true, Dock = DockStyle.Fill, AccessibleName = "New clips folder", Name = "SetupFolder" };
    private readonly ShortcutInput _shortcut = new() { ReadOnly = true, Dock = DockStyle.Fill, AccessibleName = "Replay shortcut; press a key combination", Name = "SetupShortcut" };
    private readonly UiTransition _motion = new();
    private readonly Icon _brand = AppBrand.CreateWindowIcon();
    private CompatibilityReport? _report;
    private AudioDevicesSnapshot? _audio;
    private ReplayShortcut _binding;
    private int _step;
    private bool _working;
    private Task _probe = Task.CompletedTask;

    internal WelcomeDialog(string directory, TrayApplicationContext? context = null)
    {
        _directory = Path.GetFullPath(directory); _preferences = Path.Combine(_directory, "settings.json"); _context = context;
        var log = new JsonLog(TextWriter.Null);
        _originalAppearance = AppearancePreferences.Load(_directory, log);
        _appearance = Reviewing ? _originalAppearance : AppearancePresets.Themes.Single(theme => theme.Name == "Night toast").Apply(_originalAppearance);
        _companion = Reviewing ? context!.CompanionPreferences : DesktopCompanionPreferences.Load(_directory);
        _overlayChoice = _appearance.IndicatorVisible && _companion.Enabled ? OverlayChoice.Both
            : _companion.Enabled ? OverlayChoice.PetUi
            : OverlayChoice.ScreenUi;
        _appearance = _appearance with { IndicatorVisible = _overlayChoice is OverlayChoice.ScreenUi or OverlayChoice.Both };
        _companion = _companion with { Enabled = _overlayChoice is OverlayChoice.PetUi or OverlayChoice.Both };
        _binding = RecorderPreferences.LoadShortcut(_preferences, log); _shortcut.Text = _binding.Name;
        Text = WindowTitle; Name = "WelcomeSetup"; Icon = _brand; Font = UiFonts.Default;
        StartPosition = FormStartPosition.CenterScreen; ClientSize = new Size(1000, 555); MinimumSize = new Size(600, 565);
        AutoScaleMode = AutoScaleMode.Dpi; MaximizeBox = false; Padding = new Padding(0);
        var shell = new GlassLayout { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
        shell.SizeChanged += (_, _) =>
        {
            var rail = shell.Width < 730 * DeviceDpi / 96 ? 27 : 35;
            if (shell.ColumnStyles[0].Width == rail) return;
            shell.ColumnStyles[0].Width = rail;
            shell.ColumnStyles[1].Width = 100 - rail;
        };
        _illustration = new ControlFace(PaintIllustration) { Margin = Padding.Empty };
        shell.Controls.Add(_illustration, 0, 0);
        var right = _setupRight = new GlassPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(14, 9, 20, 10) };
        var status = new GlassLayout { Dock = DockStyle.Top, Height = 48, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        status.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        status.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _progress = new ControlFace(PaintProgress) { Margin = new Padding(0, 0, 14, 0), AccessibleRole = AccessibleRole.ProgressBar };
        _stepLabel.Anchor = AnchorStyles.Right;
        status.Controls.Add(_progress, 0, 0);
        status.Controls.Add(_stepLabel, 1, 0);
        var footer = new GlassLayout { Dock = DockStyle.Bottom, Height = 75, RowCount = 2, ColumnCount = 1, Margin = Padding.Empty };
        footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        footer.RowStyles.Add(new RowStyle(SizeType.Absolute, 51));
        footer.Controls.Add(_error, 0, 0);
        var actions = new GlassFlow { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var close = new RoundedButton("Exit setup") { Name = "SetupExit" };
        close.Click += (_, _) =>
        {
            if (!Reviewing)
            {
                var exit = new ContextMenuStrip();
                exit.Items.Add("Exit setup", null, (_, _) => { DialogResult = DialogResult.Cancel; Close(); });
                exit.Items.Add("Skip setup", null, (_, _) => Skip());
                exit.Closed += (_, _) => exit.Dispose();
                exit.Show(close, new Point(0, close.Height));
                return;
            }
            DialogResult = DialogResult.Cancel;
            Close();
        };
        actions.Controls.AddRange([_next, _back, close]);
        footer.Controls.Add(actions, 0, 1);
        _error.ForeColor = WindowTheme.Accent; _error.AutoSize = false; _error.Dock = DockStyle.Fill;
        right.Controls.Add(_body); right.Controls.Add(footer); right.Controls.Add(status);
        shell.Controls.Add(right, 1, 0);
        Controls.Add(shell);
        foreach (var page in _pages) _body.Controls.Add(page);
        LoadChoices(); RestoreDraft(); WindowTheme.Configure(_appearance, refresh: false); BuildPages(); ApplySetupTheme(); Controls.Add(_motion); _motion.BringToFront();
        AcceptButton = _next; CancelButton = close; close.DialogResult = DialogResult.None;
        _next.WithIcon("\uE72A");
        _next.Click += async (_, _) => await NextAsync(); _back.Click += async (_, _) => await ShowStepAsync(Math.Max(0, _step-1));
        _retry.Click += async (_, _) => await CheckAsync();
        _quality.SelectedIndexChanged += (_, _) => { UpdateFps(); UpdateVisuals(); }; _mic.CheckedChanged += (_, _) => _input.Enabled = (_audio?.Inputs.Count ?? 0) > 1;
        _start.CheckedChanged += (_, _) => { UpdateActions(); UpdateVisuals(); };
        _shortcut.BindingChanged += binding =>
        {
            try{_binding=binding.Validate();_shortcut.Text=_binding.Name;_error.Text="";UpdateVisuals();}
            catch(ArgumentException error){_error.Text=error.Message;}
        };
        UpdateFps(); ShowInitialStep();
        _display.SelectedIndexChanged += (_, _) => { UpdateFps(); UpdateVisuals(); };
        _fps.SelectedIndexChanged += (_, _) => UpdateVisuals();
        _duration.ValueChanged += (_, _) => UpdateVisuals();
        _folder.TextChanged += (_, _) => UpdateVisuals();
        _mic.CheckedChanged += (_, _) => UpdateVisuals();
        _fps.Format += (_, args) => args.Value = $"{args.ListItem} FPS";
        Shown += (_, _) =>
        {
            var area = Screen.FromControl(this).WorkingArea;
            var fitArea = Rectangle.Inflate(area, -12, -12);
            WindowDpiLayout.Fit(this, fitArea, new Size(600, 565));
            if (StartPosition != FormStartPosition.Manual)
                Location = new Point(area.Left+(area.Width-Width)/2, area.Top+(area.Height-Height)/2);
            _ = ActivateStepAsync();
        };
        FormClosing += (_, args) =>
        {
            if (Reviewing && _committing && !_completed) { args.Cancel = true; return; }
            if (!_completed) PersistDraft();
            _cancel.Cancel(); _motion.Cancel();
            if (!_completed) WindowTheme.Configure(_originalAppearance, refresh: false);
        };
    }
    private static ComboBox Combo(string name, string accessible) => new ModernComboBox { Name = name, AccessibleName = accessible,
        DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, FormattingEnabled = true };
    private static GlassLabel Copy(string text) => new() { Text = text, AutoSize = true, MaximumSize = new Size(620, 0), ForeColor = WindowTheme.Secondary };
    private static readonly string[] StepTitles =
        ["Welcome", "Theme", "Overlay", "Overlay style", "Displays", "Quality", "Frame rate", "Replay length", "Microphone", "Shortcut", "Storage", "Ready"];

    private FormSection Page(int step, string title)
    {
        if (step is OverlayStep or DisplayStep or QualityStep) _pages[step].AutoScroll = false;
        var section = new FormSection("") { Padding = Padding.Empty, Margin = Padding.Empty,
            DrawSurface = false, BlendSurroundWithParent = true };
        section.Rows.Padding = new Padding(0, 0, 0, 5);
        var heading = new GlassLabel { Text = title, Font = _pageTitle, AutoSize = true, Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 4), AccessibleRole = AccessibleRole.StaticText };
        if (step == OverlayStyleStep) _overlayStyleTitle = heading;
        section.Full(heading);
        var stack = new SectionStack { Dock = DockStyle.Top, Padding = Padding.Empty };
        stack.Controls.Add(section);
        _pages[step].Controls.Add(stack);
        return section;
    }

    private void BuildPages()
    {
        var welcome = Page(0, "Welcome to Bread Clip");
        welcome.Note("Let’s set up how Bread Clip looks, what it records, and where it saves your replays.");
        welcome.Full(Feature("\uE945", "Instant Replay", "Keep recent gameplay ready to save."));
        welcome.Full(Feature(AppIcons.SaveReplay, "Save Moments", "Keep a few seconds or several minutes with one shortcut."));
        welcome.Full(Feature("\uE713", "Manage Clips", "Find, edit and share your recordings."));

        var theme = Page(1, "Choose your atmosphere");
        theme.Note("You can change your theme later in Customisation → Appearance.");
        theme.Full(_themes);
        _themes.Set(_appearance);

        _themes.Selected += preset =>
        {
            _appearance = preset.Apply(_appearance);
            WindowTheme.Configure(_appearance, refresh: false);
            ApplySetupTheme();
            _themes.Set(_appearance);
            foreach (var refresh in _overlayStyleRefresh) refresh();
            Invalidate(true);
        };

        var overlay = Page(OverlayStep, "Choose your overlay");
        overlay.Note("Pick how Bread Clip stays visible on your desktop. You can change this anytime in Customisation → Indicator & Pets.");
        overlay.Full(BuildOverlayPicker());

        var overlayStyle = Page(OverlayStyleStep, "Customise your overlay");
        _overlayStyleNote = Copy("Pick the style for your selected overlay. You can change this anytime in Customisation → Indicator & Pets.");
        overlayStyle.Full(_overlayStyleNote);
        BuildOverlayStyleGroups(overlayStyle);
        SyncOverlayStyleStep();

        var displays = Page(DisplayStep, "Choose your displays");
        displays.Note("Click the monitors you want to record. Each selected monitor saves a separate clip.");
        var available = _display.Items.Cast<Display>().ToArray();
        var selected = _draftDisplays ?? RecorderPreferences.LoadDisplayNames(_preferences, new JsonLog(TextWriter.Null));
        if (!available.Any(display => selected.Contains(display.Name, StringComparer.OrdinalIgnoreCase)))
            selected = _display.SelectedItem is Display display ? [display.Name] : [];
        _monitors = new DisplaySelectionPanel(available, selected, setup: true)
            { Dock = DockStyle.Fill, Height = 245 };
        _monitors.SelectionChanged += () => { UpdateFps(); UpdateVisuals(); UpdateActions(); };
        displays.Full(_monitors);
        if (available.Length == 0) displays.Note("Windows did not report any displays. You can still finish setup and open Clips.");

        var quality = Page(QualityStep, "Choose recording quality");
        quality.Note("Choose a recording quality. Higher resolutions and bitrates use more space.");
        var picker = new RecordingQualityPicker(_quality.Items.Cast<RecordingQuality>(), _quality.SelectedItem as RecordingQuality?,
            value => _quality.SelectedItem = value, embedded: true) { Dock = DockStyle.Fill, Height = 275 };
        _quality.SelectedIndexChanged += (_, _) => picker.SelectQuality(_quality.SelectedItem as RecordingQuality?);
        quality.Full(picker);

        var fps = Page(FrameRateStep, "Set your frame rate");
        fps.Note("Higher frame rates look smoother and use more space. The available options depend on your selected displays and quality.");
        fps.Full(new RecordingChoiceSlider(_fps) { Dock = DockStyle.Fill, Height = 145 });

        var duration = Page(DurationStep, "Set your replay length");
        duration.Note("Drag the dial or use the plus and minus buttons to choose how much of the past to keep.");
        var presets = RecorderWindow.Durations;
        _durationStops.Items.AddRange(presets.Select(preset => (object)preset.Name).Append("Custom").ToArray());
        var index = Array.FindIndex(presets, preset => preset.Seconds == (int)_duration.Value);
        _durationStops.SelectedIndex = index < 0 ? presets.Length : index;

        duration.Full(new RecordingDurationDial(_durationStops, presets, () => (int)_duration.Value)
            { Dock = DockStyle.Fill, Height = 174 });
        var custom = new GlassLayout { Dock = DockStyle.Fill, Height = 40, ColumnCount = 2 };
        custom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        custom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        custom.Controls.Add(Copy("Custom length in seconds"), 0, 0);
        custom.Controls.Add(_duration, 1, 0);
        duration.Full(custom);
        void SyncDuration()
        {
            var stop = _durationStops.SelectedIndex;
            if (stop >= 0 && stop < presets.Length) _duration.Value = presets[stop].Seconds;
            custom.Visible = stop == presets.Length;
            duration.Rows.PerformLayout();
        }
        _durationStops.SelectedIndexChanged += (_, _) => SyncDuration();
        SyncDuration();
        duration.Full(new SectionHeading("Estimated replay storage", AppIcons.SaveReplay, Font) { Margin = new Padding(0, 4, 0, 0) });
        duration.Full(_estimate);

        var audio = Page(MicStep, "Choose a microphone");
        audio.Note("Select a microphone and speak to check its level. Desktop audio is recorded separately.");
        audio.Full(_input);
        _levels.SetSource(() => Volatile.Read(ref _micPeak), () => ShowingMicrophone && _mic.Checked);
        audio.Full(_levels);
        _input.SelectedIndexChanged += (_, _) =>
        {
            _mic.Checked = _input.SelectedItem is AudioInputDevice;
            RefreshMicrophonePreview();
        };

        var shortcut = Page(ShortcutStep, "Set your replay shortcut");
        shortcut.Note("Press this shortcut after a moment you want to keep. Click the shortcut to change it.");
        _shortcut.Font = new Font(UiFonts.Family, 19, FontStyle.Bold);
        _shortcut.TextAlign = HorizontalAlignment.Center;
        shortcut.Full(RoundedField(_shortcut, new Size(280, 62), 38));
        var reset = new RoundedButton("Use Alt+S");
        var restore = new RoundedButton("Reset").WithIcon("\uE72C");
        var originalShortcut = RecorderPreferences.LoadShortcut(_preferences, new JsonLog(TextWriter.Null));
        void UpdateShortcut(ReplayShortcut value)
        {
            _binding = value;
            _shortcut.Text = value.Name;
            _illustration.Invalidate();
            UpdateVisuals();
        }
        reset.Click += (_, _) => UpdateShortcut(ReplayShortcut.Default);
        restore.Click += (_, _) => UpdateShortcut(originalShortcut);
        var shortcutActions = new GlassFlow { WrapContents = true };
        shortcutActions.Controls.AddRange([reset, restore]);
        shortcut.Full(shortcutActions);

        var storage = Page(StorageStep, "Choose where clips are saved");
        storage.Note("Bread Clip saves your clips here. Would you like to change the folder?");


        var browse = new RoundedButton("Change folder") { Name = "SetupChooseFolder" }.WithIcon("\uE8B7");
        browse.Click += (_, _) => ChooseClipFolder();
        var location = new GlassLayout { Dock = DockStyle.Fill, Height = 46, ColumnCount = 2, RowCount = 1 };
        location.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        location.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        location.Controls.Add(RoundedField(_folder, new Size(260, 42), 28), 0, 0);
        browse.Anchor = AnchorStyles.Right;
        location.Controls.Add(browse, 1, 0);
        storage.Full(location);
        storage.Full(_disk);
        storage.Full(_driveUsage);

        var review = Page(ReadyStep, "You’re ready to roll");

        review.Note(Reviewing ? "Save these choices as your recording defaults." : "Next, we’ll show you where to record, save, and find your clips.");
        review.Full(BuildSummary());
        review.Full(_finalEstimate);
        review.Full(_finalSizeBar);
        review.Full(_start);
        review.Full(_windowsStart);
        if (!Reviewing) { review.Full(_checks); review.Full(_retry); }
    }

    private void ApplySetupTheme()
    {
        WindowTheme.Apply(this);
        if (IsHandleCreated) WindowTheme.DarkTitleBar(this);
        var canvas = WindowTheme.Blend(WindowTheme.Background, WindowTheme.Surface, .42);
        void SetCanvas(Control control)
        {
            if (control is not (Panel or UserControl or GlassLabel)) return;
            control.BackColor = canvas;
            foreach (Control child in control.Controls) SetCanvas(child);
        }
        SetCanvas(_setupRight);
        if (_editPopup is { IsDisposed: false } popup)
        {
            popup.BackColor = WindowTheme.Surface;
            foreach (ToolStripItem item in popup.Items)
                if (item is ToolStripControlHost host)
                {
                    WindowTheme.Apply(host.Control);
                    host.Control.BackColor = WindowTheme.Surface;
                    foreach (Control child in host.Control.Controls) SetCanvas(child);
                }
            popup.Invalidate(true);
        }
    }

    private static ControlFace RoundedField(TextBox field, Size size, int fieldHeight)
    {
        field.AutoSize = false;
        field.Dock = DockStyle.None;
        var surface = new ControlFace((graphics, bounds) =>
        {
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var outline = WindowTheme.Round(Rectangle.Inflate(bounds, -1, -1), 13);
            using var fill = new SolidBrush(WindowTheme.Input);
            using var edge = new Pen(field.Focused ? WindowTheme.Accent : WindowTheme.Border);
            graphics.FillPath(fill, outline);
            graphics.DrawPath(edge, outline);
        })
        {
            Dock = DockStyle.None, Size = size,
            Anchor = field is ShortcutInput ? AnchorStyles.Left : AnchorStyles.Left | AnchorStyles.Right
        };
        surface.Controls.Add(field);
        surface.Layout += (_, _) => field.SetBounds(14, (surface.Height - fieldHeight) / 2 + 4, surface.Width - 28, fieldHeight);
        surface.Click += (_, _) => field.Focus();
        field.GotFocus += (_, _) => { if (field is ShortcutInput) field.SelectAll(); surface.Invalidate(); };
        field.LostFocus += (_, _) => surface.Invalidate();
        return surface;
    }

    private GlassLayout BuildSummary()
    {
        var grid = new GlassLayout { Height = 196, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4,
            Margin = new Padding(0, 4, 0, 8) };
        for (var column = 0; column < 2; column++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        for (var row = 0; row < 4; row++) grid.RowStyles.Add(new RowStyle(SizeType.Percent, 25));
        string[] labels = ["Quality", "Frame rate", "Replay length", "Displays", "Microphone", "Save shortcut", "Theme", "Clips folder"];
        int[] editSteps = [QualityStep, FrameRateStep, DurationStep, DisplayStep, MicStep, ShortcutStep, 1, StorageStep];
        string[] icons = ["\uE714", "\uE9D9", "\uE72C", "\uE7F4", "\uE1D6", "\uE765", "\uE790", "\uE8B7"];
        for (var index = 0; index < labels.Length; index++)
        {
            var title = labels[index];
            var icon = icons[index];
            var step = editSteps[index];
            Label value = step == MicStep ? new SummaryMarquee() : new GlassLabel();
            value.Dock = DockStyle.Fill;
            value.AutoEllipsis = true;
            value.Font = _summaryValue;
            value.AccessibleName = title;
            value.Cursor = Cursors.Hand;
            _summary.Add(title, value);
            var card = new GlassPanel { Dock = DockStyle.Fill, Padding = new Padding(31, 4, 8, 2), Margin = new Padding(0, 0, 8, 3) };
            card.Paint += (_, args) =>
            {
                using var rule = new Pen(WindowTheme.Border);
                args.Graphics.DrawLine(rule, 30, card.Height - 1, card.Width - 5, card.Height - 1);
                AppIcons.Draw(args.Graphics, icon, new Rectangle(3, 11, 21, 21), WindowTheme.Secondary);
            };
            card.Controls.Add(value);
            var caption = new GlassLabel { Text = title, Dock = DockStyle.Top, Height = 17, Cursor = Cursors.Hand };
            card.Controls.Add(caption);
            var edit = new RoundedButton($"Edit {title}") { Name = $"SetupEdit{step}", Dock = DockStyle.Right,
                Width = 29, AutoSize = false, MinimumSize = Size.Empty, Borderless = true }.WithIcon("\uE70D", true);
            edit.Click += (_, _) => EditSummary(step, edit);
            card.Controls.Add(edit);
            value.Click += (_, _) => EditSummary(step, edit);
            caption.Click += (_, _) => EditSummary(step, edit);
            grid.Controls.Add(card, index % 2, index / 2);
        }
        return grid;
    }

    private void ChooseClipFolder()
    {
        using var dialog = ClipFolderPicker.Create(Directory.Exists(_folder.Text) ? _folder.Text : _directory);
        if (dialog.ShowDialog(this) == DialogResult.OK) _folder.Text = dialog.SelectedPath;
    }

    private async void EditSummary(int step, Control anchor)
    {
        if (_working) return;
        if (step == StorageStep) { ChooseClipFolder(); return; }
        if (_editPopup is { IsDisposed: false } existing)
        {
            var same = existing.AnchorControl == anchor;
            if (existing.Visible) { existing.Close(); if (same) return; }
            else if (same && existing.ConsumeAnchorDismissal()) return;
        }
        try
        {
            if (step == MicStep) await LoadAudioAsync();
            if (IsDisposed || _cancel.IsCancellationRequested || _step != ReadyStep) return;
            var page = _pages[step];
            var editor = page.Controls.OfType<SectionStack>().Single();
            var work = Screen.FromControl(anchor).WorkingArea;
            var width = Math.Min(580, work.Width - 32);
            var host = new UserControl
            {
                Name = "SetupSummaryEditorHost", AutoScaleMode = AutoScaleMode.Dpi,
                Size = new Size(width, 360), BackColor = WindowTheme.Surface
            };
            var body = new GlassPanel { Dock = DockStyle.Fill, Padding = new Padding(8, 6, 8, 6), BackColor = WindowTheme.Surface };
            body.Controls.Add(editor);
            host.Controls.Add(body);
            WindowTheme.Apply(host);
            host.BackColor = body.BackColor = WindowTheme.Surface;

            _editPopup?.Close();
            _editPopup?.Dispose();
            var dropdown = new CaptureOptionsDropdown(host) { Name = "SetupSummaryEditor" };
            _editPopup = dropdown;
            _reviewEditStep = step;
            dropdown.Closed += (_, _) =>
            {
                if (editor.Parent == body) page.Controls.Add(editor);
                _reviewEditStep = -1;
                if (!IsDisposed)
                {
                    RefreshMicrophonePreview();
                    ApplySetupTheme();
                    UpdateVisuals();
                    PersistDraft();
                }
            };
            RefreshMicrophonePreview();
            dropdown.ShowAt(anchor);
        }
        catch (Exception error) when (error is InvalidOperationException or IOException or UnauthorizedAccessException)
        { if (!IsDisposed) _error.Text = error.Message; }
    }

    private Control BuildOverlayPicker()
    {
        _overlayOptions.Clear();
        var container = new GlassLayout { Dock = DockStyle.Fill, Height = 266, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 6, 0, 0) };
        container.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        container.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));

        var cards = new GlassLayout { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, 10) };
        cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        Button OptionButton(string name, string accessibleName, OverlayChoice choice, string title, string copy, int height, Padding margin, bool compactRow)
        {
            var hovered = false;
            var button = new Button
            {
                Name = name, AccessibleName = accessibleName, AccessibleRole = AccessibleRole.RadioButton,
                Text = title, Dock = DockStyle.Fill, Height = height, Margin = margin,
                FlatStyle = FlatStyle.Flat, TabStop = true, Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderSize = 0;
            button.MouseEnter += (_, _) => { hovered = true; button.Invalidate(); };
            button.MouseLeave += (_, _) => { hovered = false; button.Invalidate(); };
            button.GotFocus += (_, _) => button.Invalidate();
            button.LostFocus += (_, _) => button.Invalidate();
            button.Click += (_, _) => SelectOverlay(choice);
            button.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                WindowTheme.PaintCanvas(g, button, BackColor);
                var selected = _overlayChoice == choice;
                var rect = new Rectangle(1, 1, Math.Max(1, button.Width - 3), Math.Max(1, button.Height - 3));
                using var path = WindowTheme.Round(rect, 14);
                var fillColor = selected
                    ? WindowTheme.Blend(WindowTheme.Surface, WindowTheme.Accent, 0.14)
                    : hovered ? WindowTheme.Blend(WindowTheme.Surface, WindowTheme.Accent, 0.06) : WindowTheme.Surface;
                using var fill = new SolidBrush(fillColor);
                using var border = new Pen(selected ? WindowTheme.AccentSelected : hovered || button.Focused ? WindowTheme.Accent : WindowTheme.Border, selected ? 2f : 1.2f);
                g.FillPath(fill, path);
                g.DrawPath(border, path);

                var badgeText = selected ? "Selected" : "Choose";
                var badgeWidth = Math.Min(78, Math.Max(60, rect.Width / 4));
                var badgeRect = new Rectangle(rect.Right - badgeWidth - 12, rect.Top + 11, badgeWidth, 22);
                using var badgePath = WindowTheme.Round(badgeRect, 11);
                using var badgeFill = new SolidBrush(selected ? WindowTheme.Accent : WindowTheme.Blend(WindowTheme.Surface, WindowTheme.Border, 0.45));
                g.FillPath(badgeFill, badgePath);
                WindowTheme.DrawText(g, badgeText, UiScale.PixelFont(11, FontStyle.Bold), badgeRect,
                    selected ? Color.White : WindowTheme.Secondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                if (compactRow)
                {
                    var previewBox = new Rectangle(rect.Left + 14, rect.Top + (rect.Height - 38) / 2, 72, 38);
                    var pillBox = new Rectangle(previewBox.Left, previewBox.Top + 9, 36, 20);
                    IndicatorPreview.Draw(g, pillBox, _appearance with { IndicatorShape = IndicatorShape.Pill, IndicatorVisual = IndicatorVisual.Classic });
                    var breadBox = new Rectangle(pillBox.Right + 6, previewBox.Top + 3, 30, 30);
                    var themeMascot = AppearancePresets.Themes.FirstOrDefault(preset => preset.Matches(_appearance))?.Name;
                    AppBrand.DrawQualityBread(g, breadBox, RecordingQuality.Qhd, themeMascot);

                    var textLeft = previewBox.Right + 12;
                    var textRight = badgeRect.Left - 8;
                    var textWidth = Math.Max(40, textRight - textLeft);
                    WindowTheme.DrawText(g, title, _featureTitle, new Rectangle(textLeft, rect.Top + 10, textWidth, 22),
                        WindowTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    WindowTheme.DrawText(g, copy, Font, new Rectangle(textLeft, rect.Top + 33, textWidth, 24),
                        WindowTheme.Secondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                }
                else
                {
                    var previewCenter = rect.Left + rect.Width / 2;
                    if (choice == OverlayChoice.ScreenUi)
                    {
                        var pillRect = new Rectangle(previewCenter - 44, rect.Top + 26, 88, 30);
                        IndicatorPreview.Draw(g, pillRect, _appearance with { IndicatorShape = IndicatorShape.Pill, IndicatorVisual = IndicatorVisual.Classic });
                    }
                    else
                    {
                        var breadRect = new Rectangle(previewCenter - 32, rect.Top + 14, 64, 64);
                        var themeMascot = AppearancePresets.Themes.FirstOrDefault(preset => preset.Matches(_appearance))?.Name;
                        AppBrand.DrawQualityBread(g, breadRect, RecordingQuality.Qhd, themeMascot);
                    }
                    var titleRect = new Rectangle(rect.Left + 14, rect.Top + 86, rect.Width - 28, 24);
                    var copyRect = new Rectangle(rect.Left + 14, rect.Top + 112, rect.Width - 28, Math.Max(28, rect.Bottom - (rect.Top + 118)));
                    WindowTheme.DrawText(g, title, _featureTitle, titleRect, WindowTheme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    WindowTheme.DrawText(g, copy, Font, copyRect, WindowTheme.Secondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
                }
            };
            _overlayOptions.Add(button);
            return button;
        }

        cards.Controls.Add(OptionButton(
            "SetupOverlayScreen", "Screen UI recording indicator", OverlayChoice.ScreenUi,
            "Screen UI", "Sleek floating recording indicator with status & audio waveform.",
            174, new Padding(0, 0, 8, 0), compactRow: false), 0, 0);
        cards.Controls.Add(OptionButton(
            "SetupOverlayPet", "Pet UI Bread Pet companion", OverlayChoice.PetUi,
            "Pet UI", "Interactive Bread Pet on your desktop with quick hover controls.",
            174, new Padding(8, 0, 0, 0), compactRow: false), 1, 0);

        var both = OptionButton(
            "SetupOverlayBoth", "Use both Screen UI and Pet UI", OverlayChoice.Both,
            "Use both (Screen UI + Pet UI)", "Keep the Screen UI indicator and Bread Pet active together.",
            66, Padding.Empty, compactRow: true);

        container.Controls.Add(cards, 0, 0);
        container.Controls.Add(both, 0, 1);
        return container;
    }

    private void BuildOverlayStyleGroups(FormSection page)
    {
        _overlayStyleRefresh.Clear();

        _setupIndicatorGroup = new GlassPanel { Name = "SetupStyleIndicators", Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 4, 0, 10) };
        var indHeading = new GlassLabel { Text = "Screen UI indicator style", Font = _featureTitle, Dock = DockStyle.Top, Height = 24, ForeColor = WindowTheme.Text };
        var indFlow = new GlassFlow { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty };
        var visualIndex = 0;
        foreach (var preset in IndicatorStylePreset.All)
        {
            var button = new IndicatorPresetButton(preset.Name, preset.Apply, preset.Matches)
            {
                Name = "SetupIndicatorStyle" + visualIndex++, Text = preset.Name,
                AccessibleName = preset.Name + " indicator style", AccessibleRole = AccessibleRole.RadioButton,
                Size = new Size(134, 68), Margin = new Padding(0, 4, 8, 6), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderSize = 0;
            button.Click += (_, _) =>
            {
                _appearance = preset.Apply(_appearance) with { IndicatorVisible = _overlayChoice is OverlayChoice.ScreenUi or OverlayChoice.Both };
                foreach (var refresh in _overlayStyleRefresh) refresh();
                foreach (var opt in _overlayOptions) opt.Invalidate();
                PersistDraft();
            };
            _overlayStyleRefresh.Add(() => button.Set(_appearance));
            indFlow.Controls.Add(button);
        }
        _setupIndicatorGroup.Controls.Add(indFlow);
        _setupIndicatorGroup.Controls.Add(indHeading);

        _setupPetGroup = new GlassPanel { Name = "SetupStylePets", Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 4, 0, 6) };
        var petHeading = new GlassLabel { Text = "Desktop pet style", Font = _featureTitle, Dock = DockStyle.Top, Height = 24, ForeColor = WindowTheme.Text };
        var petFlow = new GlassFlow { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty };
        foreach (var pet in DesktopPetCatalog.All)
        {
            var hovered = false;
            var card = new Button
            {
                Name = "SetupPetStyle_" + pet.Id.Replace(" ", ""), Text = pet.Name,
                AccessibleName = pet.Name + " desktop pet", AccessibleRole = AccessibleRole.RadioButton,
                Size = new Size(110, 78), Margin = new Padding(0, 4, 8, 6), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand
            };
            card.FlatAppearance.BorderSize = 0;
            card.MouseEnter += (_, _) => { hovered = true; card.Invalidate(); };
            card.MouseLeave += (_, _) => { hovered = false; card.Invalidate(); };
            card.Click += (_, _) =>
            {
                _companion = _companion with { Pet = pet.Id };
                foreach (var refresh in _overlayStyleRefresh) refresh();
                PersistDraft();
            };
            card.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                WindowTheme.PaintCanvas(g, card, BackColor);
                var selected = string.Equals(_companion.Pet, pet.Id, StringComparison.OrdinalIgnoreCase);
                var rect = new Rectangle(1, 1, card.Width - 3, card.Height - 3);
                using var path = WindowTheme.Round(rect, 11);
                var fillColor = selected
                    ? WindowTheme.Blend(WindowTheme.Surface, WindowTheme.Accent, 0.14)
                    : hovered ? WindowTheme.Blend(WindowTheme.Surface, WindowTheme.Accent, 0.06) : WindowTheme.Surface;
                using var fill = new SolidBrush(fillColor);
                using var border = new Pen(selected ? WindowTheme.AccentSelected : hovered || card.Focused ? WindowTheme.Accent : WindowTheme.Border, selected ? 2f : 1f);
                g.FillPath(fill, path);
                g.DrawPath(border, path);

                var mascotRect = new Rectangle((card.Width - 42) / 2, 6, 42, 42);
                var previewName = DesktopPetCatalog.MascotPreviewName(pet.Id, _appearance);
                AppBrand.DrawQualityBread(g, mascotRect, RecordingQuality.Qhd, previewName);

                var nameRect = new Rectangle(4, 50, card.Width - 8, 22);
                WindowTheme.DrawText(g, pet.Name, UiScale.PixelFont(11, selected ? FontStyle.Bold : FontStyle.Regular), nameRect,
                    selected ? WindowTheme.Accent : WindowTheme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };
            _overlayStyleRefresh.Add(() => card.Invalidate());
            petFlow.Controls.Add(card);
        }
        _setupPetGroup.Controls.Add(petFlow);
        _setupPetGroup.Controls.Add(petHeading);

        page.Full(_setupIndicatorGroup);
        page.Full(_setupPetGroup);
    }

    private void SyncOverlayStyleStep()
    {
        if (_setupIndicatorGroup is null || _setupPetGroup is null) return;
        _setupIndicatorGroup.Visible = _overlayChoice is OverlayChoice.ScreenUi or OverlayChoice.Both;
        _setupPetGroup.Visible = _overlayChoice is OverlayChoice.PetUi or OverlayChoice.Both;
        if (_overlayStyleTitle is not null)
        {
            _overlayStyleTitle.Text = _overlayChoice switch
            {
                OverlayChoice.ScreenUi => "Choose your Screen UI",
                OverlayChoice.PetUi => "Choose your Desktop Pet",
                _ => "Choose your Screen UI & Pet"
            };
        }
        if (_overlayStyleNote is not null)
        {
            _overlayStyleNote.Text = _overlayChoice switch
            {
                OverlayChoice.ScreenUi => "Pick a Screen UI indicator style. You can customise colours and position anytime in Customisation → Indicator & Pets.",
                OverlayChoice.PetUi => "Pick which Bread Pet theme lives on your desktop. Every pet shares the same smooth animations and quick controls.",
                _ => "Pick both your Screen UI indicator style and your Desktop Pet theme below."
            };
        }
        foreach (var refresh in _overlayStyleRefresh) refresh();
    }

    private void SelectOverlay(OverlayChoice choice)
    {
        _overlayChoice = choice;
        _appearance = _appearance with { IndicatorVisible = choice is OverlayChoice.ScreenUi or OverlayChoice.Both };
        _companion = _companion with { Enabled = choice is OverlayChoice.PetUi or OverlayChoice.Both };
        foreach (var option in _overlayOptions) option.Invalidate();
        SyncOverlayStyleStep();
        UpdateVisuals();
        PersistDraft();
    }

    private static readonly (string Title, string Detail, string Glyph)[] Illustrations =
    [
        ("Bread Clip", "Capture, edit and share\nyour best moments.", ""),
        ("Personalise", "Pick a look that\nfits your style.", "\uE790"),
        ("Overlay", "Choose your Screen UI\nor Bread Pet companion.", "\uE7FC"),
        ("Overlay style", "Pick your indicator\nand pet look.", "\uE790"),
        ("Displays", "Choose which screens\nto record.", "\uE7F4"),
        ("Recording", "Balance video quality\nand file size.", "\uE714"),
        ("Frame rate", "Smoother motion for\nfast-paced moments.", "\uE9D9"),
        ("Replay", "Choose how much of\nthe past to keep.", "\uE72C"),
        ("Audio", "Add your voice\nto your clips.", "\uE1D6"),
        ("Shortcut", "Save a replay with\na key press.", "\uE765"),
        ("Storage", "Choose where your\nclips are saved.", "\uE8B7"),
        ("All set!", "Bread Clip is ready to capture\nyour next moment.", "\uE73E")
    ];

    private void PaintIllustration(Graphics graphics, Rectangle bounds)
    {
        graphics.Clear(WindowTheme.Background);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var divider = new Pen(WindowTheme.Border);
        graphics.DrawLine(divider, bounds.Right - 1, 0, bounds.Right - 1, bounds.Height);
        var guide = Illustrations[_step];
        var center = bounds.Width / 2;
        var top = Math.Max(14, (bounds.Height - 282) / 2);
        var iconSize = Math.Min(100, bounds.Width - 28);
        void PaintCard(int step, double opacity, int offset)
        {
            var iconGlyph = Illustrations[step].Glyph;
            if (iconGlyph.Length == 0 || opacity <= 0) return;
            var alpha = (int)Math.Round(opacity * 255);
            var ink = Color.FromArgb(alpha, WindowTheme.Accent);
            var plate = new Rectangle(center - iconSize / 2, top + offset, iconSize, 79);
            using var fill = new SolidBrush(Color.FromArgb(alpha, WindowTheme.Blend(WindowTheme.Surface, WindowTheme.Accent, .10)));
            using var edge = new Pen(Color.FromArgb(alpha, WindowTheme.Blend(WindowTheme.Border, WindowTheme.Accent, .55)), 1.4f);
            void Plate(Rectangle area)
            {
                using var outline = WindowTheme.Round(area, 13);
                graphics.FillPath(fill, outline);
                graphics.DrawPath(edge, outline);
            }
            if (step is 1 or DisplayStep)
            {
                var back = Rectangle.Inflate(plate, -4, -4);
                back.Offset(-12, -8);
                Plate(back);
                plate.Offset(10, 5);
            }
            if (step == ShortcutStep)
            {
                var left = new Rectangle(plate.Left, plate.Top, plate.Width / 2 - 3, 51);
                var right = new Rectangle(left.Right + 6, left.Top, left.Width, left.Height);
                Plate(left); Plate(right);
                var keys = _binding.Name.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                WindowTheme.DrawText(graphics, keys.Length > 1 ? keys[0] : "Key", _railCopy, left, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                WindowTheme.DrawText(graphics, keys.LastOrDefault() ?? "S", _railCopy, right, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            else
            {
                Plate(plate);
                var icon = new Rectangle(plate.Left + (plate.Width - 45) / 2, plate.Top + 7, 45, 45);
                if (step == FrameRateStep)
                    WindowTheme.DrawText(graphics, "FPS", _railTitle, icon, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                else AppIcons.Draw(graphics, iconGlyph, icon, ink);
            }
        }
        if (_illustrationBlend < 1) PaintCard(_previousIllustrationStep, 1 - _illustrationBlend, (int)(-9 * _illustrationBlend));
        PaintCard(_step, _illustrationBlend, (int)(15 * (1 - _illustrationBlend)));
        var mascotSize = Math.Min(106, bounds.Width - 22);
        var mascot = new Rectangle(center - mascotSize / 2, top + 51, mascotSize, mascotSize);
        using var platform = new SolidBrush(Color.FromArgb(30, WindowTheme.Accent));
        if (_step == 0)
        {
            var half = mascotSize / 2 + 8;
            var y = mascot.Bottom - 8;
            Point[] diamond = [new(center - half, y), new(center, y - 15), new(center + half, y), new(center, y + 15)];
            graphics.FillPolygon(platform, diamond);
            using var accent = new Pen(Color.FromArgb(115, WindowTheme.Accent), 1.2f);
            graphics.DrawPolygon(accent, diamond);
        }
        else graphics.FillEllipse(platform, center - mascotSize / 2, mascot.Bottom - 10, mascotSize, 17);
        var themeMascot = AppearancePresets.Themes.FirstOrDefault(preset => preset.Matches(_appearance))?.Name;
        AppBrand.DrawQualityBread(graphics, mascot, RecordingQuality.Qhd, themeMascot);
        WindowTheme.DrawText(graphics, guide.Title, _railTitle, new Rectangle(4, top + 173, bounds.Width - 8, 34),
            WindowTheme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        WindowTheme.DrawText(graphics, guide.Detail, _railCopy, new Rectangle(4, top + 210, bounds.Width - 8, 58),
            WindowTheme.Secondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
    }

    private void PaintProgress(Graphics graphics, Rectangle bounds)
    {
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        const int gap = 5;
        var width = Math.Min(40, (bounds.Width - 9 * gap) / 10f);
        if (width < 2) return;
        for (var i = 0; i < 10; i++)
        {
            using var path = WindowTheme.Round(new RectangleF(i * (width + gap), bounds.Height / 2f - 3, width, 6), 3);
            using var paint = new SolidBrush(WindowTheme.Blend(WindowTheme.ProgressTrack, WindowTheme.Accent, Math.Clamp(_progressStep - i, 0, 1)));
            graphics.FillPath(paint, path);
        }
    }

    private ControlFace Feature(string glyph, string title, string copy) => new((graphics, bounds) =>
    {
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var path = WindowTheme.Round(Rectangle.Inflate(bounds, -1, -1), 10);
        using var fill = new SolidBrush(WindowTheme.Surface);
        using var rule = new Pen(WindowTheme.Border);
        graphics.FillPath(fill, path);
        graphics.DrawPath(rule, path);
        AppIcons.Draw(graphics, glyph, new Rectangle(14, 17, 26, 26), WindowTheme.Accent);
        WindowTheme.DrawText(graphics, title, _featureTitle, new Rectangle(53, 9, bounds.Width - 62, 20),
            WindowTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        WindowTheme.DrawText(graphics, copy, Font, new Rectangle(53, 31, bounds.Width - 62, 20),
            WindowTheme.Secondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }) { Height = 60, Margin = new Padding(0, 3, 0, 4), AccessibleName = title + ". " + copy, AccessibleRole = AccessibleRole.StaticText };

    private void UpdateVisuals()
    {
        var seconds = (int)_duration.Value;
        var rate = _fps.SelectedItem is int selected ? selected : 30;
        var quality = _quality.SelectedItem is RecordingQuality preset ? preset : RecordingQuality.Balanced;
        var estimate = RecorderWindow.EstimatedReplayBytes(quality, rate, seconds, _mic.Checked ? 2 : 1);
        var screens = Math.Max(1, _monitors.SelectedDisplays.Length);
        _estimate.Text = $"{estimate / 1_000_000d:N0} MB per clip · {estimate * screens / 1_000_000d:N0} MB across {screens} {(screens == 1 ? "display" : "displays")}";
        var totalMb = estimate * screens / 1_000_000d;
        var scaleMb = Math.Max(100, Math.Ceiling(totalMb / 100) * 100);
        _finalEstimate.Text = $"Estimated file size · {totalMb:N0} MB per save · {scaleMb:N0} MB scale";
        _finalSizeBar.Value = (int)Math.Round(totalMb / scaleMb * 100);
        _summary["Quality"].Text = quality.Label();
        _summary["Frame rate"].Text = $"{rate} FPS";
        _summary["Replay length"].Text = ReplayDuration.Label(seconds);
        _summary["Displays"].Text = $"{_monitors.SelectedDisplays.Length} selected";
        _summary["Microphone"].Text = _mic.Checked ? (_input.SelectedItem?.ToString() ?? "On") : "Off";
        _summary["Save shortcut"].Text = _binding.Name;
        _summary["Theme"].Text = AppearancePresets.Themes.FirstOrDefault(preset => preset.Matches(_appearance))?.Name ?? "Custom";
        _summary["Clips folder"].Text = Path.GetFileName(Path.TrimEndingDirectorySeparator(_folder.Text)) is { Length: > 0 } name ? name : _folder.Text;
        _summary["Clips folder"].AccessibleDescription = _folder.Text;
        try
        {
            var root = Path.GetPathRoot(_folder.Text);
            var drive = root is null ? null : new DriveInfo(root);
            var free = drive?.AvailableFreeSpace ?? 0;
            var capacity = drive?.TotalSize ?? 0;
            _disk.Text = drive is null ? "" : $"{free / 1_000_000_000d:N1} GB free · about {estimate * screens / 1_000_000d:N0} MB per save";
            _driveUsage.Value = capacity > 0 ? (int)Math.Round(100 * (1 - free / (double)capacity)) : 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _disk.Text = "Free space will be checked when the folder is available.";
            _driveUsage.Value = 0;
        }
    }

    private string? _draftInput;
    private string[]? _draftDisplays;
    private void RestoreDraft()
    {
        if (Reviewing || FirstRunState.LoadDraft(_directory) is not { } draft) return;
        _step = draft.FlowVersion >= 4 ? Math.Clamp(draft.Step, 0, ReadyStep)
            : draft.FlowVersion == 3 ? Math.Clamp(draft.Step >= 3 ? draft.Step + 1 : draft.Step, 0, ReadyStep)
            : draft.FlowVersion == 2 ? Math.Clamp(draft.Step >= 2 ? draft.Step + 2 : draft.Step, 0, ReadyStep)
            : draft.Redesigned ? Math.Clamp(draft.Step >= 2 ? draft.Step + 1 : draft.Step, 0, ReadyStep)
            : draft.Step switch { 1 => DisplayStep, 2 => MicStep, 3 => DisplayStep, 4 => StorageStep, 5 => ReadyStep, _ => 0 };
        _draftDisplays = draft.Displays;
        if (AppearancePresets.Themes.FirstOrDefault(theme => theme.Name == draft.Theme) is { } preset) _appearance = preset.Apply(_appearance);
        if (Enum.IsDefined((RecordingQuality)draft.Quality)) _quality.SelectedItem = (RecordingQuality)draft.Quality;
        if (_display.Items.OfType<Display>().FirstOrDefault(display => display.Name == draft.Display) is { } display)
            _display.SelectedItem = display;
        UpdateFps();
        _fps.SelectedItem = _fps.Items.OfType<int>().LastOrDefault(rate => rate <= draft.Fps, 30);
        _duration.Value = Math.Clamp(draft.Seconds, 1, ReplayDuration.MaximumSeconds);
        _mic.Checked = draft.Microphone; _draftInput = draft.Input;
        if (!string.IsNullOrWhiteSpace(draft.Folder) && Path.IsPathFullyQualified(draft.Folder)) _folder.Text = draft.Folder;
        try { _binding = new ReplayShortcut(draft.Key, draft.Modifiers).Validate(); _shortcut.Text = _binding.Name; }
        catch (ArgumentException) { }
        _start.Checked = draft.Record;
        _windowsStart.Checked = draft.StartWithWindows ?? true;
    }

    private void PersistDraft()
    {
        if (Reviewing || _completed) return;
        try
        {
            FirstRunState.SaveDraft(_directory, new(_step, _monitors.SelectedDisplays.FirstOrDefault()?.Name,
                (int)(_quality.SelectedItem as RecordingQuality? ?? RecordingQuality.Balanced), _fps.SelectedItem as int? ?? 30,
                (int)_duration.Value, _mic.Checked, (_input.SelectedItem as AudioInputDevice)?.Id ?? _draftInput, _folder.Text,
                _binding.Key, _binding.Modifiers, _start.Checked, _monitors.SelectedDisplays.Select(display => display.Name).ToArray(),
                AppearancePresets.Themes.FirstOrDefault(theme => theme.Matches(_appearance))?.Name, Redesigned: true, FlowVersion: 4, StartWithWindows: _windowsStart.Checked));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { _error.Text = "Setup progress could not be saved. " + error.Message; }
    }

    private void Skip()
    {
        if (_committing) return;
        try
        {
            if (!File.Exists(_preferences))
                RecorderPreferences.Save(_preferences, 30, captureMicrophone: false, quality: RecordingQuality.Balanced);
            _appearance.Save(_directory);
            FirstRunState.Complete(_directory, false, tourPending: true);
            WantsTour = true;
            _completed = true;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { _error.Text = error.Message; }
    }

    private void LoadChoices()
    {
        var log = new JsonLog(TextWriter.Null);
        try { foreach (var display in Displays.Enumerate()) _display.Items.Add(display); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or NotSupportedException)
        { _checks.Text = "Windows display capture is unavailable. You can still open Clips."; }
        _display.Format += (_, args) => { if (args.ListItem is Display display) args.Value = $"{display.Name.Replace("\\\\.\\", "")} · {display.Width}×{display.Height}"; };
        var preferred = RecorderPreferences.LoadDisplayName(_preferences, log);
        _display.SelectedItem = _display.Items.Cast<Display>().FirstOrDefault(display => display.Name == preferred) ?? _display.Items.Cast<Display>().FirstOrDefault(display => display.IsPrimary) ?? _display.Items.Cast<Display>().FirstOrDefault();
        foreach (var quality in Enum.GetValues<RecordingQuality>()) _quality.Items.Add(quality);
        _quality.Format += (_, args) => { if (args.ListItem is RecordingQuality quality) args.Value = quality.Label(); };
        _quality.SelectedItem = File.Exists(_preferences) ? RecorderPreferences.LoadQuality(_preferences, log) : RecordingQuality.Balanced;
        UpdateFps();
        _duration.Value = RecorderPreferences.LoadReplaySeconds(_preferences, log);
        var preferredRate = File.Exists(_preferences) ? RecorderPreferences.LoadFrameRate(_preferences, log) : 30;
        _fps.SelectedItem = _fps.Items.OfType<int>().LastOrDefault(rate => rate <= preferredRate, 30);
        _mic.Checked = File.Exists(_preferences) && RecorderPreferences.LoadMicrophone(_preferences, log);
        _folder.Text = RecorderPreferences.LoadClipsDirectory(_preferences, log) ?? Path.Combine(_directory, "Clips");
        _input.Enabled = (_audio?.Inputs.Count ?? 0) > 1;
        _start.Checked = Reviewing ? FirstRunState.RecordOnLaunch(_directory) : true;
        _windowsStart.Checked = !Reviewing || WindowsStartup.IsEnabled(_directory);

    }
    private void UpdateFps()
    {
        var selected = _fps.SelectedItem as int? ?? 30; _fps.Items.Clear();
        if (_quality.SelectedItem is not RecordingQuality quality) return;
        var targets = _monitors?.SelectedDisplays ?? _display.Items.Cast<Display>().Where(display => display == _display.SelectedItem as Display).ToArray();
        var hz = targets.Where(display => display.RefreshRate > 1).Select(display => display.RefreshRate).DefaultIfEmpty(0).Min();
        foreach (var rate in VideoFrameRate.Presets.Where(rate => rate <= quality.MaximumFrameRate() && (rate == 30 || hz <= 1 || rate - 1 <= hz))) _fps.Items.Add(rate);
        _fps.SelectedItem = _fps.Items.OfType<int>().LastOrDefault(rate => rate <= selected, 30);
    }
    private void ShowInitialStep() { _pages[_step].Visible = true; _pages[_step].BringToFront(); UpdateVisuals(); UpdateActions(); }
    private async Task ShowStepAsync(int step)
    {
        if (_working) return;
        _working = true; UpdateActions();
        try
        {
            var version = _motion.Prepare(_body, backwards: step < _step);
            if (!await _motion.WaitForExitAsync(version)) return;
            _previousIllustrationStep = _step;
            _step = step;
            _illustrationMotion.Start(220, progress => { _illustrationBlend = progress; _illustration.Invalidate(); },
                easing: MotionTokens.InspectorEase, interactive: true);
            foreach (var page in _pages) page.Visible = page == _pages[step]; _pages[step].BringToFront();
            RefreshMicrophonePreview();
            UpdateVisuals();
            PersistDraft();
            await _motion.RevealAsync(_body, version);
        }
        finally { _working = false; if (!IsDisposed) UpdateActions(); }
        if (IsDisposed || _cancel.IsCancellationRequested) return;
        await ActivateStepAsync();
    }

    private async Task ActivateStepAsync()
    {
        if (_step == MicStep)
        {
            await LoadAudioAsync();
            if (!IsDisposed && _step == MicStep && _microphonePreview is null) RefreshMicrophonePreview();
        }
        if (!IsDisposed && _step == ReadyStep && !Reviewing && _report is null) await CheckAsync();
    }

    private async Task LoadAudioAsync()
    {
        if (_audio is not null) return;
        try
        {
            _audio = await Task.Run(AudioDevices.Enumerate);
            if (IsDisposed || _cancel.IsCancellationRequested) return;
            var includeMic = _mic.Checked;
            var id = _draftInput ?? RecorderPreferences.LoadMicrophoneDevice(_preferences, new JsonLog(TextWriter.Null));
            _input.Items.Add("No microphone");
            if (_audio.Inputs.Count > 1) _input.Items.AddRange(_audio.Inputs.Cast<object>().ToArray());
            _input.SelectedItem = includeMic && _audio.Inputs.Count > 1
                ? _audio.Inputs.FirstOrDefault(input => input.Id == id) ?? _audio.Inputs[0]
                : "No microphone";
            _input.Enabled = _audio.Inputs.Count > 1;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            if (IsDisposed) return;
            _mic.Checked = false;
            _mic.Enabled = false;
            _error.Text = "Audio devices are unavailable. You can continue with the microphone off.";
        }
    }
    private async Task CheckAsync()
    {
        if (_working) return;
        _working = true; _checks.Text = "Checking Windows, capture and GPU video encoding…"; UpdateActions();
        try
        {
            _probe = CheckCoreAsync(); await _probe;
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            if (!IsDisposed)
            {
                _report = new(false, "", "", [new("Compatibility", false, error.Message)]);
                _checks.Text = "Could not verify recording. Retry the check or continue to Clips.";
                _start.Checked = _start.Enabled = false;
            }
        }
        finally { if (!IsDisposed) { _working = false; UpdateActions(); } }
        async Task CheckCoreAsync()
        {
            var report = await SystemCompatibility.CheckAsync(_cancel.Token); if (IsDisposed) return;
            _report = report;
            _checks.Text = report.CanRecord
                ? $"Capture and encoding available · {report.Gpu}"
                : string.Join("\n", report.Checks.Where(item => !item.Passed).Select(item => item.Detail));
            if (!report.CanRecord) { _start.Checked = false; _start.Enabled = false; _error.Text = "Recording is unavailable. You can still finish setup and open the library."; }
            else { _start.Enabled = true; _error.Text = ""; }
        }
    }
    private async Task NextAsync()
    {
        if (_working) return;
        _error.Text = "";
        if (_step < _pages.Length - 1) { await ShowStepAsync(_step+1); return; }

        _committing = true;
        _working = true; UpdateActions();
        try
        {
            // Closing during asynchronous validation must never complete setup.
            var token = _cancel.Token;
            var displays = _monitors.SelectedDisplays;
            var display = displays.FirstOrDefault();
            var connected = _start.Checked ? Displays.Enumerate().Select(current => current.Name).ToHashSet(StringComparer.OrdinalIgnoreCase) : null;
            if (connected is not null && (display is null || !displays.All(target => connected.Contains(target.Name))))
                throw new InvalidOperationException("The selected display is unavailable. Reconnect it, choose another on the Displays step, or continue with recording off.");
            var chosenFolder = _folder.Text;
            if (_audio is null && _mic.Checked) await LoadAudioAsync();
            token.ThrowIfCancellationRequested();
            var inputId = (_input.SelectedItem as AudioInputDevice)?.Id;
            var folder = await Task.Run(() => ClipStorage.Prepare(chosenFolder));
            token.ThrowIfCancellationRequested();
            await _microphoneTask;
            if (_mic.Checked) { if (_audio is null || _audio.Inputs.Count <= 1) throw new IOException("No microphone is connected. Turn microphone recording off or connect one.");
                await Task.Run(() => AudioDevices.ValidateCaptureAvailable(inputId)); }
            token.ThrowIfCancellationRequested();
            if (_context is null)
            using (var binding = new GlobalHotkeys(new JsonLog(TextWriter.Null), _binding))
                if (!binding.RegisteredDurations.Contains(30)) throw new InvalidOperationException("That shortcut is already in use. Go back and choose another combination.");
            if (!Reviewing && _start.Checked && _report?.CanRecord != true) throw new InvalidOperationException("Finish the compatibility check before recording.");
            var fps = (int)_fps.SelectedItem!;
            var quality = (RecordingQuality)_quality.SelectedItem!;
            var seconds = (int)_duration.Value;
            if (_context is { } context)
            {
                if (display is not null && !await context.ApplySetupCaptureAsync(displays, fps, quality, _mic.Checked, inputId, this))
                    throw new InvalidOperationException("Recording defaults weren’t applied.");
                if (context.Shortcut != _binding && !await context.ChangeShortcutAsync(_binding))
                    throw new InvalidOperationException("That shortcut is unavailable. Choose another combination.");
                if (!string.Equals(context.ClipsDirectory, folder, StringComparison.OrdinalIgnoreCase) &&
                    !await context.ChangeClipsDirectoryAsync(folder))
                    throw new InvalidOperationException("The clips folder couldn’t be changed.");
                if (context.ReplaySeconds != seconds) context.SetReplaySeconds(seconds);
                if (context.RecordOnLaunch != _start.Checked) context.SetRecordOnLaunch(_start.Checked);
                CommitWindowsStartup();
                if (context.Appearance != _appearance)
                {
                    WindowTheme.Configure(context.Appearance, refresh: false);
                    context.SetAppearance(_appearance);
                }
                if (context.CompanionPreferences != _companion)
                    context.SetCompanionPreferences(_companion);
            }
            else
            {
                RecorderPreferences.Save(_preferences, fps, _mic.Checked, quality: quality,
                    microphoneDeviceId: inputId, updateMicrophoneDevice: true, shortcut: _binding, clipsDirectory: folder,
                    displayName: display?.Name, displayNames: displays.Length == 0 ? null : displays.Select(target => target.Name).ToArray(),
                    replaySeconds: seconds);
                _appearance.Save(_directory);
                _companion.Save(_directory);
                CommitWindowsStartup();
                FirstRunState.Complete(_directory, _start.Checked, tourPending: true);
                WantsTour = true;
            }
            _completed = true;
            DialogResult = DialogResult.OK; Close();
        }
        catch (OperationCanceledException) { }
        catch (Exception error) { if (!IsDisposed) _error.Text = error.Message; }
        finally { _committing = false; if (!IsDisposed) { _working = false; UpdateActions(); } }
    }
    private void CommitWindowsStartup()
    {
        if (_windowsStart.Checked != WindowsStartup.IsEnabled(_directory))
            WindowsStartup.SetEnabled(_windowsStart.Checked, _directory);
    }

    private void UpdateActions()
    {
        var target = _step + 1;
        _stepLabel.Text = $"Setup · {target} of {_pages.Length}";
        _progress.AccessibleName = _stepLabel.Text;
        if (_progressTarget != target)
        {
            var from = _progressTarget == 0 ? target : _progressStep;
            _progressTarget = target;
            _progressMotion.Start(150, t => { _progressStep = from + (target - from) * t; _progress.Invalidate(); });
            _illustration.Invalidate();
        }
        _back.Visible = _step > 0;
        _back.Enabled = _next.Enabled = _retry.Enabled = !_working;
        _next.Text = _step == ReadyStep ? "Save setup" : "Next";
        var glyph = _step == ReadyStep ? "\uE73E" : "\uE72A";
        if (_next.Glyph != glyph) _next.WithIcon(glyph);
        if (_step == DisplayStep && _display.Items.Count > 0 && _monitors.SelectedDisplays.Length == 0) _next.Enabled = false;
    }
    private bool ShowingMicrophone => _step == MicStep || _reviewEditStep == MicStep;
    private void RefreshMicrophonePreview()
    {
        _microphonePreview?.Cancel();
        _microphonePreview = null;
        Volatile.Write(ref _micPeak, 0);
        _levels.RefreshActivity();
        if (!ShowingMicrophone || _input.SelectedItem is not AudioInputDevice device) return;
        _error.Text = "";
        var preview = CancellationTokenSource.CreateLinkedTokenSource(_cancel.Token);
        _microphonePreview = preview;
        _microphoneTask = MonitorAsync(_microphoneTask, device.Id, preview);
    }

    private async Task MonitorAsync(Task previous, string? id, CancellationTokenSource preview)
    {
        try
        {
            await previous;
            await Task.Run(() => AudioDevices.MonitorMicrophoneAsync(id, level =>
            {
                if (!preview.IsCancellationRequested) Volatile.Write(ref _micPeak, level);
            }, preview.Token), preview.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is IOException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            if (!IsDisposed && !preview.IsCancellationRequested)
                _error.Text = "Microphone levels are unavailable. Check Windows sound settings or pick another input.";
        }
        finally
        {
            if (_microphonePreview == preview) { _microphonePreview = null; Volatile.Write(ref _micPeak, 0); }
            preview.Dispose();
        }
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == RecorderWindow.ShowWindowMessage) { if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Show(); Activate(); return; }
        base.WndProc(ref message);
    }
    protected override void OnHandleCreated(EventArgs args) { base.OnHandleCreated(args); WindowTheme.DarkTitleBar(this); }
    protected override void Dispose(bool disposing)
    { if (disposing && !IsDisposed) { _editPopup?.Close(); _editPopup?.Dispose(); _cancel.Cancel(); _motion.Dispose(); _brand.Dispose(); _pageTitle.Dispose(); _railTitle.Dispose(); _railCopy.Dispose(); _featureTitle.Dispose(); _progressMotion.Dispose(); _illustrationMotion.Dispose(); _summaryValue.Dispose(); _cancel.Dispose(); } base.Dispose(disposing); }
}
