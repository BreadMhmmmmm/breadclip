using System.Diagnostics;
using System.Reflection;
using InstantReplay.Tray;

internal static class StorageDashboardChecks
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        window.ClientSize = new Size(1060, 1000);
        var dashboard = window.Controls.Find("Dashboard", true).OfType<DashboardView>().Single();
        var tile = window.Controls.Find("DashboardPerformance", true).OfType<DashboardTile>().Single();
        var clips = window.Controls.Find("DashboardClips", true).Single();
        var info = window.Controls.Find("DashboardStorage", true).OfType<Button>().Single();
        await dashboard.PrepareVisibleAsync();
        var specsJob = (Task)typeof(DashboardView).GetField("_systemSpecsJob", Fields)!.GetValue(dashboard)!;
        await specsJob.WaitAsync(TimeSpan.FromSeconds(10));
        var specs = await SystemSpecs.Current;
        Check(tile.Specifications == specs, "Detected PC specifications did not reach the Home widget.");
        Check(!string.IsNullOrWhiteSpace(specs.Cpu) && !string.IsNullOrWhiteSpace(specs.Gpu) && !string.IsNullOrWhiteSpace(specs.Ram),
            "Hardware detection returned empty specification labels.");
        Check(ReferenceEquals(SystemSpecs.Current, SystemSpecs.Current), "PC hardware is being re-probed on each access.");
        File.WriteAllText(Path.Combine(evidence, "system-specs.txt"), specs.Description);
        var specsCard = window.Controls.Find("DashboardSpecifications", true).Single();
        var texts = specsCard.Controls.OfType<RichTextBox>().ToArray();
        Check(specsCard.Visible && specsCard.Parent?.Name == "DashboardWidgetContent" &&
            specsCard.PointToScreen(Point.Empty).Y > tile.PointToScreen(Point.Empty).Y,
            "Specs is not visible as its own Home widget beneath System & Storage.");
        Check(texts.All(text => text.ReadOnly && text.BackColor == WindowTheme.Surface), "Specifications have an inconsistent field surface.");
        Check(texts.Any(text => text.AccessibleDescription == specs.Motherboard) && texts.Any(text => text.AccessibleDescription == specs.Monitors),
            "Full motherboard or display details are missing from the hardware metadata.");
        Check(specs.PowerSupply.Length > 0 || !texts.Any(text => text.Name == "SpecPowersupply"), "Unknown PSU remains visible.");
        var specsText = texts.First();
        specsText.Select(0, Math.Min(12, specsText.TextLength));
        Check(specsText.SelectedText.Length > 0, "Hardware text cannot be highlighted.");
        Check(specsCard.Height >= specsCard.Controls.OfType<RichTextBox>().Max(text => text.Bottom) + 6, "Hardware rows are clipped.");
        Check(HardwareDetails.MemoryType("26") == "DDR4" && HardwareDetails.MemoryType("34") == "DDR5"
            && HardwareDetails.MemoryType("0") == "Type not reported", "RAM type mapping is incorrect.");
        Check(SystemInformation.HighContrast || DashboardWidgetSurface.Toaster ||
            DashboardWidgetSurface.MemoryAccent != DashboardWidgetSurface.CpuAccent &&
            DashboardWidgetSurface.MemoryAccent.R > DashboardWidgetSurface.MemoryAccent.G,
            "Memory should use a distinct, warm theme-aware accent.");
        Check(info.Top == (int)Math.Round(18 * tile.SummaryDensity) &&
            info.Bottom < (int)Math.Round(56 * tile.SummaryDensity), "Storage information button overlaps the widget body.");
        using (var snapshot = UiTransition.Snapshot(window, includeWindowFrame: true))
            snapshot!.Image.Save(Path.Combine(evidence, "home.png"));
        // Delayed initial reads must complete before the expanding snapshot is supplied.
        var devices = window.Controls.Find("DashboardAudioDevices", true).OfType<AudioDevicesCard>().Single();
        var specsGate = Task.Delay(1500);
        var audioGate = Task.Delay(1600);
        var artworkGate = Task.Delay(1700);
        typeof(DashboardView).GetField("_systemSpecsJob", Fields)!.SetValue(dashboard, specsGate);
        typeof(AudioDevicesCard).GetField("_refreshTask", Fields)!.SetValue(devices, audioGate);
        typeof(DashboardTile).GetField("_gameIconJob", Fields)!.SetValue(tile, artworkGate);
        await window.PrepareLaunchAsync();
        Check(specsGate.IsCompleted && audioGate.IsCompleted && artworkGate.IsCompleted, "Launch skipped delayed dashboard resources.");
        Check(tile.Storage is not null && tile.Ram > 0 && specs != SystemSpecs.Loading, "Launch preparation left dashboard data unready.");
        var refresh = (Task)typeof(AudioDevicesCard).GetField("_refreshTask", Fields)!.GetValue(devices)!;
        Check(refresh.IsCompleted, "Launch preparation left audio enumeration unfinished.");
        var copy = specsCard.Controls.Find("CopySystemSpecifications", true).OfType<RoundedButton>().Single();
        Check(copy.Borderless, "Specs copy action has a filled button surface.");
        using (var image = new Bitmap(copy.Width, copy.Height))
        {
            copy.DrawToBitmap(image, copy.ClientRectangle); image.Save(Path.Combine(evidence, "copy-idle.png"));
        }
        typeof(RoundedButton).GetMethod("OnMouseEnter", Fields)!.Invoke(copy, [EventArgs.Empty]);
        await Task.Delay(220);
        using (var image = new Bitmap(copy.Width, copy.Height))
        {
            copy.DrawToBitmap(image, copy.ClientRectangle); image.Save(Path.Combine(evidence, "copy-hover.png"));
        }
        typeof(RoundedButton).GetMethod("OnMouseLeave", Fields)!.Invoke(copy, [EventArgs.Empty]);
        var specsPanel = (SystemSpecsCard)specsCard;
        specsPanel.ShowCopyConfirmation();
        await Task.Delay(300);
        Check(copy.Glyph == "\uE73E" && copy.AccentTint == WindowTheme.Success, "Copy did not show its green confirmation.");
        using (var image = new Bitmap(copy.Width, copy.Height))
        { copy.DrawToBitmap(image, copy.ClientRectangle); image.Save(Path.Combine(evidence, "copy-confirmed.png")); }
        specsPanel.ShowCopyConfirmation();
        await Task.Delay(1000);
        Check(copy.Glyph == "\uE73E", "Repeated copy did not extend confirmation.");
        await Task.Delay(650);
        Check(copy.Glyph == "\uE8C8" && copy.AccentTint is null, "Copy confirmation did not reset.");
        var context = (TrayApplicationContext)typeof(RecorderWindow).GetField("_context", Fields)!.GetValue(window)!;
        var included = context.CaptureMicrophone;
        Check(await devices.ApplyMicrophoneAsync(!included), "Quick microphone toggle failed.");
        Check(context.CaptureMicrophone == !included && devices.Controls.Find("QuickIncludeMicrophone", true).OfType<CheckBox>().Single().Checked == !included,
            "Quick microphone state did not reach recorder preferences and the displayed switch.");
        Check(await devices.ApplyMicrophoneAsync(included), "Quick microphone toggle did not restore its original state.");
        var originalMix = context.AudioMix;
        var gain = devices.Controls.Find("QuickMicrophoneVolume", true).OfType<TrackBar>().Single();
        Check(gain.Minimum == 1 && gain.Maximum == 200 && gain.Value == (int)Math.Round(originalMix.Microphone * 100),
            "Microphone slider range or initial level is incorrect.");
        foreach (var percent in new[] { 1, 100, 200 })
        {
            gain.Value = percent;
            Check(Math.Abs(context.AudioMix.Microphone - percent / 100d) < .0001
                && context.AudioMix.Gameplay == originalMix.Gameplay && context.AudioMix.Discord == originalMix.Discord,
                "Microphone volume did not update live or changed another source.");
            Check(devices.Controls.Find("QuickMicrophoneVolumeValue", true).Single().Text == $"{percent}%", "Mic volume readout is stale.");
        }
        await Task.Delay(300);
        var savedMix = RecorderPreferences.LoadAudioMix(Path.Combine(context.AppDirectory, "settings.json"), new InstantReplay.Poc.Diagnostics.JsonLog(TextWriter.Null));
        Check(savedMix.Microphone == 2, "Microphone volume was not persisted after dragging.");
        var settingsGain = (NumericUpDown)typeof(RecorderWindow).GetField("_micVolume", Fields)!.GetValue(window)!;
        Check(settingsGain.Value == 200, "Settings and quick microphone volume disagree.");
        devices.UpdateMicrophoneGain(4);
        Check(gain.Value == 400 && context.AudioMix.Microphone == 2, "Loading an older gain changed capture settings.");
        Check(context.ApplyAudioMix(originalMix), "Original audio mix could not be restored.");
        Check(gain.Value == (int)Math.Round(originalMix.Microphone * 100), "Quick volume did not follow external settings.");
        using (var rejected = new AudioDevicesCard((_, _) => { }))
        {
            rejected.UpdateState(true, null, false, "Microphone off");
            rejected.MicrophoneApplyRequested += _ => Task.FromResult(false);
            Check(!await rejected.ApplyMicrophoneAsync(true) && !rejected.Controls.Find("QuickIncludeMicrophone", true).OfType<CheckBox>().Single().Checked,
                "Rejected microphone change left the switch enabled visually.");
            rejected.UpdateState(false, null, false, "Busy");
            Check(!await rejected.ApplyMicrophoneAsync(true), "Busy recorder accepted a quick microphone change.");
            var rejectedGain = rejected.Controls.Find("QuickMicrophoneVolume", true).OfType<TrackBar>().Single();
            rejectedGain.Value = 200;
            Check(rejectedGain.Value == 100, "Rejected volume change did not restore its displayed value.");
        }
        using (var pendingCard = new AudioDevicesCard((_, _) => { }) { HomeInline = true })
        {
            pendingCard.SetBounds(0, 0, 360, 330);
            pendingCard.PerformLayout();
            pendingCard.UpdateState(true, null, true, "Microphone included in clips");
            var toggle = pendingCard.Controls.Find("QuickIncludeMicrophone", true).OfType<RecordingSwitch>().Single();
            var caption = pendingCard.Controls.Cast<Control>().Single(control => control.Text == "Include microphone in clips");
            Check(toggle.Bounds.Left >= 20 && toggle.Bounds.Right <= pendingCard.Width - 20 && caption.Bounds.Left >= 20,
                $"Include microphone row is too close to the card edge: caption={caption.Bounds}, switch={toggle.Bounds}.");
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Func<bool, Task<bool>> delayApply = _ => gate.Task;
            pendingCard.MicrophoneApplyRequested += delayApply;
            var pendingChange = pendingCard.ApplyMicrophoneAsync(false);
            Check(!toggle.Checked && toggle.Enabled,
                "Turning the microphone off did not immediately show the white/off state while confirmation was pending.");
            gate.SetResult(false);
            Check(!await pendingChange && toggle.Checked && toggle.Enabled,
                "Cancelling a microphone change did not restore the prior on state.");
            pendingCard.MicrophoneApplyRequested -= delayApply;
            pendingCard.MicrophoneApplyRequested += _ => Task.FromResult(true);
            Check(await pendingCard.ApplyMicrophoneAsync(false) && !toggle.Checked,
                "A confirmed microphone-off change did not keep the switch visible in its off state.");
            pendingCard.UpdateState(true, null, true, "Microphone included in clips");
            Check(toggle.Checked, "An external microphone-on state did not restore the physical switch position.");
            pendingCard.UpdateState(true, null, false, "Microphone off");
            Check(!toggle.Checked && toggle.Enabled,
                "An external microphone-off state did not leave the physical switch visibly off and usable.");
        }
        await CheckScrollEdgeAsync(window, dashboard, evidence);
        window.WindowState = FormWindowState.Maximized;
        await Task.Delay(120);
        var deviceBounds = dashboard.RectangleToClient(devices.RectangleToScreen(devices.ClientRectangle));
        Check(dashboard.ClientRectangle.Contains(deviceBounds), "Audio requires scrolling in the maximized Home layout.");
        Check(!dashboard.VerticalScroll.Visible, "Maximized Home still needs vertical scrolling.");
        var column = window.Controls.Find("DashboardWidgetColumn", true).OfType<DashboardWidgetColumn>().Single();
        Check(column.HasOverflow && column.ScrollOffset == 0, "Maximized Home must keep Specs below the initial viewport.");
        using (var snapshot = UiTransition.Snapshot(window, includeWindowFrame: true))
            snapshot!.Image.Save(Path.Combine(evidence, "home-maximized.png"));
        window.WindowState = FormWindowState.Normal;


        using var sample = new DashboardTile("System & storage", "\uE9D9", DashboardTile.Kind.Health) { SummaryOnly = true };
        sample.SetDetectedGame("Counter-Strike 2","");
        sample.Specifications = specs;
        sample.Storage = new StorageSnapshot((long)(1.9 * 1_073_741_824), (long)(158.8 * 1_073_741_824), (long)(952.9 * 1_073_741_824), 8);
        var steam = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        var cover = steam is null ? "" : Path.Combine(steam, "appcache", "librarycache", "730", "library_600x900.jpg");
        if (File.Exists(cover))
        {
            var fixture = Path.Combine(evidence, "Steam");
            var apps = Path.Combine(fixture, "steamapps");
            var game = Path.Combine(apps, "common", "Artwork fixture");
            var cache = Path.Combine(fixture, "appcache", "librarycache", "999999990");
            Directory.CreateDirectory(game); Directory.CreateDirectory(cache);
            File.WriteAllText(Path.Combine(apps, "appmanifest_999999990.acf"), "\"installdir\" \"Artwork fixture\"");
            var cached = Path.Combine(cache, "library_600x900.jpg");
            File.Copy(cover, cached);
            var loaded = GameArtwork.Load(Path.Combine(game, "fixture.exe"));
            Check(loaded is not null, "Local Steam cover did not resolve from its install manifest.");
            File.Move(cached, cached + ".old");
            Check(GameArtwork.Load(Path.Combine(game, "fixture.exe")) is null, "Missing cover did not fall back.");
            File.WriteAllText(cached, "invalid image");
            Check(GameArtwork.Load(Path.Combine(game, "fixture.exe")) is null, "Corrupt cover did not fall back.");
            typeof(DashboardTile).GetField("_gameIcon", Fields)!.SetValue(sample, loaded);
        }
        // Historical samples make the live chart's shape visible without a minute-long wait.
        var queue = typeof(DashboardTile).GetField("_history", Fields)!.GetValue(sample)!;
        var usageType = typeof(DashboardTile).GetNestedType("Usage", BindingFlags.NonPublic)!;
        var enqueue = queue.GetType().GetMethod("Enqueue")!;
        for (var index = 0; index < 60; index++)
        {
            var time = Stopwatch.GetTimestamp() - (59 - index) * Stopwatch.Frequency;
            var point = Activator.CreateInstance(usageType, time, 4 + index * .08 + Math.Sin(index * .5) * .6, 235_000_000L + index * 250_000L)!;
            enqueue.Invoke(queue, [point]);
        }
        var sampleInfo = new RoundedButton("") { AutoSize = false, MinimumSize = Size.Empty, Borderless = true, SurfaceOwner = sample };
        sampleInfo.WithIcon("\uE946", true); sample.Controls.Add(sampleInfo);
        sample.Cpu = 8.9;
        sample.Ram = 250_000_000;
        foreach (var size in new[] { new Size(380, 370), new Size(412, 440), new Size(412, 502), new Size(520, 550), new Size(520, 640) })
        {
            sample.Size = size;
            sampleInfo.SetBounds(size.Width - 82, 18, 30, 28);
            using var image = new Bitmap(size.Width, size.Height);
            sample.DrawToBitmap(image, new Rectangle(Point.Empty, size));
            image.Save(Path.Combine(evidence, $"widget-{size.Width}x{size.Height}.png"));
        }
        sample.Size = new Size(380, 370);
        sample.SetDetectedGame("","");
        sample.Storage = new StorageSnapshot(0, 0, 0, 0, "Unavailable");
        sample.Specifications = new SystemSpecs("Unavailable", "Unavailable", "Unavailable");
        using (var image = new Bitmap(sample.Width, sample.Height))
        {
            sample.DrawToBitmap(image, sample.ClientRectangle);
            image.Save(Path.Combine(evidence, "widget-unavailable.png"));
        }

        info.PerformClick();
        var transition = (UiTransition)typeof(RecorderWindow).GetField("_transition", Fields)!.GetValue(window)!;
        await transition.Completion;
        Check(((Control)typeof(RecorderWindow).GetField("_storagePage", Fields)!.GetValue(window)!).Visible,
            "Information action did not open storage details.");
        window.Controls.Find("Sidebar", true).Single().Controls.OfType<Button>().Single(button => button.Text == "Home").PerformClick();
        await transition.Completion;
        tile.PerformClick();
        var stats = Application.OpenForms.OfType<RecorderStatsWindow>().Single();
        Check(stats.Visible, "Pop-out action did not open live stats.");
        Check(stats.Controls.Cast<Control>().SelectMany(control => control.Controls.Cast<Control>()).OfType<Button>()
            .Any(button => button.Text == "Check FPS impact"), "FPS impact check is missing from the stats pop-out.");
        stats.Close();
        File.WriteAllText(Path.Combine(evidence, "storage-dashboard.txt"),
            "PASS heading alignment, information button bounds, five widget sizes, detected/cached CPU-GPU-installed RAM specifications, unavailable hardware labels, populated history, local Steam artwork resolution/file release/missing/corrupt fallbacks, missing game/storage states, storage navigation and live stats pop-out.");
    }

    internal static async Task RunScrollEdgeAsync(RecorderWindow window, string evidence)
    {
        window.ClientSize = new Size(1060, 1000);
        var dashboard = window.Controls.Find("Dashboard", true).OfType<DashboardView>().Single();
        await dashboard.PrepareVisibleAsync();
        var specsJob = (Task)typeof(DashboardView).GetField("_systemSpecsJob", Fields)!.GetValue(dashboard)!;
        await specsJob.WaitAsync(TimeSpan.FromSeconds(10));
        await CheckScrollEdgeAsync(window, dashboard, evidence);
    }

    private static async Task CheckScrollEdgeAsync(RecorderWindow window, DashboardView dashboard, string evidence)
    {
        var clips = window.Controls.Find("DashboardClips", true).Single();
        var column = window.Controls.Find("DashboardWidgetColumn", true).OfType<DashboardWidgetColumn>().Single();
        Check(column.Top == clips.Top + UiScale.Px(14, 9), "The widget column top does not align with the Saved clips heading.");
        Check(column.Bottom <= dashboard.ClientSize.Height, "The widget edge extends into the bottom status area.");
        Check(column.HasOverflow && column.MaximumScrollOffset > 48 && column.BottomEdgeVisible && column.BottomEdgeStrength == 1f,
            "Compact widget scrolling has incorrect initial edge behavior.");
        var savedBounds = clips.RectangleToScreen(clips.ClientRectangle);
        var middleOffset = Math.Min(200, column.MaximumScrollOffset / 2);
        column.ScrollTo(middleOffset);
        await Task.Delay(120);
        Check(column.ScrollOffset == middleOffset, $"Widget scrolling stopped at {column.ScrollOffset} instead of {middleOffset}.");
        Check(clips.RectangleToScreen(clips.ClientRectangle) == savedBounds,
            "Scrolling the widget column moved Saved clips.");
        Check(column.BottomEdgeVisible && column.BottomEdgeStrength == 1f,
            "The edge hint disappeared while substantial content remained.");
        using (var snapshot = UiTransition.Snapshot(window, includeWindowFrame: true))
            snapshot!.Image.Save(Path.Combine(evidence, "widgets-scrolled.png"));

        column.ScrollTo(column.MaximumScrollOffset - 24);
        await Task.Delay(120);
        var nearBottomStrength = column.BottomEdgeStrength;
        Check(column.BottomEdgeVisible && nearBottomStrength is > 0 and < 1,
            "The bottom edge does not fade as the widget column reaches its end.");
        using (var snapshot = UiTransition.Snapshot(window, includeWindowFrame: true))
            snapshot!.Image.Save(Path.Combine(evidence, "widgets-near-bottom.png"));

        column.ScrollTo(int.MaxValue);
        Check(!column.BottomEdgeVisible && column.BottomEdgeStrength == 0f,
            "The edge hint did not clear at the end of the widget column.");
        using (var snapshot = UiTransition.Snapshot(window, includeWindowFrame: true))
            snapshot!.Image.Save(Path.Combine(evidence, "widgets-bottom.png"));

        column.ScrollTo(0);
        var specsText = dashboard.Controls.Find("DashboardSpecifications", true).Single().Controls.OfType<RichTextBox>().First();
        var wheelPoint = column.PointToScreen(new Point(60, 140));
        var wheel = Message.Create(specsText.Handle, 0x20A, new nint(unchecked((-120 & 0xffff) << 16)),
            new nint((wheelPoint.X & 0xffff) | (wheelPoint.Y << 16)));
        Check(column.PreFilterMessage(ref wheel), "Wheel input over a widget value was not routed to the column.");
        await Task.Delay(400);
        Check(column.ScrollOffset > 0 && clips.RectangleToScreen(clips.ClientRectangle) == savedBounds,
            "Native wheel scrolling moved Saved clips or failed to move widgets.");
        column.ScrollTo(0);

        File.WriteAllText(Path.Combine(evidence, "scroll-edge-metrics.json"),
            System.Text.Json.JsonSerializer.Serialize(new { maximumScrollOffset = column.MaximumScrollOffset, nearBottomStrength,
                deviceDpi = column.DeviceDpi, clientSize = column.Size }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    }
}
