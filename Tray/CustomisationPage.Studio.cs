namespace InstantReplay.Tray;

internal sealed class CustomisationPage : GlassPanel
{
    private readonly TrayApplicationContext _context;
    private readonly PreferencePages _preferences;
    private readonly CustomisationAside _aside;
    private readonly RoundedButton _reset = new("Reset customisation") { Name = "ResetAppearance", AutoSize = false, MinimumSize = Size.Empty, RaisedSurface = true };
    private readonly RoundedButton _undo = new("Undo") { Name = "UndoReset", AutoSize = false, MinimumSize = Size.Empty, RaisedSurface = true, Visible = false, AccessibleName = "Undo reset" };
    private readonly IndicatorPlacement _placement = new();
    private readonly HomeLayoutDiagram _home = new() { AutoSize = false };
    private readonly ThemePresetPicker _presets = new() { AutoSize = false };
    private readonly List<Action<AppearancePreferences>> _reload = [];
    private readonly GlassLabel _feedback = new() { Name = "CustomisationFeedback", AutoSize = false, ForeColor = WindowTheme.Secondary, TextAlign = ContentAlignment.MiddleLeft, Text = "Changes save automatically. Recording keeps running." };
    private readonly CancellationTokenSource _cancel = new();
    private readonly System.Windows.Forms.Timer _settle = new() { Interval = 250 };
    private Func<AppearancePreferences, AppearancePreferences>? _pending;
    private (AppearancePreferences Appearance, DesktopCompanionPreferences Pet)? _before;
    private HomeWidget _selectedHome;
    private bool _sync;
    private (AppTheme, int, bool, int)? _themeSignature;
    internal event Action? ArrangeRequested;
    internal int SelectedSection => _preferences.Selected;
    internal Task SectionTransition => _preferences.Transition;
    internal void CollectResizeRegions(Control shell, List<ResizeRegion> regions) => _preferences.CollectResizeRegions(shell, regions);
    internal CustomisationPage(TrayApplicationContext context)
    {
        _context = context; Name = "CustomisationPage"; Dock = DockStyle.Fill; Visible = false;
        _aside = new(_placement, _feedback, _undo); _preferences = new("Customisation", _aside, _reset);
        Controls.Add(_preferences);
        _preferences.AddPage("Theme", "", BuildTheme());
        _preferences.AddPage("Indicator", "", BuildIndicator());
        _preferences.AddPage("Desktop pet", "", BuildPet());
        _preferences.AddPage("Home layout", "", BuildHome());
        _preferences.AddPage("Save sound", "", BuildSounds());
        _preferences.AddPage("Motion", "", BuildMotion());
        _preferences.SelectionChanged += index => _placement.FocusPet(index == 2);
        _placement.Preview += _context.PreviewIndicator;
        _placement.Commit += value => Change(p => p with { IndicatorX = value.IndicatorX, IndicatorY = value.IndicatorY });
        _placement.Cancel += () => _context.PreviewIndicator(Current);
        _reset.Click += (_, _) => Reset("Customisation", p => new AppearancePreferences { GroupClipsByDate = p.GroupClipsByDate, SaveSoundFile = p.SaveSoundFile, SaveSoundLabel = p.SaveSoundLabel }, pet: true);
        _undo.Click += (_, _) => UndoReset();
        _settle.Tick += (_, _) => Flush();
        _context.CompanionPreferencesChanged += Reload;
        Reload();
        VisibleChanged += (_, _) => { if (Visible) Reload(); else { Flush(); _context.PreviewIndicator(_context.Appearance); } };
    }
    internal void ApplyUiScale() { _aside.ApplyUiScale(); _preferences.ApplyUiScale(); }
    internal Task ShowSectionAsync(int index) => _preferences.ShowAsync(index);

