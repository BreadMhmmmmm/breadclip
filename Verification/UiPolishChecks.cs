using System.Reflection;
using InstantReplay.Poc.Encoding;
using InstantReplay.Tray;

internal static class UiPolishChecks
{
    private static IEnumerable<Control> Descendants(Control parent) => parent.Controls.Cast<Control>().SelectMany(child => new[] { child }.Concat(Descendants(child)));
    private static IEnumerable<Control> Parents(Control c){for(var p=c.Parent;p is not null;p=p.Parent)yield return p;}
    internal static async Task CheckEditorButtonsAsync(RecorderWindow window)
    {
        var all = Descendants(window).ToArray();
        var actions = (TableLayoutPanel)all.Single(control => control.Name == "EditorActions");
        var share = all.OfType<Button>().Single(control => control.Text == "Compress Clip");
        if (window.Icon is null || all.OfType<BreadMark>().Any() || share.Parent?.Name != "EditorShareAction" || !share.Visible)
            throw new InvalidDataException($"Share footer unavailable: parent={share.Parent?.Name}, visible={share.Visible}, bounds={share.Bounds}; ancestors="+string.Join(" / ",Parents(share).Select(p=>$"{p.Name}:{p.Visible}:{p.Bounds}")));
        var master = all.OfType<TrackBar>().Single(control => control.Name == "EditedMasterVolume");
        var percent = all.OfType<NumericUpDown>().Single(control => control.Name == "Edited clip audio volume");
        var gain = percent.Value;
        master.Value = 73;
        if (percent.Value != 73 || Math.Abs(window.Editor.Timeline.Gain - .73) > .0001) throw new InvalidDataException("Master slider is not bound to the existing edit gain.");
        percent.Value = 81.5m;
        if (master.Value != 82 || percent.Value != 81.5m || Math.Abs(window.Editor.Timeline.Gain - .815) > .0001) throw new InvalidDataException("Master slider rounded an existing exact gain.");
        percent.Value = gain;
        var original = window.ClientSize;
        foreach (var size in new[] { new Size(1060, 760), new Size(1360, 920) })
        {
            window.ClientSize = size; await Task.Delay(80);
            foreach (var button in Descendants(window).OfType<RoundedButton>().Where(button => button.Visible))
            {
                for (var parent = button.Parent; parent is not null && parent != window; parent = parent.Parent)
                {
                    if (parent is ScrollableControl { AutoScroll: true }) break; // Tools may intentionally be outside the scroll viewport.
                    var rect = parent.RectangleToClient(button.RectangleToScreen(button.ClientRectangle));
                    if (rect.Left < 0 || rect.Top < 0 || rect.Right > parent.ClientSize.Width || rect.Bottom > parent.ClientSize.Height)
                        throw new InvalidDataException($"Editor button clipped at {size}: {button.Text}, {rect}, parent {parent.GetType().Name} {parent.ClientSize}");
                }
            }
        }
        window.ClientSize = original;
    }
    internal static async Task RunAsync(RecorderWindow window)
    {
        var controls = Descendants(window).ToArray();
        if (controls.OfType<BreadMark>().Any() || window.Icon is null) throw new InvalidDataException("The removed mascot remains or the app has no native brand icon.");
        await CheckDashboardAsync(window, controls);
        ControlPaintChecks.Run(window);
        if (!RecordingQuality.Qhd.Label().StartsWith("High", StringComparison.Ordinal)) throw new InvalidDataException("The 1440p preset is not labeled High.");
        var estimate = RecorderWindow.EstimatedReplayBytes(RecordingQuality.Balanced, 30, 30, 2);
        if (estimate != 16_846_800 || estimate >= RecorderWindow.EstimatedReplayBytes(RecordingQuality.Balanced, 240, 30, 2) ||
            RecorderWindow.EstimatedReplayBytes(RecordingQuality.Balanced, 30, 60, 2) != estimate * 2 ||
            RecorderWindow.EstimatedReplayBytes(RecordingQuality.Qhd, 144, 30, 2) <= estimate)
            throw new InvalidDataException("Replay size estimates do not follow the encoded video/audio bitrate and duration.");
        var quality = controls.OfType<ComboBox>().Single(control => control.Name == "QuickQuality");
        var fps = controls.OfType<ComboBox>().Single(control => control.Name == "QuickFrameRate");
        var selectorFace = quality.Parent!.Controls.OfType<ControlFace>().Single();
        typeof(Control).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(selectorFace, [new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0)]);
        await Task.Delay(40);
        if (!quality.DroppedDown) throw new InvalidDataException("The styled selector face did not open its native dropdown.");
        quality.DroppedDown = false;
        fps.SelectedItem = 240; quality.SelectedItem = RecordingQuality.Qhd;
        if (fps.Items.Contains(240) || !Equals(fps.SelectedItem, 144)) throw new InvalidDataException("1440p allowed an unsupported 240 FPS selection.");
        quality.SelectedItem = RecordingQuality.Balanced;
        if (!fps.Items.Contains(240)) throw new InvalidDataException("1080p lost its 240 FPS option.");
        window.ReloadSettings();
        controls.OfType<Button>().Single(button => button.Text == "Settings").PerformClick(); await Task.Delay(250);
        var page = (ScrollableControl)controls.Single(control => control.Name == "SettingsPage");
        var layout = controls.Single(control => control.Name == "SettingsLayout");
        var mic = controls.OfType<CheckBox>().Single(control => control.Name == "MicrophoneEnabled");
        var face = mic.Controls.OfType<ControlFace>().Single(); var initial = mic.Checked;
        typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(face, [EventArgs.Empty]);
        if (mic.Checked == initial) throw new InvalidDataException("The styled microphone toggle did not toggle.");
        mic.Checked = initial;
        var original = window.ClientSize;
        foreach (var size in new[] { new Size(1060, 760), new Size(1360, 920) })
        {
            window.ClientSize = size; await Task.Delay(60);
            foreach (var toolbar in controls.Where(control => control.Name == "CaptureToolbar"))
            {
                foreach (Control child in toolbar.Controls)
                    if (child.Visible && (child.Bottom > toolbar.ClientSize.Height || child.Right > toolbar.ClientSize.Width))
                        throw new InvalidDataException($"Capture toolbar clips {child.AccessibleName ?? child.Text}: {child.Bounds} in {toolbar.ClientSize}");
                var sizeLabel = controls.Single(control => control.Name == "ReplaySizeEstimate");
                var save = controls.OfType<Button>().Single(control => control.Text == "Save Clip");
                if (sizeLabel.Parent is not RecordingEstimate field || field.Parent != save.Parent!.Parent || field.Right > save.Parent.Left || field.Bottom > save.Parent.Bottom)
                    throw new InvalidDataException("The estimate is not a matching field before the save action.");
            }
            var children = layout.Controls.Cast<Control>().Where(control => control.Visible && control.Width > 0 && control.Height > 0).ToArray();
            for (var a = 0; a < children.Length; a++)
            {
                if (children[a].Bottom > layout.Height - layout.Padding.Bottom + 1) throw new InvalidDataException("The settings content ends outside its scrollable layout.");
                for (var b = a + 1; b < children.Length; b++)
                    if (children[a].Bounds.IntersectsWith(children[b].Bounds)) throw new InvalidDataException($"Settings overlap: {children[a].Text} / {children[b].Text}");
            }
            foreach(var section in children.OfType<FormSection>())
                foreach(var label in section.Rows.Controls.OfType<Label>().Where(label=>section.Rows.GetColumnSpan(label)==2))
                    if(label.MaximumSize.Width < section.Width-100)throw new InvalidDataException("Full-width section text retained a narrow pre-layout measurement.");
            var last = children.OrderBy(control => control.Bottom).Last();
            page.ScrollControlIntoView(last); await Task.Delay(40);
            var visible = page.RectangleToClient(last.RectangleToScreen(last.ClientRectangle));
            if (visible.Bottom > page.ClientSize.Height + 1 || visible.Top < 0) throw new InvalidDataException("The last settings text cannot be scrolled fully into view.");
        }
        window.ClientSize = original;
        var transition = controls.OfType<UiTransition>().Single();
        if (UiMotion.Enabled)
        {
            // A completion-frame update may replace its own animation. The old
            // tick must not stop the replacement or invoke its completion early.
            using (var motion = new UiMotion())
            {
                var replaced = false; var finished = false; var stale = false;
                motion.Start(20, t =>
                {
                    if (t != 1) return;
                    replaced = true; motion.Start(90, _ => { }, () => finished = true);
                }, () => stale = true);
                await Task.Delay(250);
                if (!replaced || !finished || stale || motion.Running) throw new InvalidDataException("Retargeting an animation from its final frame lost the replacement.");
            }
            var pressTarget = controls.OfType<RoundedButton>().Single(button => button.Text == "Settings");
            using (var press = new PressMotion(pressTarget))
            {
                typeof(Control).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(pressTarget, [new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0)]);
                await Task.Delay(50);
                if (press.Progress <= 0) throw new InvalidDataException("Press feedback did not animate.");
                typeof(Control).GetMethod("OnLostFocus", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(pressTarget, [EventArgs.Empty]);
                await Task.Delay(200);
                if (press.Progress != 0) throw new InvalidDataException("Focus loss left a button visually pressed.");
            }
            var root = window.Controls.OfType<TableLayoutPanel>().Single();
            var opening = transition.Prepare(root, loading: true);
            if (transition.Animating || !transition.CoversNativeVideo) throw new InvalidDataException("Loading must preserve the outgoing view without an idle animation.");
            await Task.Delay(70);
            if (transition.Entering) throw new InvalidDataException("Incoming page appeared before loading completed.");
            if (!await transition.WaitForExitAsync(opening)) throw new InvalidDataException("Outgoing animation was canceled unexpectedly.");
            await Task.Delay(180); // Delayed media stays covered after the outgoing animation.
            if (!transition.CoversNativeVideo || transition.Entering || transition.Animating) throw new InvalidDataException("Slow loading exposed its unfinished native page or kept an idle animation timer running.");
            var reveal = transition.RevealAsync(root, opening); await Task.Delay(70);
            if (!transition.Entering || !transition.Animating || !transition.CoversNativeVideo) throw new InvalidDataException("Reveal did not animate under the native cover.");
            await transition.RevealAsync(root, opening); // Late analysis must not restart the reveal.
            await reveal;
            await Task.Delay(500);
            if (transition.Visible || transition.CoversNativeVideo || transition.Animating) throw new InvalidDataException("Reveal left a cover/timer alive.");
            var closing = transition.Prepare(root);
            var canceled = transition.WaitForExitAsync(closing);
            var replacement = transition.Prepare(root);
            if (await canceled) throw new InvalidDataException("Superseded navigation continued opening stale media.");
            transition.Cancel();
            if (await transition.WaitForExitAsync(replacement) || transition.CoversNativeVideo) throw new InvalidDataException("Cancellation retained an owned transition window.");
        }
        var completed = transition.CompletedAnimations;
        controls.OfType<Button>().Single(button => button.Text == "Home").PerformClick(); await Task.Delay(750);
        if (UiMotion.Enabled && (transition.CompletedAnimations <= completed || transition.Visible || transition.Animating)) throw new InvalidDataException("Navigation did not complete and release its transition surface.");
        // Verify the old four-million-pixel skip on a large window, independent of physical screen size.
        using (var surface = new GlassPanel { Size = new Size(2700, 1600) })
        using (var largeTransition = new UiTransition())
        {
            window.Controls.Add(surface); surface.CreateControl();
            var version = largeTransition.Prepare(surface);
            if (UiMotion.Enabled && version == 0) throw new InvalidDataException("Large-window navigation still skips transitions.");
            largeTransition.Cancel(); window.Controls.Remove(surface);
        }
        controls.OfType<RoundedButton>().Single(button => button.Text == "Clips").PerformClick(); await Task.Delay(650);
        if (controls.OfType<BreadMark>().Any()) throw new InvalidDataException("Clips has decorative mascot content.");
        var browse = controls.Single(control => control.Name == "LibraryToolbar");
        foreach (var target in new[] { browse, (Control)window.Gallery })
            for (var child = target; child.Parent is { } parent && parent != window; child = parent)
            {
                if (!parent.ClientRectangle.Contains(child.Bounds))
                    throw new InvalidDataException($"Library viewport overflow: {child.GetType().Name} {child.Name} {child.Bounds}; parent {parent.GetType().Name} {parent.Name} {parent.ClientRectangle}.");
            }
        foreach (var size in new[] { new Size(1060, 760), new Size(1360, 920) })
        {
            window.ClientSize = size; await Task.Delay(60);
            foreach (Control child in browse.Controls)
                if (child.Visible && !browse.ClientRectangle.Contains(child.Bounds)) throw new InvalidDataException("Library search/sort controls clip after resizing.");
        }
        window.ClientSize = original;
        var gallery = window.Gallery; var clips = gallery.Clips.ToArray();
        gallery.SetClips(Enumerable.Repeat(clips.First(), 40).ToArray()); gallery.AutoScrollPosition = Point.Empty;
        gallery.PerformLayout(); await Task.Delay(100); // Commit restored viewport/scrollbars before injecting a wheel gesture.
        var wheel = typeof(Control).GetMethod("OnMouseWheel", BindingFlags.Instance | BindingFlags.NonPublic)!;
        wheel.Invoke(gallery, [new HandledMouseEventArgs(MouseButtons.None, 0, 50, 50, -120)]); await Task.Delay(70);
        var first = -gallery.AutoScrollPosition.Y;
        wheel.Invoke(gallery, [new HandledMouseEventArgs(MouseButtons.None, 0, 50, 50, -120)]); await Task.Delay(750);
        if (UiMotion.Enabled && (first <= 0 || first >= 120) || -gallery.AutoScrollPosition.Y != 240) throw new InvalidDataException($"Wheel momentum/retargeting failed: {first}, {-gallery.AutoScrollPosition.Y}.");
        gallery.SetClips(clips); gallery.AutoScrollPosition = Point.Empty;
        var search = controls.OfType<SearchField>().Single(); search.Text = "no such clip";
        if (gallery.Clips.Count != 0) throw new InvalidDataException("Rounded search does not filter clips.");
        search.Text = "";
        if (gallery.Clips.Count != clips.Length) throw new InvalidDataException("Clearing rounded search does not restore clips.");
        controls.OfType<Button>().Single(button => button.Text == "Home").PerformClick(); await Task.Delay(650);
        await NavigationMotionChecks.RunAsync(window);
        Console.WriteLine("PASS Max quality/FPS guard, accurate estimates, unclipped capture controls, rounded search, wheel momentum, interrupted motion, press release, completed large-window transitions and settings layout");
    }
    private static async Task CheckDashboardAsync(RecorderWindow window, Control[] controls)
    {
        var original = window.ClientSize;
        var dashboard = controls.OfType<DashboardView>().Single();
        var sidebar = controls.Single(control => control.Name == "Sidebar");
        var toolbar = controls.Single(control => control.Name == "CaptureToolbar");
        var estimate = controls.Single(control => control.Name == "ReplaySizeEstimate");
        var save = controls.OfType<Button>().Single(button => button.Text == "Save Clip");
        foreach (var size in new[] { new Size(1044, 760), new Size(1060, 760), new Size(1180, 920), new Size(1360, 920) })
        {
            window.ClientSize = size; await Task.Delay(100);
            var compact = size.Width < 1180;
            if (sidebar.Width != (compact ? 68 : 188)) throw new InvalidDataException($"Sidebar did not collapse at {window.ClientSize}: {sidebar.Width}, expected {(compact ? 68 : 188)}. Shell {sidebar.Parent!.Bounds}, columns {((TableLayoutPanel)sidebar.Parent).ColumnStyles[0].Width}, visible {sidebar.Visible}, nav compact {sidebar.Controls.OfType<RoundedButton>().First().CompactNavigation}.");
            foreach (var nav in sidebar.Controls.OfType<RoundedButton>().Where(button => button.Name != "ToggleSidebar"))
                if (nav.CompactNavigation != compact || !sidebar.ClientRectangle.Contains(nav.Bounds)) throw new InvalidDataException("Sidebar navigation clipped.");
            foreach (Control child in toolbar.Controls)
                if (child.Visible && !toolbar.ClientRectangle.Contains(child.Bounds))
                    throw new InvalidDataException($"Recording selector clips or wraps at {size}: {child.Bounds} / {toolbar.ClientRectangle}");
            var saveGroup = save.Parent!;
            if (saveGroup.Top != 0) throw new InvalidDataException("Save Clip wrapped underneath the recording deck.");
            if (estimate.Parent is not RecordingEstimate { Top: 72, Height: 44 } || save.Top != 0 ||
                save.Height != RecordingToolbar.DeckHeight || saveGroup.Width != save.Width || toolbar.Controls.OfType<RecordingField>().Count() != 7)
                throw new InvalidDataException("Estimate is not a peer field or Save does not match the deck height.");
            var targetField = controls.OfType<RecordingTargetSelector>().Single();
            var recordField = controls.OfType<RecordingSwitch>().Single().Parent!;
            var shortcutField = controls.Single(control => control.Name == "ChangeReplayShortcut").Parent!;
            if (recordField.Top != 12 || targetField.Top != recordField.Top || shortcutField.Top != recordField.Top ||
                toolbar.Controls.OfType<RecordingSelector>().Any(field => field.Top != 72))
                throw new InvalidDataException("Recording status/target/shortcut and replay settings lost their two-level hierarchy.");
            foreach (var field in toolbar.Controls.OfType<RecordingField>())
                foreach (Control child in field.Controls)
                    if (!field.ClientRectangle.Contains(child.Bounds)) throw new InvalidDataException("A recording field clips its value.");
            if (toolbar is not RecordingToolbar bar || bar.SettingsBounds.Right >= saveGroup.Left ||
                bar.Controls.OfType<RecordingField>().Last() is not RecordingEstimate)
                throw new InvalidDataException("Settings surface does not end at Estimate before the separate Save action.");
            var lowerFields = bar.Controls.OfType<RecordingField>().Where(field => field.Top == 72).OrderBy(field => field.Left).ToArray();
            for (var index = 1; index < lowerFields.Length; index++)
                if (lowerFields[index].Left - lowerFields[index - 1].Right < 16)
                    throw new InvalidDataException("A recording field crowds its separator.");
            var point = save.PointToScreen(new Point(save.Width / 2, save.Height / 2));
            Control hit = window;
            while (hit.GetChildAtPoint(hit.PointToClient(point), GetChildAtPointSkip.Invisible) is { } next && next != hit) hit = next;
            if (hit != save) throw new InvalidDataException($"Save Clip hit area is covered by {hit.GetType().Name} {hit.Name}.");
            var quickQuality = controls.OfType<ComboBox>().Single(control => control.Name == "QuickQuality");
            quickQuality.SelectedItem = RecordingQuality.Compact; await Task.Delay(40);
            var visibleTools = toolbar.Controls.Cast<Control>().Where(child => child.Visible).ToArray();
            for (var first = 0; first < visibleTools.Length; first++)
                for (var second = first + 1; second < visibleTools.Length; second++)
                    if (visibleTools[first].Bounds.IntersectsWith(visibleTools[second].Bounds))
                        throw new InvalidDataException("Pending Apply action overlaps a selector or Save Clip.");
            window.ReloadSettings();
            var audio = controls.OfType<AudioDevicesCard>().Single();
            var health = controls.Single(control => control.Name == "DashboardPerformance");
            var clipSummary = controls.Single(control => control.Name == "DashboardClips");
            var homeClips = (ClipGallery)controls.Single(control => control.Name == "DashboardSavedClips");
            var narrowDashboard = dashboard.ClientSize.Width < 1100;
            if (clipSummary.Height < 280 || homeClips.Clips.Count != Math.Min(Math.Min(15, homeClips.DashboardCapacity), window.Gallery.Clips.Count))
                throw new InvalidDataException("Saved clips lost its larger area or bounded recent-clip preview.");
            if (homeClips.Clips.Count > 0)
            {
                homeClips.SelectPath(homeClips.Clips[^1].Path);
                var lastCard = homeClips.RectangleToClient(homeClips.AccessibilityObject.GetChild(homeClips.Clips.Count - 1)!.Bounds);
                if (!homeClips.ClientRectangle.Contains(lastCard) || homeClips.MoreBelow) throw new InvalidDataException("The final clip cannot scroll clear of the bottom fade.");
                homeClips.SelectPath(homeClips.Clips[0].Path);
            }
            var utility = controls.Single(control => control.Name == "DashboardUtilityBand");
            if(controls.Any(control=>control.Name=="DashboardRecent"))
                throw new InvalidDataException("Retired Latest clip widget remains on Home.");
            if(dashboard.ClientSize.Width>=760 ? health.Left<=clipSummary.Right || audio.Left!=health.Left || audio.Top<health.Bottom : audio.Top<health.Bottom)
                throw new InvalidDataException("Home system/audio grouping is broken.");
            foreach (Control child in audio.Controls)
                if (!audio.ClientRectangle.Contains(child.Bounds)) throw new InvalidDataException("An audio-device selector is clipped.");
            if (!estimate.Parent!.ClientRectangle.Contains(estimate.Bounds) || !save.Parent!.ClientRectangle.Contains(save.Bounds) || estimate.RectangleToScreen(estimate.ClientRectangle).IntersectsWith(save.RectangleToScreen(save.ClientRectangle)))
                throw new InvalidDataException("Replay estimate and Save overlap.");
            for (Control child = save; child.Parent is { } parent && parent != window; child = parent)
                if (!parent.ClientRectangle.Contains(child.Bounds))
                    throw new InvalidDataException($"Save Clip is clipped by {parent.GetType().Name} at {size}: {child.Bounds} / {parent.ClientRectangle}.");

            var tiles = Descendants(dashboard).OfType<DashboardTile>().ToArray();
            for (var a = 0; a < tiles.Length; a++)
                for (var b = a + 1; b < tiles.Length; b++)
                    if (tiles[a].RectangleToScreen(tiles[a].ClientRectangle).IntersectsWith(tiles[b].RectangleToScreen(tiles[b].ClientRectangle))) throw new InvalidDataException("Dashboard panels overlap.");
            if (dashboard.ClientSize.Width>=760 && clipSummary.Width <= dashboard.MetricsBounds.Width)
                throw new InvalidDataException("Saved clips is not the primary wide-screen content area.");
        }
        // Cover the actual maximize/restore path, not just normal-window widths.
        foreach(var state in new[]{FormWindowState.Maximized,FormWindowState.Normal,FormWindowState.Maximized,FormWindowState.Normal})
        {
            window.WindowState=state;await Task.Delay(180);
            dashboard.PerformLayout();await Task.Delay(40);
            if(dashboard.ClientSize.Width>=1000)
            {
                var tileControls=Descendants(dashboard).OfType<DashboardTile>().Where(tile=>tile.Name!="DashboardPerformance").ToArray();
                var right=tileControls.Max(tile=>dashboard.RectangleToClient(tile.RectangleToScreen(tile.ClientRectangle)).Right);
                if(Math.Abs(right-dashboard.ClientSize.Width)>4)throw new InvalidDataException($"Dashboard leaves unused width after {state}: right={right}, viewport={dashboard.ClientSize}.");
                var grid=dashboard.Controls.Cast<Control>().Single();
                if(Math.Abs(grid.Height-dashboard.ClientSize.Height)>4)throw new InvalidDataException("Dashboard grid does not fill maximized viewport height.");
            }
        }
        if(window.Font.Name!="Inter"||!UiFonts.Family.IsStyleAvailable(FontStyle.Bold))throw new InvalidDataException("Bundled Inter typography fell back to a system face.");
        var quality = controls.OfType<ComboBox>().Single(control => control.Name == "QuickQuality");
        var apply = controls.OfType<Button>().Single(button => button.Text == "Apply recording");
        quality.SelectedItem = RecordingQuality.Compact;
        if (!apply.Visible) throw new InvalidDataException("Changed quick settings lost their explicit Apply action.");
        window.ReloadSettings(); window.ClientSize = original;
        await Task.Delay(250); // Let the final restore/layout settle before sampling animation.
        Console.WriteLine("PASS responsive sidebar, stacked dashboard, aligned selectors, estimate/save bounds and explicit settings Apply");
    }
}

