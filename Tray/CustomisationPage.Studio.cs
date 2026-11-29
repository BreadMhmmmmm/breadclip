namespace InstantReplay.Tray;

internal sealed class CustomisationPage : GlassPanel
{
    private readonly TrayApplicationContext _context;
    private readonly PreferencePages _preferences = new("Customisation");
    private readonly IndicatorPlacement _placement = new();
    private readonly HomeLayoutDiagram _home = new();
    private readonly ThemePresetPicker _presets = new();
    private readonly List<Action<AppearancePreferences>> _reload = [];
    private readonly GlassLabel _feedback = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Text = "Changes save automatically. Recording keeps running." };
    private readonly CancellationTokenSource _cancel = new();
    private HomeWidget _selectedHome;
    private bool _sync;
    private (AppTheme, int, bool, int)? _themeSignature;
    internal event Action? ArrangeRequested;
    internal int SelectedSection => _preferences.Selected;
    internal Task SectionTransition => _preferences.Transition;
    internal CustomisationPage(TrayApplicationContext context)
    {
        _context = context; Name = "CustomisationPage"; Dock = DockStyle.Fill; Visible = false;
        var footer = new GlassPanel { Dock = DockStyle.Bottom, Height = 54, Padding = new Padding(0, 8, 0, 0) };
        var reset = new RoundedButton("Reset customisation") { Name = "ResetAppearance", Dock = DockStyle.Right, Width = 200 };
        reset.Click += (_, _) => Apply(new()); footer.Controls.Add(_feedback); footer.Controls.Add(reset);
        Controls.Add(_preferences); Controls.Add(footer);
        BuildAppearance(); BuildIndicator(); BuildHome(); BuildSounds();
        Reload();
        VisibleChanged += (_, _) => { if (Visible) Reload(); else { _context.PreviewIndicator(_context.Appearance); } };
    }
    private void Section(int index, params Control[] sections)
    { var names=new[]{"Appearance","Indicator","Home layout","Sounds"};var glyphs=new[]{"\uE790","\uE714","\uE80F","\uE767"};_preferences.AddPage(names[index],glyphs[index],sections); }
    internal Task ShowSectionAsync(int index) => _preferences.ShowAsync(index);
    private void BuildAppearance()
    {
        var looks = new FormSection("Choose your atmosphere", "\uE790"); looks.Note("Paper, sea glass or late-night espresso. Each palette keeps Bread Clip's controls and rhythm, with its own surfaces and accent tones.");
        looks.Full(_presets); _presets.Selected += preset => Apply(preset.Apply(_context.Appearance));
        var theme = new FormSection("Fine-tune the palette", "\uE713");
        Choice(theme, "Appearance", Enum.GetValues<AppTheme>(), p => p.Theme, (p, value) => p with { Theme = value });
        Colour(theme, "Accent colour", p => p.Accent, (p, value) => p with { Accent = value });
        Toggle(theme, "Use a custom canvas colour", p => p.CustomBackground, (p, value) => p with { CustomBackground = value });
        Colour(theme, "Canvas colour", p => p.Background, (p, value) => p with { Background = value, CustomBackground = true });
        theme.Note("Light mode uses paper cards, a stone sidebar and softer control surfaces. Accent shades adapt for contrast. Turn custom canvas off to return to the theme's default."); var launch = new FormSection("Welcome animation", "\uE768");
        launch.Note("Your mascot pops from the Breadington toaster, then the welcome opens into the app. Windows startup stays quiet in the tray.");
        var preview=new RoundedButton("Preview toaster"){Name="LaunchPreviewToastRise",AutoSize=false,MinimumSize=Size.Empty,Size=new(180,48)}.WithIcon("\uE768");
        preview.Click+=(_,_)=>{using var welcome=new LaunchSplash(target:FindForm());welcome.ShowDialog(FindForm());};
        launch.Full(Row(preview));Toggle(launch,"Show welcome when I open the app",p=>p.LaunchAnimation!=LaunchAnimation.None,(p,on)=>p with{LaunchAnimation=on?LaunchAnimation.ToastRise:LaunchAnimation.None});
        var mascot = new FormSection("Choose your mascot", AppIcons.BreadSlice);
        var picker = new ThemePresetPicker(mascots: true);
        var follow = new RoundedButton("Follow theme");
        var original = new RoundedButton("Original").WithIcon(AppIcons.BreadSlice);
        follow.Click += (_, _) => Apply(_context.Appearance with { Mascot = "Follow theme" });
        original.Click += (_, _) => Apply(_context.Appearance with { Mascot = "Original" });
        picker.Selected += preset => Apply(_context.Appearance with { Mascot = preset.Name });
        mascot.Full(Row(follow, original));
        mascot.Full(picker);
        _reload.Add(value =>
        {
            follow.Emphasized = value.Mascot == "Follow theme";
            original.Emphasized = value.Mascot == "Original";
            picker.SetMascot(value.Mascot);
        });
        var type = new FormSection("Choose your font", AppIcons.Typeface);
        Choice(type, "Interface font", UiFonts.Options, p => p.Typeface, (p, value) => p with { Typeface = value });
        var motion = new FormSection("Interface animations", "\uE768");
        Toggle(motion, "Animate even when Windows turns animations off",
            p => p.EnableAnimationsWhenWindowsDisablesThem,
            (p, value) => p with { EnableAnimationsWhenWindowsDisablesThem = value });
        motion.Note("Bread Clip follows Windows animation effects by default. This option applies to Bread Clip only. Contrast themes still use reduced motion.");
        Section(0, looks, mascot, type, theme, motion, launch);
    }
    private void BuildIndicator()
    {
        var position = new FormSection("Place your recording indicator", "\uE714");
        position.Note("Drag the tab in the display preview. Arrow keys nudge it; Shift moves further. Escape cancels a drag. The live indicator stays click-through.");
        _placement.Height = 240; _placement.Dock = DockStyle.Fill; position.Full(_placement);
        _placement.Preview += _context.PreviewIndicator; _placement.Commit += Apply; _placement.Cancel += () => _context.PreviewIndicator(_context.Appearance);
        var styles = Row(); var names = new[] { "Edge", "Floating", "Vertical", "Focus" };
        for (var i = 0; i < names.Length; i++) { var index = i; var button = new RoundedButton(names[i]); button.Click += (_, _) => Apply(AppearancePresets.Indicator(_context.Appearance, index)); styles.Controls.Add(button); }
        position.Full(styles);
        var recenter = new RoundedButton("Recenter indicator") { Name = "RecenterIndicator", AccessibleDescription = "Return the recording indicator to the top centre of the display. Other appearance choices stay unchanged." }.WithIcon("\uE740");
        recenter.Click += (_, _) => Apply(_context.Appearance with { IndicatorX = .5, IndicatorY = 0 }); position.Full(Row(recenter));
        Toggle(position, "Show on-screen indicator", p => p.IndicatorVisible, (p, value) => p with { IndicatorVisible = value });
        position.Note("Invisible mode hides Bread Clip's overlay; recording and the tray status stay active. Windows can retain its own border when borderless access is unavailable.");
        var visuals = new FormSection("Indicator styles", "\uE714");
        visuals.Note("Choose a look. Position, rotation and visibility stay as you chose them.");
        var visualChoices=Row();var visualIndex=0;
        foreach(var preset in IndicatorStylePreset.All)
        {
            var button=new IndicatorPresetButton(preset.Name,preset.Apply,preset.Matches){Name="IndicatorStyle"+visualIndex++,Text=preset.Name,AccessibleName=preset.Name+" indicator style",AccessibleRole=AccessibleRole.RadioButton,Size=new(180,86),Margin=new(0,0,10,10),FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};
            button.FlatAppearance.BorderSize=0;button.Click+=(_,_)=>Apply(preset.Apply(_context.Appearance));_reload.Add(button.Set);visualChoices.Controls.Add(button);
        }
        visuals.Full(visualChoices);visuals.Note("Invert reverses screen colours beneath the tab and keeps its symbols contrasting.");
        var colours = new FormSection("Indicator colour palettes", "\uE790");
        colours.Note("Pick a ready-made background, waveform and recording dot. Placement, rotation and visibility stay as you chose them.");
        var colourChoices = Row();
        foreach (var preset in IndicatorColourPreset.All)
        {
            var button = new IndicatorColourButton(preset) { Text=preset.Name,AccessibleName=preset.Name+" indicator colours",AccessibleRole=AccessibleRole.RadioButton,Size=new(160,76),Margin=new(0,0,10,10),FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand };
            button.FlatAppearance.BorderSize=0; button.Click+=(_,_)=>Apply(preset.Apply(_context.Appearance)); _reload.Add(button.Set); colourChoices.Controls.Add(button);
        }
        colours.Full(colourChoices);
        var style = new FormSection("Shape & finish", "\uE70F");
        Choice(style, "Shape", Enum.GetValues<IndicatorShape>(), p => p.IndicatorShape, (p, value) => p with { IndicatorShape = value });
        Number(style, "Rotation (°)", -180, 180, p => p.IndicatorRotation, (p, value) => p with { IndicatorRotation = value }, 5);
        Number(style, "Opacity (%)", 20, 100, p => p.IndicatorOpacity, (p, value) => p with { IndicatorOpacity = value });
        Number(style, "Size (%)", 75, 150, p => p.IndicatorScale, (p, value) => p with { IndicatorScale = value });
        Colour(style, "Background", p => p.IndicatorBackground, (p, value) => p with { IndicatorBackground = value });
        Colour(style, "Waveform", p => p.IndicatorAccent, (p, value) => p with { IndicatorAccent = value });
        Colour(style, "Recording dot", p => p.IndicatorStatus, (p, value) => p with { IndicatorStatus = value });
        Toggle(style, "Show audio waveform", p => p.IndicatorWaveform, (p, value) => p with { IndicatorWaveform = value });
        Toggle(style, "Pulse recording dot", p => p.IndicatorPulse, (p, value) => p with { IndicatorPulse = value });
        Toggle(style, "Animate saved-clip notice", p => p.SaveNotice, (p, value) => p with { SaveNotice = value });
        style.Note("Invert follows screen colours at full opacity; choose another style for fixed colours.");
        _reload.Add(p=>{foreach(Control input in style.Rows.Controls)if(input.AccessibleName is "Opacity (%)" or "Background" or "Waveform" or "Recording dot")input.Enabled=p.IndicatorVisual!=IndicatorVisual.Inverted;});
        Section(1, visuals, position, colours, style);
    }
    private void BuildHome()
    {
        var diagram = new FormSection("Design your Home", "\uE80F");
        diagram.Note("Drag a card onto another to swap its place in the layout. The diagram and Home share the same layout rules. Select a card to change its visibility or give it a full row.");
        var modes = Row(new RoundedButton("Desktop"), new RoundedButton("Compact"));
        ((Button)modes.Controls[0]).Click += (_, _) => _home.SetCompact(false); ((Button)modes.Controls[1]).Click += (_, _) => _home.SetCompact(true); diagram.Full(modes);
        _home.Dock = DockStyle.Fill; diagram.Full(_home); _home.Changed += Apply;
        var layouts = Row(); var names = new[] { "Balanced", "Cinema", "Library first", "Control room" };
        for (var i = 0; i < names.Length; i++) { if (i == 1) continue; var index = i; var button = new RoundedButton(names[i]); button.Click += (_, _) => Apply(AppearancePresets.Layout(_context.Appearance, index)); layouts.Controls.Add(button); }
        diagram.Full(layouts);
        var details = new FormSection("Selected widget", "\uE80A");
        var widget = new ModernComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FormattingEnabled = true, Dock = DockStyle.Fill };
        widget.Items.AddRange(Enum.GetValues<HomeWidget>().Where(value=>value!=HomeWidget.Latest).Cast<object>().ToArray()); widget.Format += (_, args) => { if (args.ListItem is HomeWidget value) args.Value = AppearancePreferences.WidgetName(value); };
        var show = new ModernCheckBox { Text = "Show widget", AutoSize = false, Width = 190, Height = 36 }; var wide = new ModernCheckBox { Text = "Full row", AutoSize = false, Width = 160, Height = 36 };
        void UpdateControls()
        {
            var previous = _sync; _sync = true;
            try { widget.SelectedItem = _selectedHome; var item = _context.Appearance.Home.Single(row => row.Widget == _selectedHome); show.Checked = item.Visible; wide.Checked = item.Wide; _home.SelectWidget(_selectedHome); }
            finally { _sync = previous; }
        }
        widget.SelectedIndexChanged += (_, _) => { if (_sync || widget.SelectedItem is not HomeWidget value) return; _selectedHome = value; UpdateControls(); };
        _home.SelectionChanged += value => { _selectedHome = value; UpdateControls(); };
        void Change() { if (!_sync) Apply(_context.Appearance with { Home = _context.Appearance.Home.Select(item => item.Widget == _selectedHome ? item with { Visible = show.Checked, Wide = wide.Checked } : item).ToArray() }); }
        show.CheckedChanged += (_, _) => Change(); wide.CheckedChanged += (_, _) => Change();
        details.Add("Widget", widget); details.Full(Row(show, wide));
        var moveUp = new RoundedButton("Move earlier").WithIcon("\uE70E"); var moveDown = new RoundedButton("Move later").WithIcon("\uE70D");
        void Move(int delta) { var order = _context.Appearance.Home; var index = Array.FindIndex(order, item => item.Widget == _selectedHome); var target = Math.Clamp(index + delta, 0, 3); if (target != index) Apply(_context.Appearance.Move(_selectedHome, order[target].Widget)); }
        moveUp.Click += (_, _) => Move(-1); moveDown.Click += (_, _) => Move(1); details.Add("Order", Row(moveUp, moveDown));
        var arrange = new RoundedButton("Arrange on Home") { Name = "ArrangeHome" }; arrange.Click += (_, _) => ArrangeRequested?.Invoke(); details.Add("Actual layout", arrange);
        details.Note("Hidden widgets stay available in this selector. Hiding one never deletes clips or changes recording. Restore a layout preset to bring them back together.");
        _reload.Add(_ => UpdateControls()); Section(2, diagram, details);
    }
    private void BuildSounds()
    {
        var section = new FormSection("A small sound for a saved moment", "\uE767");
        section.Note("Choose a gentle built-in cue, or bring your own WAV, MP3 or M4A. Imported audio is copied locally, so moving the original file won't break it. Keep confirmation sounds to 8 seconds or less.");
        Toggle(section, "Play a sound when a clip saves", p => p.SaveSound, (p, value) => p with { SaveSound = value });
        var cue = new ModernComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, FormattingEnabled = true, AccessibleName = "Save confirmation sound" };
        cue.Format += (_, args) => { if (args.ListItem is SaveCue value) args.Value = ConfirmationSounds.Label(value); };
        cue.SelectedIndexChanged += (_, _) => { if (!_sync && cue.SelectedItem is SaveCue value) Apply(_context.Appearance with { SaveSoundCue = value }); };
        _reload.Add(p => { var choices = Enum.GetValues<SaveCue>().Where(value => value != SaveCue.Custom || p.SaveSoundFile is not null).ToArray(); if (!cue.Items.Cast<SaveCue>().SequenceEqual(choices)) { cue.Items.Clear(); cue.Items.AddRange(choices.Cast<object>().ToArray()); } cue.SelectedItem = p.SaveSoundCue; }); section.Add("Sound", cue);
        Number(section, "Cue volume (%)", 0, 400, p => p.SaveSoundVolume, (p, value) => p with { SaveSoundVolume = value });
        section.Note("Cue volume applies to our presets and imported audio. Windows notification uses your Windows sound volume. Preview plays only when you click it.");
        var sounds=Row();
        foreach(var sound in new[]{SaveCue.SoftChime,SaveCue.Pop,SaveCue.Arcade,SaveCue.Coin,SaveCue.LevelUp,SaveCue.Achievement,SaveCue.Digital,SaveCue.Click,SaveCue.Victory})
        {
            var button=new RoundedButton(ConfirmationSounds.Label(sound)){Name="PreviewCue"+sound,AutoSize=false,MinimumSize=Size.Empty,Size=new(180,52),Margin=new(0,0,10,10)}.WithIcon("\uE768");
            button.AccessibleName="Use and preview "+ConfirmationSounds.Label(sound);
            button.Click+=(_,_)=>{Apply(_context.Appearance with{SaveSoundCue=sound});try{_context.PreviewConfirmationSound();}catch(Exception e){_feedback.Text=e.Message;}};
            _reload.Add(p=>button.Emphasized=p.SaveSoundCue==sound);sounds.Controls.Add(button);
        }
        section.Note("Choose a tile to preview and use that sound. Volume boosts up to 400%, with peaks limited.");section.Full(sounds);
        var name = new GlassLabel { AutoSize = true, MaximumSize = new Size(760, 0) }; section.Full(name);
        _reload.Add(p => name.Text = p.SaveSoundFile is null ? "No custom sound imported." : $"Custom: {p.SaveSoundLabel ?? "Imported audio"}{(_context.CustomSoundAvailable ? "" : " · copied file missing; import it again")}");
        var preview = new RoundedButton("Preview").WithIcon("\uE768"); preview.Click += (_, _) => { try { _context.PreviewConfirmationSound(); } catch (Exception error) { _feedback.Text = error.Message; } };
        var stop = new RoundedButton("Stop"); stop.Click += (_, _) => _context.StopConfirmationSound();
        var import = new RoundedButton("Import sound…") { Name = "ImportSaveSound" };
        import.Click += async (_, _) =>
        {
            using var dialog = new OpenFileDialog { Title = "Choose a short save confirmation sound", Filter = "Audio files (*.wav;*.mp3;*.m4a)|*.wav;*.mp3;*.m4a", CheckFileExists = true, Multiselect = false };
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
            import.Enabled = false; _feedback.Text = "Preparing your sound…";
            try { var result = await _context.ImportConfirmationSoundAsync(dialog.FileName, _cancel.Token); if (!IsDisposed && !_cancel.IsCancellationRequested) Apply(_context.Appearance with { SaveSoundCue = SaveCue.Custom, SaveSoundFile = result.File, SaveSoundLabel = result.Label }); }
            catch (OperationCanceledException) { }
            catch (Exception error) { if (!IsDisposed) _feedback.Text = error.Message; }
            finally { if (!IsDisposed) import.Enabled = true; }
        };
        section.Full(Row(preview, stop, import)); Section(3, section);
    }
    private void Apply(AppearancePreferences preferences)
    {
        if (_sync) return;
        try { _context.SetAppearance(preferences); _feedback.Text = "Saved. Recording keeps running."; Reload(); }
        catch (Exception error) { _feedback.Text = "Could not apply: " + error.Message; _context.PreviewIndicator(_context.Appearance); Reload(); }
    }
    internal void Reload()
    {
        var current = _context.Appearance; var signature = (current.Theme, current.Accent, current.CustomBackground, current.Background);
        if (_themeSignature is not null && _themeSignature != signature) _preferences.ResetPalette(); _themeSignature = signature;
        _sync = true;
        try { foreach (var update in _reload) update(current); _placement.Set(current); _home.Set(current); _presets.Set(current); }
        finally { _sync = false; }
    }
    private static FlowLayoutPanel Row(params Control[] controls)
    { var row = new GlassFlow { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Dock = DockStyle.Fill, Margin = Padding.Empty }; row.Controls.AddRange(controls); return row; }
    private void Toggle(FormSection section, string label, Func<AppearancePreferences, bool> read, Func<AppearancePreferences, bool, AppearancePreferences> write)
    { var check = new ModernCheckBox { Text = label, AutoSize = false, Height = 36, Dock = DockStyle.Fill, AccessibleName = label }; check.CheckedChanged += (_, _) => { if (!_sync) Apply(write(_context.Appearance, check.Checked)); }; _reload.Add(p => check.Checked = read(p)); section.Full(check); }
    private void Number(FormSection section, string label, int min, int max, Func<AppearancePreferences, int> read, Func<AppearancePreferences, int, AppearancePreferences> write, int increment = 5)
    { var number = new ModernNumberBox { Minimum = min, Maximum = max, Increment = increment, Width = 110, AccessibleName = label }; number.ValueChanged += (_, _) => { if (!_sync) Apply(write(_context.Appearance, (int)number.Value)); }; _reload.Add(p => number.Value = read(p)); section.Add(label, number); }
    private void Choice<T>(FormSection section, string label, T[] values, Func<AppearancePreferences, T> read, Func<AppearancePreferences, T, AppearancePreferences> write) where T : notnull
    {
        var combo = new ModernComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, FormattingEnabled = true, AccessibleName = label }; combo.Items.AddRange(values.Cast<object>().ToArray());
        combo.Format += (_, args) => { if (args.ListItem is IndicatorShape shape) args.Value = shape == IndicatorShape.EdgeTab ? "Slanted edge tab" : "Rounded pill"; else if (args.ListItem is AppTheme.System) args.Value = "Follow Windows"; };
        combo.SelectedIndexChanged += (_, _) => { if (!_sync && combo.SelectedItem is T value) Apply(write(_context.Appearance, value)); }; _reload.Add(p => combo.SelectedItem = read(p)); section.Add(label, combo);
    }
    private void Colour(FormSection section, string label, Func<AppearancePreferences, int> read, Func<AppearancePreferences, int, AppearancePreferences> write)
    {
        var button = new RoundedButton("Choose colour") { AccessibleName = label }; button.Click += (_, _) => { using var picker = new ColorDialog { FullOpen = true, Color = AppearancePreferences.Colour(read(_context.Appearance)) }; if (picker.ShowDialog(FindForm()) == DialogResult.OK) Apply(write(_context.Appearance, AppearancePreferences.Rgb(picker.Color))); };
        _reload.Add(p => button.Text = $"#{read(p):X6}  ·  Change"); section.Add(label, button);
    }
    protected override void Dispose(bool disposing) { if (disposing) { _cancel.Cancel(); } base.Dispose(disposing); }
}