    private FormSection BuildTheme()
    {
        var section = new FormSection("Theme", "");
        _presets.Selected += preset => Change(preset.Apply);
        section.Row(new("Themes", "", _presets, -1, below: true));
        section.Row(new("Interface font", "", Choice("InterfaceFont", UiFonts.Options, p => p.Typeface, (p, value) => p with { Typeface = value }), 220));
        section.Row(new("Appearance", "", Segments("AppearanceMode", "Appearance", Enum.GetValues<AppTheme>(), value => value == AppTheme.System ? "Follow Windows" : $"{value}", p => p.Theme, (p, value) => p with { Theme = value }), 380));
        section.Row(new("Accent colour", "Shades adapt to keep text readable.", Colour("AccentColour", ShownAccent, (p, value) => p with { Accent = value })));
        section.Row(new("Use a custom canvas colour", "Replaces the theme's own background.", Toggle("CustomCanvas", p => p.CustomBackground, (p, value) => p with { CustomBackground = value })));
        section.Row(new("Canvas colour", "", Colour("CanvasColour", p => p.Background, (p, value) => p with { Background = value, CustomBackground = true })));
        ResetRow(section, "theme", p =>
        {
            var d = new AppearancePreferences();
            return p with { Theme = d.Theme, Accent = d.Accent, CustomBackground = d.CustomBackground, Background = d.Background, Typeface = d.Typeface };
        });
        return section;
    }

    // Breadify stores silver but draws its accents in green.
    private static int ShownAccent(AppearancePreferences p) => AppearancePresets.Themes[0].Matches(p) ? 0x48D17A : p.Accent;

    private Control[] BuildIndicator()
    {
        var section = new FormSection("Indicator", "");
        section.Row(new("Show on-screen indicator", "", Toggle("ShowIndicator", p => p.IndicatorVisible, (p, value) => p with { IndicatorVisible = value })));
        var names = new[] { "Edge", "Floating", "Vertical", "Focus" };
        section.Row(new("Placement", "Sets position, shape, size and opacity together.", Segments("IndicatorPlacements", "Indicator placement", [0, 1, 2, 3], i => names[i],
            p => Enumerable.Range(0, 4).FirstOrDefault(i => AppearancePresets.Indicator(p, i) == p, -1), AppearancePresets.Indicator), 380));
        var recentre = new RoundedButton("Recentre") { Name = "RecenterIndicator", RaisedSurface = true, AccessibleName = "Recentre indicator", AccessibleDescription = "Return the recording indicator to the top centre of the display. Other choices stay unchanged." };
        recentre.Click += (_, _) => Change(p => p with { IndicatorX = .5, IndicatorY = 0 });
        section.Row(new("Position", "Drag the indicator in the preview, or use the arrow keys there.", recentre));
        var styles = IndicatorStylePreset.All.Select((preset, i) => Tile(new IndicatorPresetButton(preset.Name, preset.Apply, preset.Matches) { Name = "IndicatorStyle" + i }, preset.Name, "indicator style", preset.Apply)).ToArray();
        var colours = IndicatorColourPreset.All.Select(preset => Tile(new IndicatorColourButton(preset), preset.Name, "indicator colours", preset.Apply)).ToArray();
        foreach (var tile in styles) _reload.Add(tile.Set);
        foreach (var tile in colours) _reload.Add(tile.Set);
        section.Row(new("Style", "Invert reverses the screen colours beneath it.", Gallery("IndicatorStyles", "Indicator styles", styles, i => IndicatorStylePreset.All[i].Matches, 132, 76), -1, below: true));
        section.Row(new("Colours", "", Gallery("IndicatorColours", "Indicator colours", colours, i => IndicatorColourPreset.All[i].Matches, 104, 72), -1, below: true));

        var details = new FormSection("Details", "");
        details.Row(new("Shape", "", Segments("IndicatorShape", "Indicator shape", Enum.GetValues<IndicatorShape>(), value => value == IndicatorShape.EdgeTab ? "Slanted tab" : "Pill", p => p.IndicatorShape, (p, value) => p with { IndicatorShape = value }), 250));
        details.Row(new("Size", "", Level("IndicatorSize", "Indicator size", "%", 75, 150, p => p.IndicatorScale, (p, value) => p with { IndicatorScale = value }).Input, 300));
        var opacity = Level("IndicatorOpacity", "Indicator opacity", "%", 20, 100, p => p.IndicatorOpacity, (p, value) => p with { IndicatorOpacity = value });
        var opacityRow = new SettingRow("Opacity", "", opacity.Input, 300); details.Row(opacityRow);
        details.Row(new("Rotation", "", Level("IndicatorRotation", "Indicator rotation", "°", -180, 180, p => p.IndicatorRotation, (p, value) => p with { IndicatorRotation = value }).Input, 300));
        var background = Colour("IndicatorBackground", p => p.IndicatorBackground, (p, value) => p with { IndicatorBackground = value });
        var wave = Colour("IndicatorWave", p => p.IndicatorAccent, (p, value) => p with { IndicatorAccent = value });
        var dot = Colour("IndicatorDot", p => p.IndicatorStatus, (p, value) => p with { IndicatorStatus = value });
        details.Row(new("Background", "", background)); details.Row(new("Waveform", "", wave)); details.Row(new("Recording dot", "", dot));
        details.Row(new("Show audio waveform", "", Toggle("IndicatorWaveform", p => p.IndicatorWaveform, (p, value) => p with { IndicatorWaveform = value })));
        details.Row(new("Pulse recording dot", "", Toggle("IndicatorPulse", p => p.IndicatorPulse, (p, value) => p with { IndicatorPulse = value })));
        details.Row(new("Animate saved-clip notice", "", Toggle("SaveNotice", p => p.SaveNotice, (p, value) => p with { SaveNotice = value })));
        _reload.Add(p =>
        {
            var inverted = p.IndicatorVisual == IndicatorVisual.Inverted;
            foreach (var input in new Control[] { opacity.Number, background, wave, dot }) input.Enabled = !inverted;
            opacityRow.Description = inverted ? "Invert uses the screen's colours at full opacity. Choose another style to set these." : "";
        });
        ResetRow(details, "indicator", p =>
        {
            var d = new AppearancePreferences();
            return p with { IndicatorVisible = d.IndicatorVisible, IndicatorVisual = d.IndicatorVisual, IndicatorShape = d.IndicatorShape, IndicatorX = d.IndicatorX, IndicatorY = d.IndicatorY,
                IndicatorOpacity = d.IndicatorOpacity, IndicatorScale = d.IndicatorScale, IndicatorRotation = d.IndicatorRotation, IndicatorBackground = d.IndicatorBackground, IndicatorAccent = d.IndicatorAccent,
                IndicatorStatus = d.IndicatorStatus, IndicatorWaveform = d.IndicatorWaveform, IndicatorPulse = d.IndicatorPulse, SaveNotice = d.SaveNotice };
        });
        return [section, details];
    }

