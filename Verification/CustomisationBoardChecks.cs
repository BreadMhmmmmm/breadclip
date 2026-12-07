using System.Reflection;
using InstantReplay.Tray;

// Customisation by category with the preview always in view. Runs on a temporary
// profile with no live indicator; sounds are previewed at zero volume.
internal static class CustomisationBoardChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly string[][] Names =
    [
        ["ThemePresets", "InterfaceFont", "AppearanceMode", "AccentColour", "CustomCanvas", "CanvasColour", "ResetTheme"],
        ["ShowIndicator", "IndicatorPlacements", "RecenterIndicator", "IndicatorStyles", "IndicatorColours", "IndicatorShape", "IndicatorSize", "IndicatorOpacity", "IndicatorRotation",
            "IndicatorBackground", "IndicatorWave", "IndicatorDot", "IndicatorWaveform", "IndicatorPulse", "SaveNotice", "ResetIndicator"],
        ["PetEnabled", "PetKinds", "PetRoster", "PetRun", "PetSize", "PetAnimations", "PetHideFullscreen", "ResetPetPosition", "ResetPet"],
        ["HomeLayouts", "HomeLayoutDiagram", "HomePreview", "ArrangeHome", "HomeWidget", "HomeWidgetVisible", "HomeWidgetWide", "HomeWidgetEarlier", "HomeWidgetLater", "ResetHomelayout"],
        ["SaveSound", "SaveCues", "SaveSoundVolume", "PlaySaveSound", "StopSaveSound", "ImportSaveSound", "ResetSavesound"],
        ["AnimateAlways", "WelcomeAnimation", "LaunchPreviewToastRise", "ResetMotion"]
    ];
    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }
    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(child => All(child).Prepend(child));

    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        T Field<T>(string name) => (T)typeof(RecorderWindow).GetField(name, Flags)!.GetValue(window)!;
        var context = Field<TrayApplicationContext>("_context"); var motion = window.Controls.OfType<UiTransition>().Single();
        context.SetAppearance(new()); context.SetCompanionPreferences(new());
        async Task Open(string nav) { Field<Button>(nav).PerformClick(); await motion.Completion; await Task.Delay(200); }
        await Open("_customisationNav");
        var page = (CustomisationPage)window.Controls.Find("CustomisationPage", true).Single();
        Control Find(string name) => page.Controls.Find(name, true) is [var only] ? only : throw new InvalidDataException(name + " is missing or duplicated.");
        Button Press(string name) { var button = (Button)Find(name); button.PerformClick(); return button; }
        PreferenceViewport View(int index) => (PreferenceViewport)Find("CustomisationPage" + index);
        var aside = Find("CustomisationAside"); var stage = (IndicatorPlacement)Find("IndicatorPlacement"); var undo = Find("UndoReset"); var feedback = Find("CustomisationFeedback");
        void Shown(string name)
        {
            using var image = new Bitmap(window.Width, window.Height);
            using (var g = Graphics.FromImage(image)) { var dc = g.GetHdc(); try { Require(PrintWindow(window.Handle, dc, 2), "The window could not be captured."); } finally { g.ReleaseHdc(dc); } }
            image.Save(Path.Combine(evidence, name + ".png"));
        }
        var passed = new List<string>(); void Pass(string text) { passed.Add("PASS " + text); Console.WriteLine(passed[^1]); }

        for (var i = 0; i < Names.Length; i++)
        {
            await page.ShowSectionAsync(i); Require(page.SelectedSection == i, "Category " + i + " did not open.");
            foreach (var name in Names[i]) Require(Find(name).Visible && All(View(i)).Contains(Find(name)), $"{name} is not shown in category {i}.");
            foreach (var button in All(View(i)).OfType<Button>().Where(b => b.Visible)) Require(!string.IsNullOrWhiteSpace(button.AccessibleName) || !string.IsNullOrWhiteSpace(button.Text), $"{button.Name} has no name for a screen reader.");
            Require(stage.Visible && Find("ResetAppearance").Visible, "The preview or full reset disappeared in category " + i);
        }
        Pass("every choice is in its category, with the preview and full reset always shown");

        window.MinimumSize = Size.Empty; window.FormBorderStyle = FormBorderStyle.None;
        window.Location = Point.Empty; await Task.Delay(300);
        foreach (var size in new[] { new Size(2560, 1392), new Size(1920, 1032), new Size(1366, 720), new Size(1280, 672), new Size(960, 1032), new Size(760, 900) })
        {
            // Moving reapplies the normal minimum, so clear it for each size.
            window.MinimumSize = Size.Empty; window.Size = size; await Task.Delay(400);
            Require(window.Size == size, $"The window is {window.Size}, not {size}.");
            for (var i = 0; i < Names.Length; i++)
            {
                await page.ShowSectionAsync(i); await Task.Delay(120); var view = View(i); var where = $"category {i} at {size}";
                Require((GetWindowLong(view.Handle, -16) & 0x100000) == 0, "Scrolls sideways: " + where);
                Require(aside.Bounds is { Width: > 200, Height: > 90 } && !aside.Bounds.IntersectsWith(view.Parent!.Bounds) && aside.Right <= aside.Parent!.Width, $"The preview is cramped or covers the rows: {where}, {aside.Bounds} and {view.Parent!.Bounds}.");
                Require(aside.Top == 0 && aside.Left > view.Parent!.Left == size.Width > size.Height, "The preview is on the wrong side: " + where);
                Require(view.Parent!.Width > 300 && view.Parent.Height > 250, $"Rows are cramped: {where}, {view.Parent.Size}.");
                foreach (var row in All(view).OfType<SettingRow>())
                {
                    Require(row.Right <= row.Parent!.ClientSize.Width && row.Bottom <= row.Parent.ClientSize.Height + 1, $"'{row.Text}' is cut off in {where}: {row.Bounds} in {row.Parent.ClientSize}.");
                    foreach (var control in All(row).Where(control => control.Visible && control.Width > 0 && control.Parent is not UpDownBase))
                    {
                        var bounds = row.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
                        Require(bounds.Left >= -1 && bounds.Right <= row.Width + 1 && bounds.Bottom <= row.Height + 1, $"{control.GetType().Name} '{control.Name}{control.Text}' leaves '{row.Text}' in {where}: {bounds} in {row.Size}.");
                    }
                }
                var tabs = Find("CustomisationSections").Controls.Cast<Control>().ToArray();
                Require(tabs.All(tab => tab.Bottom <= tab.Parent!.Height), "A category is cut off at " + size);
                Shown($"custom-{size.Width}x{size.Height}-{i}");
            }
        }
        Pass("six categories at six window sizes without cropping or overlap");

        window.SetBounds(0, 0, 1920, 1032); await Task.Delay(400);
        foreach (var theme in new[] { AppTheme.Light, AppTheme.Dark })
        {
            context.SetAppearance(context.Appearance with { Theme = theme }); await Task.Delay(700);
            for (var i = 0; i < Names.Length; i++)
            {
                await page.ShowSectionAsync(i); await Task.Delay(700); var stack = View(i).Controls.OfType<SectionStack>().Single(); int rows = 0, preview = 0;
                void Row(object? s, PaintEventArgs e) => rows++; void Stage(object? s, PaintEventArgs e) => preview++;
                stack.Paint += Row; stage.Paint += Stage; stack.Invalidate(true); await Task.Delay(1000); stack.Paint -= Row; stage.Paint -= Stage;
                Require(rows is > 0 and < 6 && preview < 4, $"Category {i} painted {rows} times and the preview {preview} times in an idle second in {theme}.");
                if (theme == AppTheme.Light) Shown("custom-light-" + i);
            }
        }
        Pass("every category goes idle in light and dark");

        // Rapid changes settle on the last one asked for.
        var jumps = new[] { 1, 4, 2, 5, 0, 3 }.Select(index => { var task = page.ShowSectionAsync(index); Thread.Sleep(15); return task; }).ToArray();
        await Task.WhenAll(jumps); await page.SectionTransition; Require(page.SelectedSection == 3 && View(3).Visible && !View(0).Visible, "Rapid category changes ended on " + page.SelectedSection); Pass("rapid category changes");

        await page.ShowSectionAsync(1); var number = (NumericUpDown)Find("IndicatorSize"); var saves = 0; void Saved() => saves++; context.AppearanceChanged += Saved;
        for (var value = 101; value <= 130; value++) number.Value = value;
        Require(saves == 0 && ((AppearancePreferences)typeof(IndicatorPlacement).GetField("_value", Flags)!.GetValue(stage)!).IndicatorScale == 130, "A slider saved on every step or did not update the preview.");
        await Task.Delay(500); context.AppearanceChanged -= Saved; Require(saves == 1 && context.Appearance.IndicatorScale == 130, $"A slider drag saved {saves} times.");
        number.Value = 90; Press("RecenterIndicator"); Require(context.Appearance.IndicatorScale == 90, "Another change lost a settling slider value.");
        number.Value = 95; Field<Button>("_homeNav").PerformClick(); await motion.Completion; Require(context.Appearance.IndicatorScale == 95, "Leaving the page lost a slider value.");
        await Open("_customisationNav"); Pass("sliders preview at once, save once, and survive leaving the page");

        var styles = (ChoiceGallery)Find("IndicatorStyles"); var last = IndicatorStylePreset.All.Length - 1; var tile = Find("IndicatorStyle" + last);
        Require(!tile.Visible, "The style list is not shortened."); var shortHeight = styles.Height; Press("IndicatorStylesMore"); await Task.Delay(80);
        Require(tile.Visible && styles.Height > shortHeight, "Show all did not open."); ((Button)tile).PerformClick(); Press("IndicatorStylesMore"); await Task.Delay(80);
        Require(tile.Visible && styles.Height == shortHeight && IndicatorStylePreset.All[last].Matches(context.Appearance), "The chosen style is hidden in the short list.");
        var inverted = Array.FindIndex(IndicatorStylePreset.All, preset => preset.Apply(new()).IndicatorVisual == IndicatorVisual.Inverted);
        Press("IndicatorStyle" + inverted); Require(!Find("IndicatorOpacity").Enabled && !Find("IndicatorBackground").Enabled && Find("IndicatorSize").Enabled, "Invert left fixed colours editable.");
        var placements = Find("IndicatorPlacements").Controls.OfType<RoundedButton>().ToArray(); placements[2].PerformClick();
        Require(AppearancePresets.Indicator(context.Appearance, 2) == context.Appearance && placements[2].Emphasized, "Placement was not applied."); ((NumericUpDown)Find("IndicatorRotation")).Value = -45; await Task.Delay(450);
        Require(context.Appearance.IndicatorRotation == -45 && placements.All(button => !button.Emphasized), "Placement still looks chosen after a change."); Pass("galleries, Invert and placement");

        await page.ShowSectionAsync(2); Press("PetRosterMore"); await Task.Delay(80); Press("PetRoster_Arsenal"); Require(context.CompanionPreferences.Pet == "Arsenal" && context.Appearance.Mascot != "Arsenal" && feedback.Text.StartsWith("Saved"), "Choosing a club pet failed: " + feedback.Text);
        Require(!context.CompanionPreferences.Enabled && Find("PetKick").Visible && Find("PetKick").Right <= Find("PetKick").Parent!.Width, "Choosing a pet turned it on, or a club pet cannot kick."); Press("PetKick"); await Task.Delay(400); Require(stage.Posing, "Kick did not play."); Shown("custom-kick"); await Task.Delay(1200); Require(!stage.Posing, "Kick did not stop.");
        Press("PetRun"); await Task.Delay(200); Shown("custom-run"); await page.ShowSectionAsync(0); Require(!stage.Posing, "A move kept playing after leaving the category."); await page.ShowSectionAsync(2);
        Press("PetRoster_Tidal"); Require(context.CompanionPreferences.Pet == "Tidal" && context.Appearance.Mascot == "Tidal" && !Find("PetKick").Visible, "A theme pet did not update the app's mascot.");
        Find("PetKinds").Controls.OfType<Button>().ElementAt(2).PerformClick(); await Task.Delay(80); Require(Find("PetRoster").Controls.OfType<PetTile>().Count(pet => pet.Visible) == DesktopPetCatalog.FootballPets.Length, "The club filter shows the wrong pets."); Pass("pets, filter and moves");

        await page.ShowSectionAsync(3); ((ComboBox)Find("HomeWidget")).SelectedItem = context.Appearance.Home.First(item => item.Widget != HomeWidget.Latest).Widget; var moved = (HomeWidget)((ComboBox)Find("HomeWidget")).SelectedItem!;
        Require(!Find("HomeWidgetEarlier").Enabled, "The first widget can move earlier."); for (var i = 0; i < 6 && Find("HomeWidgetLater").Enabled; i++) Press("HomeWidgetLater");
        Require(context.Appearance.Home.Last(item => item.Widget != HomeWidget.Latest).Widget == moved && !Find("HomeWidgetLater").Enabled, "A widget could not reach the last place.");
        ((CheckBox)Find("HomeWidgetVisible")).Checked = false; Require(!context.Appearance.Home.Single(item => item.Widget == moved).Visible, "Hiding a widget failed."); Pass("Home layout order and visibility");

        await page.ShowSectionAsync(4); ((NumericUpDown)Find("SaveSoundVolume")).Value = 0; await Task.Delay(400);
        Press("PreviewCue" + SaveCue.Coin); context.StopConfirmationSound(); Require(context.Appearance.SaveSoundCue == SaveCue.Coin && !Find("PreviewCue" + SaveCue.Custom).Visible && Find("PreviewCue" + SaveCue.System).Visible, "Sound tiles are wrong."); Pass("save sounds");

        var mine = context.Appearance; var pet = context.CompanionPreferences;
        Press("ResetSavesound"); Require(undo.Visible && context.Appearance.SaveSoundCue == new AppearancePreferences().SaveSoundCue && context.Appearance.IndicatorRotation == -45, "A category reset reached other categories."); Shown("custom-undo"); ((Button)undo).PerformClick();
        Require(context.Appearance == mine && !undo.Visible, "Undo did not restore the category.");
        Press("ResetAppearance"); Require(context.CompanionPreferences == new DesktopCompanionPreferences() && context.Appearance.IndicatorRotation == 0 && context.Appearance.Mascot == new AppearancePreferences().Mascot, "Full reset missed something.");
        ((Button)undo).PerformClick(); Require(context.Appearance == mine && context.CompanionPreferences == pet, "Undo did not restore everything.");
        Press("ResetAppearance"); ((CheckBox)Find("SaveNotice")).Checked = false; Require(!undo.Visible && !context.Appearance.SaveNotice, "Undo would discard a newer change."); Pass("category reset, full reset and Undo");

        File.WriteAllLines(Path.Combine(evidence, "customisation-board.txt"), passed);
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetWindowLong(nint window, int index);
}
