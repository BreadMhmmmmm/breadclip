namespace InstantReplay.Tray;

internal sealed class CustomisationPage : GlassPanel
{
    private readonly TrayApplicationContext _context;
    private readonly PreferencePages _preferences = new("Customisation");
    private readonly GlassPanel _footer;
    private readonly RoundedButton _reset;
    private readonly IndicatorPlacement _placement = new();
    private readonly HomeLayoutDiagram _home = new();
    private readonly ThemePresetPicker _presets = new();
    private readonly List<Action<AppearancePreferences>> _reload = [];
    private readonly GlassLabel _feedback = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Text = "Changes save automatically. Recording keeps running." };
    private readonly CancellationTokenSource _cancel = new();
    private HomeWidget _selectedHome;
    private bool _sync;
    private (AppTheme, int, bool, int)? _themeSignature;
    private Action? _indicatorPetsScale;
    internal event Action? ArrangeRequested;
    internal int SelectedSection => _preferences.Selected;
    internal Task SectionTransition => _preferences.Transition;
    internal CustomisationPage(TrayApplicationContext context)
    {
        _context = context; Name = "CustomisationPage"; Dock = DockStyle.Fill; Visible = false;
        _footer = new GlassPanel { Dock = DockStyle.Bottom, Height = 54, Padding = new Padding(0, 8, 0, 0) };
        _reset = new RoundedButton("Reset customisation") { Name = "ResetAppearance", Dock = DockStyle.Right, Width = 200, AutoSize = false, MinimumSize = Size.Empty };
        _reset.Click += (_, _) => Apply(new()); _footer.Controls.Add(_feedback); _footer.Controls.Add(_reset);
        Controls.Add(_preferences); Controls.Add(_footer);
        BuildAppearance(); BuildIndicatorAndPets(); BuildHome(); BuildSounds();
        Reload();
        VisibleChanged += (_, _) => { if (Visible) Reload(); else { _context.PreviewIndicator(_context.Appearance); } };
    }
    internal void ApplyUiScale()
    {
        _footer.Height = UiScale.Px(54, 44);
        _footer.Padding = new Padding(0, UiScale.Px(8, 5), 0, UiScale.Px(0, 3));
        _reset.MinimumSize = Size.Empty;
        _reset.Width = UiScale.Px(200, 148);
        _reset.Font = UiScale.Font(10f, minPt: 7.75f);
        _feedback.Font = UiScale.Font(10f, minPt: 7.5f);
        _indicatorPetsScale?.Invoke();
        _preferences.ApplyUiScale();
    }
    private void Section(int index, params Control[] sections)
    { var names = new[] { "Appearance", "Indicator & Pets", "Home layout", "Sounds" }; var glyphs = new[] { "\uE790", "\uE714", "\uE80F", "\uE767" }; _preferences.AddPage(names[index], glyphs[index], sections); }
    internal Task ShowSectionAsync(int index) => _preferences.ShowAsync(index);
    private void BuildAppearance()
    {
        var looks = new FormSection("Choose your atmosphere", "\uE790"); looks.Note("Paper, sea glass or late-night espresso. Each palette keeps Bread Clip's controls and rhythm, with its own surfaces and accent tones.");
        looks.Full(_presets); _presets.Selected += preset => Apply(preset.Apply(_context.Appearance));
        var theme = new FormSection("Fine-tune the palette", "\uE713");
        Choice(theme, "Appearance", Enum.GetValues<AppTheme>(), p => p.Theme, (p, value) => p with { Theme = value });
        Colour(theme, "Accent colour", p => p.Accent, (p, value) => p with { Accent = value });
        Toggle(theme, "Use a custom canvas colour", p => p.CustomBackground, (p, value) => p with { CustomBackground = value },
            "\uE790", "Override the theme's default canvas shade with your own custom colour.");
        Colour(theme, "Canvas colour", p => p.Background, (p, value) => p with { Background = value, CustomBackground = true });
        theme.Note("Light mode uses paper cards, a stone sidebar and softer control surfaces. Accent shades adapt for contrast. Turn custom canvas off to return to the theme's default."); var launch = new FormSection("Welcome animation", "\uE768");
        launch.Note("Plays the signature Bread Clip logo reveal when you open the app. Windows startup stays quiet in the tray.");
        var preview=new RoundedButton("Preview splash"){Name="LaunchPreviewToastRise",AutoSize=false,MinimumSize=Size.Empty,Size=new(180,48)}.WithIcon("\uE768");
        preview.Click+=(_,_)=>{using var welcome=new LaunchSplash(target:FindForm(),preferences:_context.Appearance);welcome.ShowDialog(FindForm());};
        launch.Full(Row(preview));Toggle(launch,"Show welcome when I open the app",p=>p.LaunchAnimation!=LaunchAnimation.None,(p,on)=>p with{LaunchAnimation=on?LaunchAnimation.ToastRise:LaunchAnimation.None},
            "\uE768", "Play the toasted Bread Clip reveal animation when launching manually.");
        var type = new FormSection("Choose your font", AppIcons.Typeface);
        Choice(type, "Interface font", UiFonts.Options, p => p.Typeface, (p, value) => p with { Typeface = value });
        var motion = new FormSection("Interface animations", "\uE768");
        Toggle(motion, "Animate even when Windows turns animations off",
            p => p.EnableAnimationsWhenWindowsDisablesThem,
            (p, value) => p with { EnableAnimationsWhenWindowsDisablesThem = value },
            "\uE768", "Keep smooth page transitions and pet motion enabled inside Bread Clip.");
        motion.Note("Bread Clip follows Windows animation effects by default. This option applies to Bread Clip only. Contrast themes still use reduced motion.");
        Section(0, looks, type, theme, motion, launch);
    }
    private void BuildIndicatorAndPets()
    {
        // Behaviour controls
        var enabled = new ModernCheckBox { ToggleStyle = true, AccessibleName = "Enable Desktop Pet" };
        var animations = new ModernCheckBox { ToggleStyle = true, AccessibleName = "Enable pet animations" };
        var fullscreen = new ModernCheckBox { ToggleStyle = true, AccessibleName = "Automatically hide during fullscreen gameplay" };
        var sizeControl = new SegmentedControl(["S", "M", "L"], segmentWidth: 36) { AccessibleName = "Pet size" };
        var resetPosition = new RoundedButton("Reset")
        {
            Name = "ResetPetPosition",
            AccessibleName = "Reset pet position",
            AutoSize = false,
            MinimumSize = Size.Empty
        };
        var behaviourCard = new InsetBehaviourCard(enabled, animations, fullscreen, sizeControl, resetPosition);

        // Premier League & Theme Pets roster with category filter
        var filterControl = new SegmentedControl(["All", "Themes", "Clubs", "Objects"]) { AccessibleName = "Filter pets by category" };
        var rosterFlow = new SurfaceFlow { Margin = Padding.Empty, Padding = Padding.Empty };
        var rosterCard = new PetRosterCard(filterControl, rosterFlow);
        var cards = new List<(Button Card, DesktopPetStyle Style)>();
        var spotlight = new MascotSpotlightCard();

        bool syncing = false;
        void SyncCompanion()
        {
            if (IsDisposed) return;
            syncing = true;
            try
            {
                var current = _context.CompanionPreferences;
                enabled.Checked = current.Enabled;
                animations.Checked = current.Animations;
                fullscreen.Checked = current.HideFullscreen;
                sizeControl.SelectedIndex = Math.Clamp(current.Size, 0, 2);
                spotlight.SetState(current.Pet, _context.Appearance);
                foreach (var (card, _) in cards) card.Invalidate();
            }
            finally { syncing = false; }
        }
        void SaveCompanion(bool resetPos = false, string? petOverride = null)
        {
            if (syncing) return;
            try
            {
                var current = _context.CompanionPreferences;
                _context.SetCompanionPreferences(current with
                {
                    Enabled = enabled.Checked,
                    Animations = animations.Checked,
                    HideFullscreen = fullscreen.Checked,
                    Size = Math.Clamp(sizeControl.SelectedIndex, 0, 2),
                    Pet = petOverride ?? current.Pet,
                    X = resetPos ? null : current.X,
                    Y = resetPos ? null : current.Y
                });
                if (petOverride is not null)
                    Apply(_context.Appearance with { Mascot = petOverride });
                spotlight.SetState(petOverride ?? current.Pet, _context.Appearance);
                foreach (var (card, _) in cards) card.Invalidate();
                _feedback.Text = "Saved. Recording keeps running.";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                _feedback.Text = "Could not apply: " + error.Message;
                SyncCompanion();
            }
        }

        foreach (var pet in DesktopPetCatalog.All)
        {
            var hovered = false;
            var card = new Button
            {
                Name = "PetRoster_" + pet.Id.Replace(" ", ""),
                Text = pet.Name,
                AccessibleName = pet.Name + " desktop pet",
                AccessibleRole = AccessibleRole.RadioButton,
                Size = new Size(UiScale.Px(134, 108), UiScale.Px(98, 82)),
                Margin = new Padding(0, 0, UiScale.Px(10, 7), UiScale.Px(10, 7)),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            card.FlatAppearance.BorderSize = 0;
            card.MouseEnter += (_, _) => { hovered = true; card.Invalidate(); };
            card.MouseLeave += (_, _) => { hovered = false; card.Invalidate(); };
            card.Click += (_, _) => SaveCompanion(petOverride: pet.Id);
            card.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                WindowTheme.PaintCanvas(g, card, WindowTheme.Surface);
                var current = _context.CompanionPreferences;
                var selected = string.Equals(current.Pet, pet.Id, StringComparison.OrdinalIgnoreCase);
                var active = selected && current.Enabled;
                var rect = new Rectangle(1, 1, card.Width - 3, card.Height - 3);
                using var path = WindowTheme.Round(rect, UiScale.Radius(11));
                var fillColor = selected
                    ? WindowTheme.Blend(WindowTheme.Raised, WindowTheme.Accent, 0.14)
                    : hovered ? WindowTheme.Blend(WindowTheme.Raised, WindowTheme.Accent, 0.06) : WindowTheme.Raised;
                using var fill = new SolidBrush(fillColor);
                using var border = new Pen(selected ? WindowTheme.AccentSelected : hovered || card.Focused ? WindowTheme.Accent : WindowTheme.Border, selected ? 2f : 1.05f);
                g.FillPath(fill, path);
                g.DrawPath(border, path);

                var spriteSide = UiScale.Px(46, 36);
                var avatarRect = new Rectangle((card.Width - spriteSide) / 2, UiScale.Px(10, 7), spriteSide, spriteSide);
                var mascotName = DesktopPetCatalog.MascotPreviewName(pet.Id, _context.Appearance);
                AppBrand.DrawQualityBread(g, avatarRect, InstantReplay.Poc.Encoding.RecordingQuality.Qhd, mascotName);

                if (selected)
                {
                    var dotSize = UiScale.Px(8, 6);
                    var dotRect = new Rectangle(rect.Right - dotSize - UiScale.Px(8, 6), rect.Top + UiScale.Px(8, 6), dotSize, dotSize);
                    using var dot = new SolidBrush(active ? WindowTheme.Accent : WindowTheme.Secondary);
                    g.FillEllipse(dot, dotRect);
                }

                WindowTheme.DrawText(g, pet.Name, UiScale.Font(9f, selected ? FontStyle.Bold : FontStyle.Regular, minPt: 7.25f),
                    new Rectangle(6, avatarRect.Bottom + UiScale.Px(4, 2), card.Width - 12, Math.Max(20, card.Height - avatarRect.Bottom - UiScale.Px(8, 4))),
                    selected ? WindowTheme.Text : WindowTheme.Secondary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };
            cards.Add((card, pet));
            rosterFlow.Controls.Add(card);
        }

        // Left inspector sections container
        var inspector = new PreferenceViewport(useScrollFrame: true) { Name = "IndicatorPetsInspector", Dock = DockStyle.Fill, Padding = Padding.Empty };

        filterControl.SelectionChanged += category =>
        {
            foreach (var (card, style) in cards)
            {
                card.Visible = category switch
                {
                    1 => !DesktopPetCatalog.IsFootballPet(style.Id) && !string.Equals(style.Id, "Toaster", StringComparison.OrdinalIgnoreCase),
                    2 => DesktopPetCatalog.IsFootballPet(style.Id),
                    3 => string.Equals(style.Id, "Toaster", StringComparison.OrdinalIgnoreCase),
                    _ => true
                };
            }
            rosterCard.PerformLayout();
            rosterCard.Parent?.PerformLayout();
            inspector.PerformLayout();
            rosterCard.Invalidate();
        };

        SyncCompanion();
        void OnExternalChanged() { if (!IsDisposed) SyncCompanion(); }
        _context.CompanionPreferencesChanged += OnExternalChanged;
        _companionUnsubscribe = () => _context.CompanionPreferencesChanged -= OnExternalChanged;
        enabled.CheckedChanged += (_, _) => SaveCompanion();
        animations.CheckedChanged += (_, _) => SaveCompanion();
        fullscreen.CheckedChanged += (_, _) => SaveCompanion();
        sizeControl.SelectionChanged += _ => SaveCompanion();
        resetPosition.Click += (_, _) => SaveCompanion(resetPos: true);

        // Indicator styles, palettes, and fine-tuning
        var visuals = new FormSection("Indicator style", "\uE714");
        visuals.Note("Choose a look and edge preset. Position, rotation and visibility stay as you chose them.");
        var quickShapes = Row();
        var shapeNames = new[] { "Edge", "Floating", "Vertical", "Focus" };
        for (var i = 0; i < shapeNames.Length; i++)
        {
            var index = i;
            var button = new RoundedButton(shapeNames[i]);
            button.Click += (_, _) => Apply(AppearancePresets.Indicator(_context.Appearance, index));
            quickShapes.Controls.Add(button);
        }
        visuals.Full(quickShapes);
        var visualChoices = Row();
        var visualIndex = 0;
        foreach (var preset in IndicatorStylePreset.All)
        {
            var button = new IndicatorPresetButton(preset.Name, preset.Apply, preset.Matches)
            {
                Name = "IndicatorStyle" + visualIndex++,
                Text = preset.Name,
                AccessibleName = preset.Name + " indicator style",
                AccessibleRole = AccessibleRole.RadioButton,
                Size = new(176, 84),
                Margin = new(0, 0, 10, 10),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderSize = 0;
            button.Click += (_, _) => Apply(preset.Apply(_context.Appearance));
            _reload.Add(button.Set);
            visualChoices.Controls.Add(button);
        }
        visuals.Full(visualChoices);
        visuals.Note("Invert reverses screen colours beneath the tab and keeps its symbols contrasting.");

        var colours = new FormSection("Indicator colour palettes", "\uE790");
        colours.Note("Pick a ready-made background, waveform and recording dot. Placement, rotation and visibility stay as you chose them.");
        var colourChoices = Row();
        foreach (var preset in IndicatorColourPreset.All)
        {
            var button = new IndicatorColourButton(preset)
            {
                Text = preset.Name,
                AccessibleName = preset.Name + " indicator colours",
                AccessibleRole = AccessibleRole.RadioButton,
                Size = new(134, 72),
                Margin = new(0, 0, 10, 10),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderSize = 0;
            button.Click += (_, _) => Apply(preset.Apply(_context.Appearance));
            _reload.Add(button.Set);
            colourChoices.Controls.Add(button);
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
        Toggle(style, "Show audio waveform", p => p.IndicatorWaveform, (p, value) => p with { IndicatorWaveform = value },
            "\uE767", "Animate a subtle live audio meter inside the recording indicator.");
        Toggle(style, "Pulse recording dot", p => p.IndicatorPulse, (p, value) => p with { IndicatorPulse = value },
            "\uE7C8", "Gently pulse the status dot whenever instant replay is actively buffering.");
        Toggle(style, "Animate saved-clip notice", p => p.SaveNotice, (p, value) => p with { SaveNotice = value },
            AppIcons.SaveReplay, "Show a brief visual confirmation pulse when a replay is saved.");
        style.Note("Invert follows screen colours at full opacity; choose another style for fixed colours.");
        _reload.Add(p =>
        {
            foreach (Control input in style.Rows.Controls)
                if (input.AccessibleName is "Opacity (%)" or "Background" or "Waveform" or "Recording dot")
                    input.Enabled = p.IndicatorVisual != IndicatorVisual.Inverted;
        });

        inspector.SetSections([behaviourCard, rosterCard, visuals, colours, style]);

        // Sticky Right Rail (Mascot Spotlight + Indicator Placement)
        _placement.Preview += _context.PreviewIndicator;
        _placement.Commit += Apply;
        _placement.Cancel += () => _context.PreviewIndicator(_context.Appearance);
        var recenter = new RoundedButton("Recenter")
        {
            Name = "RecenterIndicator",
            AutoSize = false,
            MinimumSize = Size.Empty,
            AccessibleDescription = "Return the recording indicator to the top centre of the display. Other appearance choices stay unchanged."
        };
        recenter.Click += (_, _) => Apply(_context.Appearance with { IndicatorX = .5, IndicatorY = 0 });
        var showIndicator = new ModernCheckBox { ToggleStyle = true, AccessibleName = "Show on-screen indicator" };
        showIndicator.CheckedChanged += (_, _) => { if (!_sync) Apply(_context.Appearance with { IndicatorVisible = showIndicator.Checked }); };
        _reload.Add(p => showIndicator.Checked = p.IndicatorVisible);

        var placementCard = new IndicatorPlacementCard(_placement, recenter, showIndicator);
        var rail = new GlassPanel { Name = "IndicatorPetsRail", Dock = DockStyle.Right, Width = UiScale.Px(540, 380), Padding = new Padding(UiScale.Px(16, 12), 0, 0, 0) };
        rail.Controls.AddRange([spotlight, placementCard]);
        void LayoutRail()
        {
            var left = rail.Padding.Left;
            var w = Math.Max(180, rail.Width - left);
            var gap = UiScale.Px(14, 10);
            var available = Math.Max(0, rail.ClientSize.Height - gap);
            var totalPreferred = spotlight.Height + placementCard.Height;
            var spotlightH = available > 200 && totalPreferred > 0
                ? Math.Clamp((int)Math.Round(available * 0.56), UiScale.Px(260, 200), UiScale.Px(460, 340))
                : spotlight.Height;
            // Short windows shrink the mascot first so the placement controls stay reachable.
            if (available > 200) spotlightH = Math.Min(spotlightH, Math.Max(180, available - UiScale.Px(220, 170)));
            var placementH = available > 200
                ? Math.Clamp(available - spotlightH, UiScale.Px(200, 160), UiScale.Px(370, 260))
                : placementCard.Height;
            spotlight.Bounds = new Rectangle(left, 0, w, spotlightH);
            placementCard.Bounds = new Rectangle(left, spotlight.Bottom + gap, w, placementH);
        }
        rail.Layout += (_, _) => LayoutRail();

        _reload.Add(p =>
        {
            spotlight.SetState(_context.CompanionPreferences.Pet, p);
            foreach (var (card, _) in cards) card.Invalidate();
        });

        var splitRoot = new GlassPanel { Name = "IndicatorPetsSplit", Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = Padding.Empty };
        void UpdateRailWidth()
        {
            var maxRail = splitRoot.Width > 400 ? Math.Max(260, (int)(splitRoot.Width * 0.42)) : UiScale.Px(540, 380);
            var targetWidth = Math.Min(UiScale.Px(540, 380), maxRail);
            if (rail.Width != targetWidth) rail.Width = targetWidth;
        }
        splitRoot.Layout += (_, _) => UpdateRailWidth();

        _indicatorPetsScale = () =>
        {
            behaviourCard.ApplyUiScale();
            rosterCard.ApplyUiScale();
            spotlight.ApplyUiScale();
            placementCard.ApplyUiScale();
            rail.Padding = new Padding(UiScale.Px(16, 12), 0, 0, 0);
            UpdateRailWidth();
            LayoutRail();
        };

        splitRoot.Controls.Add(inspector);
        splitRoot.Controls.Add(rail);
        _preferences.AddCustomPage("Indicator & Pets", "\uE714", splitRoot);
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
        Toggle(section, "Play a sound when a clip saves", p => p.SaveSound, (p, value) => p with { SaveSound = value },
            "\uE767", "Play your chosen chime or imported cue whenever a replay finishes saving.");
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
    private Action? _companionUnsubscribe;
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
    private void Toggle(FormSection section, string label, Func<AppearancePreferences, bool> read, Func<AppearancePreferences, bool, AppearancePreferences> write, string? icon = null, string? description = null)
    {
        var check = new ModernCheckBox
        {
            Text = label, SettingRowStyle = true, IconGlyph = icon, Description = description,
            AutoSize = false, Width = UiScale.Px(520), Height = UiScale.Px(string.IsNullOrWhiteSpace(description) ? 48 : 66),
            Anchor = AnchorStyles.Left | AnchorStyles.Top, Margin = new Padding(0, 0, 0, 8), AccessibleName = label
        };
        check.CheckedChanged += (_, _) => { if (!_sync) Apply(write(_context.Appearance, check.Checked)); };
        _reload.Add(p => check.Checked = read(p));
        section.Full(check);
    }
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
    protected override void Dispose(bool disposing) { if (disposing) { _cancel.Cancel(); _companionUnsubscribe?.Invoke(); _companionUnsubscribe = null; } base.Dispose(disposing); }
}