    private FormSection BuildPet()
    {
        var section = new FormSection("Desktop pet", "");
        section.Row(new("Show the pet on my desktop", "", PetToggle("PetEnabled", p => p.Enabled, (p, value) => p with { Enabled = value })));
        var tiles = DesktopPetCatalog.All.Select(pet => new PetTile(pet)).ToArray();
        foreach (var tile in tiles) tile.Click += (_, _) => ChoosePet(tile.Pet.Id);
        var gallery = new ChoiceGallery("PetRoster", "Pets", tiles, 104, 92, 12);
        _reload.Add(p =>
        {
            var chosen = tiles.FirstOrDefault(tile => string.Equals(tile.Pet.Id, _context.CompanionPreferences.Pet, StringComparison.OrdinalIgnoreCase));
            foreach (var tile in tiles) tile.Set(p, tile == chosen);
            gallery.Select(chosen);
        });
        static bool Toaster(DesktopPetStyle pet) => pet.Id.Equals("Toaster", StringComparison.OrdinalIgnoreCase);
        var filter = Combo("PetFilter", ["All", "Themes", "Clubs", "Objects"]); filter.SelectedIndex = 0;
        filter.SelectedIndexChanged += (_, _) => gallery.Filter(tile => tile is PetTile { Pet: var pet } && filter.SelectedIndex switch
        { 1 => !DesktopPetCatalog.IsFootballPet(pet.Id) && !Toaster(pet), 2 => DesktopPetCatalog.IsFootballPet(pet.Id), 3 => Toaster(pet), _ => true });
        section.Row(new("Kind", "", new ComboSegments("PetKinds", "Show pets", filter, item => $"{item}").Bar, 380));
        section.Row(new("Pet", "", gallery, -1, below: true));
        var run = new RoundedButton("Run") { Name = "PetRun", RaisedSurface = true, AccessibleName = "Preview run" };
        var kick = new RoundedButton("Kick") { Name = "PetKick", RaisedSurface = true, AccessibleName = "Preview kick" };
        run.Click += (_, _) => _placement.PlayPose(kick: false); kick.Click += (_, _) => _placement.PlayPose(kick: true);
        section.Row(new("Try a move", "Plays in the preview.", Buttons("PetMoves", run, kick)));
        _reload.Add(_ => kick.Visible = DesktopPetCatalog.IsFootballPet(_context.CompanionPreferences.Pet));
        var size = Combo("PetSizeValue", ["Small", "Medium", "Large"]);
        size.SelectedIndexChanged += (_, _) => { if (!_sync && size.SelectedIndex >= 0) ChangePet(p => p with { Size = size.SelectedIndex }); };
        _reload.Add(_ => size.SelectedIndex = Math.Clamp(_context.CompanionPreferences.Size, 0, 2));
        section.Row(new("Size", "", new ComboSegments("PetSize", "Pet size", size, item => $"{item}").Bar, 300));
        section.Row(new("Pet animations", "", PetToggle("PetAnimations", p => p.Animations, (p, value) => p with { Animations = value })));
        section.Row(new("Hide during fullscreen games", "", PetToggle("PetHideFullscreen", p => p.HideFullscreen, (p, value) => p with { HideFullscreen = value })));
        var home = new RoundedButton("Move back") { Name = "ResetPetPosition", RaisedSurface = true, AccessibleName = "Reset pet position" };
        home.Click += (_, _) => ChangePet(p => p with { X = null, Y = null });
        section.Row(new("Position", "Drag the pet on your desktop to move it.", home));
        ResetRow(section, "pet", p => p with { Mascot = new AppearancePreferences().Mascot }, pet: true);
        return section;
    }

    private Control[] BuildHome()
    {
        var section = new FormSection("Home layout", "");
        var names = new Dictionary<int, string> { [0] = "Balanced", [2] = "Library first", [3] = "Control room" };
        section.Row(new("Layout", "", Segments("HomeLayouts", "Home layout", [.. names.Keys], i => names[i],
            p => names.Keys.FirstOrDefault(i => AppearancePresets.Layout(p, i).Home.SequenceEqual(p.Home), -1), AppearancePresets.Layout), 400));
        _home.Changed += value => Change(p => p with { Home = value.Home });
        section.Row(new("Arrange", "Drag a card onto another to swap them.", _home, -1, below: true));
        var window = Combo("HomePreviewValue", ["Wide window", "Narrow window"]); window.SelectedIndex = 0;
        window.SelectedIndexChanged += (_, _) => _home.SetCompact(window.SelectedIndex == 1);
        section.Row(new("Show the layout for", "", new ComboSegments("HomePreview", "Show layout for", window, item => $"{item}").Bar, 320));
        var arrange = new RoundedButton("Arrange on Home") { Name = "ArrangeHome", RaisedSurface = true }; arrange.Click += (_, _) => ArrangeRequested?.Invoke();
        section.Row(new("Edit the real page", "", arrange));

        var details = new FormSection("Selected widget", "");
        var widget = new ModernComboBox { Name = "HomeWidget", DropDownStyle = ComboBoxStyle.DropDownList, FormattingEnabled = true, AccessibleName = "Widget" };
        widget.Format += (_, args) => { if (args.ListItem is HomeWidget value) args.Value = AppearancePreferences.WidgetName(value); };
        widget.Items.AddRange(Enum.GetValues<HomeWidget>().Where(value => value != HomeWidget.Latest).Cast<object>().ToArray());
        var show = RecorderWindow.SettingToggle("HomeWidgetVisible", true); var wide = RecorderWindow.SettingToggle("HomeWidgetWide", false);
        var earlier = new RoundedButton("Move earlier") { Name = "HomeWidgetEarlier", RaisedSurface = true }.WithIcon("");
        var later = new RoundedButton("Move later") { Name = "HomeWidgetLater", RaisedSurface = true }.WithIcon("");
        WidgetLayout[] Order() => Current.Home.Where(item => item.Widget != HomeWidget.Latest).ToArray();
        void Update()
        {
            var previous = _sync; _sync = true;
            try
            {
                var order = Order(); var index = Array.FindIndex(order, item => item.Widget == _selectedHome);
                widget.SelectedItem = _selectedHome; show.Checked = order[index].Visible; wide.Checked = order[index].Wide; _home.SelectWidget(_selectedHome);
                earlier.Enabled = index > 0; later.Enabled = index < order.Length - 1;
            }
            finally { _sync = previous; }
        }
        void Edit(Func<WidgetLayout, WidgetLayout> edit) { if (!_sync) Change(p => p with { Home = p.Home.Select(item => item.Widget == _selectedHome ? edit(item) : item).ToArray() }); }
        void Move(int by)
        {
            var order = Order(); var target = Array.FindIndex(order, item => item.Widget == _selectedHome) + by;
            if (target >= 0 && target < order.Length) Change(p => p.Move(_selectedHome, order[target].Widget));
        }
        widget.SelectedIndexChanged += (_, _) => { if (_sync || widget.SelectedItem is not HomeWidget value) return; _selectedHome = value; Update(); };
        _home.SelectionChanged += value => { _selectedHome = value; Update(); };
        show.CheckedChanged += (_, _) => Edit(item => item with { Visible = show.Checked }); wide.CheckedChanged += (_, _) => Edit(item => item with { Wide = wide.Checked });
        earlier.Click += (_, _) => Move(-1); later.Click += (_, _) => Move(1); _reload.Add(_ => Update());
        details.Row(new("Widget", "", widget, 220));
        details.Row(new("Show on Home", "Hiding a widget never deletes clips or changes recording.", show));
        details.Row(new("Full row", "", wide));
        details.Row(new("Order", "", Buttons("HomeWidgetOrder", earlier, later)));
        ResetRow(details, "Home layout", p => { var d = new AppearancePreferences(); return p with { Home = d.Home, HomeScreen = d.HomeScreen }; });
        return [section, details];
    }

    private FormSection BuildSounds()
    {
        var section = new FormSection("Save sound", "");
        section.Row(new("Play a sound when a clip saves", "", Toggle("SaveSound", p => p.SaveSound, (p, value) => p with { SaveSound = value })));
        void Play() { try { _context.PreviewConfirmationSound(); } catch (Exception error) { _feedback.Text = error.Message; } }
        var cues = Enum.GetValues<SaveCue>().OrderBy(cue => cue == SaveCue.Custom ? 2 : cue == SaveCue.System ? 1 : 0).ToArray();
        var tiles = cues.Select(cue =>
        {
            var tile = new RoundedButton(ConfirmationSounds.Label(cue)) { Name = "PreviewCue" + cue, AutoSize = false, MinimumSize = Size.Empty, AccessibleRole = AccessibleRole.RadioButton, AccessibleName = "Use and preview " + ConfirmationSounds.Label(cue) }.WithIcon("");
            tile.Click += (_, _) => { if (Change(p => p with { SaveSoundCue = cue })) Play(); };
            return tile;
        }).ToArray();
        var gallery = new ChoiceGallery("SaveCues", "Save sounds", tiles, 180, 46); bool? custom = null;
        _reload.Add(p =>
        {
            for (var i = 0; i < cues.Length; i++) tiles[i].Emphasized = p.SaveSoundCue == cues[i];
            gallery.Select(tiles[Array.IndexOf(cues, p.SaveSoundCue)]);
            var imported = p.SaveSoundFile is not null; if (custom == imported) return;
            custom = imported; gallery.Filter(tile => imported || tile.Name != "PreviewCue" + SaveCue.Custom);
        });
        section.Row(new("Sound", "Choose one to hear it.", gallery, -1, below: true));
        section.Row(new("Volume", "The Windows notification uses your Windows volume.", Level("SaveSoundVolume", "Save sound volume", "%", 0, 400, p => p.SaveSoundVolume, (p, value) => p with { SaveSoundVolume = value }).Input, 300));
        var preview = new RoundedButton("Play") { Name = "PlaySaveSound", RaisedSurface = true, AccessibleName = "Play save sound" }.WithIcon(""); preview.Click += (_, _) => { Flush(); Play(); };
        var stop = new RoundedButton("Stop") { Name = "StopSaveSound", RaisedSurface = true, AccessibleName = "Stop save sound" }; stop.Click += (_, _) => _context.StopConfirmationSound();
        section.Row(new("Listen", "", Buttons("SaveSoundPlayback", preview, stop)));
        var import = new RoundedButton("Import sound…") { Name = "ImportSaveSound", RaisedSurface = true };
        import.Click += async (_, _) =>
        {
            using var dialog = new OpenFileDialog { Title = "Choose a short save confirmation sound", Filter = "Audio files (*.wav;*.mp3;*.m4a)|*.wav;*.mp3;*.m4a", CheckFileExists = true, Multiselect = false };
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
            import.Enabled = false; _feedback.Text = "Preparing your sound…";
            try
            {
                var result = await _context.ImportConfirmationSoundAsync(dialog.FileName, _cancel.Token);
                if (!IsDisposed && !_cancel.IsCancellationRequested) Change(p => p with { SaveSoundCue = SaveCue.Custom, SaveSoundFile = result.File, SaveSoundLabel = result.Label });
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { if (!IsDisposed) _feedback.Text = error.Message; }
            finally { if (!IsDisposed) import.Enabled = true; }
        };
        const string rules = "WAV, MP3 or M4A, up to 8 seconds. Bread Clip keeps its own copy.";
        var own = new SettingRow("Your own sound", rules, import); section.Row(own);
        _reload.Add(p => own.Description = p.SaveSoundFile is null ? rules : _context.CustomSoundAvailable ? $"Imported: {p.SaveSoundLabel ?? "your audio"}." : $"{p.SaveSoundLabel ?? "Your audio"} is missing. Import it again.");
        ResetRow(section, "save sound", p => { var d = new AppearancePreferences(); return p with { SaveSound = d.SaveSound, SaveSoundCue = d.SaveSoundCue, SaveSoundVolume = d.SaveSoundVolume }; });
        return section;
    }

    private FormSection BuildMotion()
    {
        var section = new FormSection("Motion", "");
        section.Row(new("Animate even when Windows turns animations off", "Applies to Bread Clip only. Contrast themes still use reduced motion.",
            Toggle("AnimateAlways", p => p.EnableAnimationsWhenWindowsDisablesThem, (p, value) => p with { EnableAnimationsWhenWindowsDisablesThem = value })));
        section.Row(new("Show welcome when I open the app", "Starting with Windows stays quiet in the tray.",
            Toggle("WelcomeAnimation", p => p.LaunchAnimation != LaunchAnimation.None, (p, on) => p with { LaunchAnimation = on ? LaunchAnimation.ToastRise : LaunchAnimation.None })));
        var preview = new RoundedButton("Preview") { Name = "LaunchPreviewToastRise", RaisedSurface = true, AccessibleName = "Preview welcome animation" }.WithIcon("");
        preview.Click += (_, _) => { using var welcome = new LaunchSplash(target: FindForm(), preferences: _context.Appearance); welcome.ShowDialog(FindForm()); };
        section.Row(new("Welcome animation", "", preview));
        ResetRow(section, "motion", p =>
        {
            var d = new AppearancePreferences();
            return p with { EnableAnimationsWhenWindowsDisablesThem = d.EnableAnimationsWhenWindowsDisablesThem, LaunchAnimation = d.LaunchAnimation };
        });
        return section;
    }

    // What the page shows: saved choices plus a slider change that is still settling.
    private AppearancePreferences Current => _pending?.Invoke(_context.Appearance) ?? _context.Appearance;
    private bool Change(Func<AppearancePreferences, AppearancePreferences> change)
    {
        if (_sync) return false;
        var next = change(Current); ClearPending(); ForgetReset(); return Save(() => _context.SetAppearance(next));
    }
    // Saving writes a file, so a slider shows each step at once and saves when it rests.
    private void ChangeSoon(Func<AppearancePreferences, AppearancePreferences> change)
    {
        if (_sync) return;
        var earlier = _pending; _pending = earlier is null ? change : p => change(earlier(p)); ForgetReset();
        _placement.Set(Current); _context.PreviewIndicator(Current); _settle.Stop(); _settle.Start();
    }
    private void ClearPending() { _settle.Stop(); _pending = null; }
    private void Flush()
    {
        if (_pending is null) return;
        var next = Current; ClearPending(); Save(() => _context.SetAppearance(next));
    }
    private void ChangePet(Func<DesktopCompanionPreferences, DesktopCompanionPreferences> change)
    {
        if (_sync) return;
        ForgetReset(); Save(() => _context.SetCompanionPreferences(change(_context.CompanionPreferences)));
    }
    private void ChoosePet(string id)
    {
        ChangePet(p => p with { Pet = id });
        // The app's own mascot follows the pet; club pets have no in-app version.
        if (_context.CompanionPreferences.Pet == id && (id is DesktopPetCatalog.FollowThemeId or DesktopPetCatalog.OriginalId || AppearancePresets.Themes.Any(theme => theme.Name == id))) Change(p => p with { Mascot = id });
    }
    private bool Save(Action save)
    {
        try { save(); _feedback.Text = "Saved. Recording keeps running."; Reload(); return true; }
        catch (Exception error) { _feedback.Text = "Could not save: " + error.Message; _context.PreviewIndicator(_context.Appearance); Reload(); return false; }
    }
    private void Reset(string name, Func<AppearancePreferences, AppearancePreferences> change, bool pet)
    {
        Flush(); var before = (_context.Appearance, _context.CompanionPreferences);
        if (!Save(() => { _context.SetAppearance(change(_context.Appearance)); if (pet) _context.SetCompanionPreferences(new()); })) return;
        _before = before; _undo.Visible = true; _feedback.Text = $"{name} reset."; _aside.PerformLayout();
    }
    private void UndoReset()
    {
        if (_before is not { } before) return;
        if (!Save(() => { _context.SetAppearance(before.Appearance); if (_context.CompanionPreferences != before.Pet) _context.SetCompanionPreferences(before.Pet); })) return;
        _placement.Focus(); ForgetReset(); _feedback.Text = "Your choices are back.";
    }
    private void ForgetReset() { if (_before is null) return; _before = null; _undo.Visible = false; _aside.PerformLayout(); }
    internal void Reload()
    {
        if (IsDisposed) return;
        var current = Current; var signature = (current.Theme, current.Accent, current.CustomBackground, current.Background);
        if (_themeSignature is not null && _themeSignature != signature) _preferences.ResetPalette();
        _themeSignature = signature; var previous = _sync; _sync = true;
        try
        {
            foreach (var update in _reload) update(current);
            _placement.Set(current); _placement.SetPet(_context.CompanionPreferences); _home.Set(current); _presets.Set(current);
        }
        finally { _sync = previous; }
    }

    private void ResetRow(FormSection section, string what, Func<AppearancePreferences, AppearancePreferences> change, bool pet = false)
    {
        var title = char.ToUpperInvariant(what[0]) + what[1..];
        var button = new RoundedButton("Reset") { Name = "Reset" + title.Replace(" ", ""), RaisedSurface = true, AccessibleName = "Reset " + what };
        button.Click += (_, _) => Reset(title, change, pet); section.Row(new($"Reset {what}", "Puts this category back to its defaults.", button));
    }
    private static GlassFlow Buttons(string name, params Control[] buttons)
    {
        var row = new GlassFlow { Name = name, WrapContents = false, Margin = Padding.Empty };
        for (var i = 0; i < buttons.Length; i++) buttons[i].Margin = new(i == 0 ? 0 : 8, 0, 0, 0);
        row.Controls.AddRange(buttons); return row;
    }
    private T Tile<T>(T tile, string name, string kind, Func<AppearancePreferences, AppearancePreferences> apply) where T : IndicatorPresetButton
    {
        tile.Text = name; tile.AccessibleName = $"{name} {kind}"; tile.AccessibleRole = AccessibleRole.RadioButton; tile.FlatStyle = FlatStyle.Flat; tile.FlatAppearance.BorderSize = 0; tile.Cursor = Cursors.Hand;
        tile.Click += (_, _) => Change(apply); return tile;
    }
    private ChoiceGallery Gallery(string name, string title, Control[] tiles, Func<int, Func<AppearancePreferences, bool>> matches, int width, int height)
    {
        var gallery = new ChoiceGallery(name, title, tiles, width, height, 8);
        _reload.Add(p => gallery.Select(tiles.Where((_, i) => matches(i)(p)).FirstOrDefault())); return gallery;
    }
    private ModernCheckBox Toggle(string name, Func<AppearancePreferences, bool> read, Func<AppearancePreferences, bool, AppearancePreferences> write)
    {
        var check = RecorderWindow.SettingToggle(name, false);
        check.CheckedChanged += (_, _) => { var on = check.Checked; Change(p => write(p, on)); }; _reload.Add(p => check.Checked = read(p)); return check;
    }
    private ModernCheckBox PetToggle(string name, Func<DesktopCompanionPreferences, bool> read, Func<DesktopCompanionPreferences, bool, DesktopCompanionPreferences> write)
    {
        var check = RecorderWindow.SettingToggle(name, false);
        check.CheckedChanged += (_, _) => { var on = check.Checked; ChangePet(p => write(p, on)); }; _reload.Add(_ => check.Checked = read(_context.CompanionPreferences)); return check;
    }
    private (Control Input, ModernNumberBox Number) Level(string name, string title, string unit, int min, int max, Func<AppearancePreferences, int> read, Func<AppearancePreferences, int, AppearancePreferences> write)
    {
        var number = new ModernNumberBox { Name = name, Minimum = min, Maximum = max, Increment = 5, AccessibleName = title }; number.Value = read(_context.Appearance);
        number.ValueChanged += (_, _) => { var value = (int)number.Value; ChangeSoon(p => write(p, value)); }; _reload.Add(p => number.Value = read(p));
        return (RecorderWindow.AudioLevel(number, unit), number);
    }
    // Holds the value behind segmented buttons; it is never shown itself.
    private ComboBox Combo(string name, object[] items)
    {
        var combo = new ComboBox { Name = name, DropDownStyle = ComboBoxStyle.DropDownList }; combo.Items.AddRange(items);
        Disposed += (_, _) => combo.Dispose(); return combo;
    }
    private NavigationSidebar Segments<T>(string name, string title, T[] values, Func<T, string> label, Func<AppearancePreferences, T> read, Func<AppearancePreferences, T, AppearancePreferences> write) where T : notnull
    {
        var combo = Combo(name + "Value", values.Cast<object>().ToArray());
        combo.SelectedIndexChanged += (_, _) => { if (combo.SelectedItem is T value) Change(p => write(p, value)); };
        _reload.Add(p => combo.SelectedIndex = Array.IndexOf(values, read(p))); return new ComboSegments(name, title, combo, item => label((T)item)).Bar;
    }
    private ModernComboBox Choice(string name, string[] values, Func<AppearancePreferences, string> read, Func<AppearancePreferences, string, AppearancePreferences> write)
    {
        var combo = new ModernComboBox { Name = name, DropDownStyle = ComboBoxStyle.DropDownList }; combo.Items.AddRange(values);
        combo.SelectedIndexChanged += (_, _) => { if (combo.SelectedItem is string value) Change(p => write(p, value)); }; _reload.Add(p => combo.SelectedItem = read(p)); return combo;
    }
    private ColourButton Colour(string name, Func<AppearancePreferences, int> read, Func<AppearancePreferences, int, AppearancePreferences> write)
    {
        var button = new ColourButton(name); _reload.Add(p => button.Set(read(p)));
        button.Click += (_, _) =>
        {
            using var picker = new ColorDialog { FullOpen = true, Color = AppearancePreferences.Colour(read(Current)) };
            if (picker.ShowDialog(FindForm()) != DialogResult.OK) return;
            var value = AppearancePreferences.Rgb(picker.Color); Change(p => write(p, value));
        };
        return button;
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cancel.Cancel(); _context.CompanionPreferencesChanged -= Reload;
            // The indicator may already be gone, so only the file is written here.
            if (_pending is not null)
            {
                try { Current.Validate().Save(_context.AppDirectory); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { _context.ReportUiError("customisation_save_failed", error); }
            }
            ClearPending(); _settle.Dispose();
        }
        base.Dispose(disposing);
    }
}
