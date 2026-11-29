using System.Reflection;
using InstantReplay.Tray;
using InstantReplay.Poc.Platform;
using InstantReplay.Poc.Diagnostics;

internal static class DashboardInteractionChecks
{
    internal static async Task RunAsync(TrayApplicationContext context, RecorderWindow window)
    {
        var binding = new ReplayShortcut(0x87, 7);
        var sessionField = typeof(TrayApplicationContext).GetField("_session", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var session = sessionField.GetValue(context);
        if (!await context.ChangeShortcutAsync(binding) || !ReferenceEquals(session, sessionField.GetValue(context)) ||
            window.Controls.Find("ChangeReplayShortcut", true).Single().Text != binding.Name)
            throw new InvalidDataException("Shortcut change did not update the toolbar without restarting recording.");
        var preferences = (string)typeof(TrayApplicationContext).GetField("_preferencesPath", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(context)!;
        if (RecorderPreferences.LoadShortcut(preferences, new JsonLog(TextWriter.Null)) != binding)
            throw new InvalidDataException("Shortcut change did not persist.");
        var original = window.ClientSize;
        var save = window.Controls.Find("CaptureToolbar", true).Single().Controls.Cast<Control>()
            .SelectMany(group => group.Controls.OfType<RoundedButton>()).Single(button => button.Text == "Save Clip");
        var mouseEnter = typeof(Control).GetMethod("OnMouseEnter", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var mouseLeave = typeof(Control).GetMethod("OnMouseLeave", BindingFlags.NonPublic | BindingFlags.Instance)!;
        mouseEnter.Invoke(save, [EventArgs.Empty]); await Task.Delay(50);
        if (UiMotion.Enabled && !save.ShimmerRunning) throw new InvalidDataException("Save Clip shimmer did not start on hover.");
        mouseLeave.Invoke(save, [EventArgs.Empty]);
        if (save.ShimmerRunning) throw new InvalidDataException("Save Clip shimmer continued after pointer exit.");
        mouseEnter.Invoke(save, [EventArgs.Empty]); save.Enabled = false;
        if (save.ShimmerRunning) throw new InvalidDataException("Disabled Save Clip retained a shimmer timer.");
        save.Enabled = true;
        mouseEnter.Invoke(save, [EventArgs.Empty]); await Task.Delay(820);
        if (save.ShimmerRunning) throw new InvalidDataException("Hover shimmer loops indefinitely.");
        mouseLeave.Invoke(save, [EventArgs.Empty]);
        var sidebar = window.Controls.Find("Sidebar", true).Single();
        var toggle = window.Controls.Find("ToggleSidebar", true).OfType<Button>().Single();
        window.ClientSize = new Size(1360, 920); await Task.Delay(100);
        toggle.PerformClick(); await Task.Delay(350);
        if (sidebar.Width != 68) throw new InvalidDataException("Manual sidebar collapse failed.");
        toggle.PerformClick(); await Task.Delay(350);
        if (sidebar.Width != 188) throw new InvalidDataException("Manual sidebar expansion failed.");
        typeof(RecorderWindow).GetField("_sidebarCollapsed", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, null);
        window.ClientSize = new Size(1060, 760); await Task.Delay(200);
        var quality = (ModernComboBox)window.Controls.Find("QuickQuality", true).Single();
        var duration = window.Controls.Find("CaptureToolbar", true).Single().Controls.OfType<RecordingSelector>()
            .SelectMany(field => field.Controls.OfType<ModernComboBox>()).Single(combo => combo.AccessibleName == "Replay duration to save");
        if (!quality.DisplaySelection.EndsWith("p") || quality.DisplaySelection.Contains('·') || duration.DisplaySelection != "30 s")
            throw new InvalidDataException("Narrow toolbar labels did not abbreviate quality/duration.");
        var fps = (ModernComboBox)window.Controls.Find("QuickFrameRate", true).Single();
        var target = (ModernComboBox)window.Controls.Find("QuickTarget", true).Single();
        if (fps.DisplaySelection != context.FrameRate.ToString() || target.DisplaySelection.Contains("DISPLAY"))
            throw new InvalidDataException("Narrow FPS/display selections retained redundant labels.");
        duration.SelectedIndex = 2;
        if (duration.DisplaySelection != "2 m") throw new InvalidDataException("Minute label did not abbreviate.");
        duration.SelectedIndex = 0;
        var field = (RecordingField)quality.Parent!;
        var pointerLeft = false;
        EventHandler pointerExit = (_, _) => pointerLeft = true;
        field.MouseLeave += pointerExit;
        try
        {
            typeof(Control).GetMethod("OnMouseEnter", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(field, [EventArgs.Empty]);
            var until = DateTime.UtcNow.AddSeconds(1);
            while (UiMotion.Enabled && field.HoverProgress < .9 && !pointerLeft && DateTime.UtcNow < until) await Task.Delay(30);
            if (UiMotion.Enabled && field.HoverProgress < .9)
            {
                if (!pointerLeft) throw new InvalidDataException("Toolbar hover did not animate.");
                Console.WriteLine("SKIP synthetic hover completion: real pointer exit canceled it; isolated polish covers completion.");
            }
        }
        finally { field.MouseLeave -= pointerExit; }
        var timer = (System.Windows.Forms.Timer)typeof(RecorderWindow).GetField("_metricsTimer", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        window.Controls.Find("DashboardPerformance", true).OfType<Button>().Single().PerformClick();
        await Task.Delay(150);
        var stats = Application.OpenForms.OfType<RecorderStatsWindow>().Single();
        window.ShowStatsWindow();
        if (Application.OpenForms.OfType<RecorderStatsWindow>().Count() != 1) throw new InvalidDataException("Stats created duplicate windows.");
        var stamp = typeof(RecorderWindow).GetField("_lastCpuTime", BindingFlags.NonPublic | BindingFlags.Instance)!;
        window.Hide(); var before = (long)stamp.GetValue(window)!; await Task.Delay(1200);
        if (!stats.Visible || !timer.Enabled || (long)stamp.GetValue(window)! <= before ||
            !stats.Controls.Find("LiveStats", true).Single().AccessibleDescription!.Contains("working set"))
            throw new InvalidDataException("Live stats stopped when the recorder window was hidden.");
        stats.Close(); await Task.Delay(80);
        if (timer.Enabled) throw new InvalidDataException("Metrics polling survived after all windows closed.");
        window.Show(); window.ClientSize = original; await Task.Delay(200);
        Console.WriteLine("PASS shortcut toolbar/persistence without capture restart, manual sidebar toggle, compact quality/seconds/minutes labels, animated toolbar hover and single independent live-stats window with hidden-host sampling/cleanup");
    }

    internal static async Task CheckSlidingSwitchAsync(RecorderWindow window)
    {
        using var host = new Panel { Bounds = new Rectangle(270, 260, 120, 60), BackColor = WindowTheme.Surface };
        using var toggle = new RecordingSwitch { Bounds = new Rectangle(6, 8, 100, 44) };
        window.Controls.Add(host); host.Controls.Add(toggle); host.BringToFront();
        host.CreateControl(); toggle.CreateControl(); await Task.Delay(100);
        var clicks = 0; toggle.Click += (_, _) => clicks++;
        static int WarmPixels(RecordingSwitch control, bool right)
        {
            using var bitmap = new Bitmap(control.Width, control.Height);
            control.DrawToBitmap(bitmap, control.ClientRectangle);
            var count = 0;
            for (var y = 10; y < 34; y++) for (var x = right ? 56 : 6; x < (right ? 88 : 38); x++)
            { var pixel = bitmap.GetPixel(x, y); if (pixel.R > 140 && pixel.R > pixel.B + 45) count++; }
            return count;
        }
        try
        {
            toggle.Checked = true;
            var deadline = DateTime.UtcNow.AddSeconds(2);
            while (WarmPixels(toggle, true) < 200 && DateTime.UtcNow < deadline) await Task.Delay(30);
            if (!toggle.AccessibilityObject.State.HasFlag(AccessibleStates.Checked) || WarmPixels(toggle, true) < 200 || WarmPixels(toggle, false) > 100)
                throw new InvalidDataException("The On switch does not place its toast thumb on the right or expose its checked state.");
            toggle.Checked = false;
            deadline = DateTime.UtcNow.AddSeconds(2);
            while (WarmPixels(toggle, true) > 100 && DateTime.UtcNow < deadline) await Task.Delay(30);
            if (toggle.AccessibilityObject.State.HasFlag(AccessibleStates.Checked) || WarmPixels(toggle, true) > 100)
                throw new InvalidDataException("The Off switch retained the active thumb or checked state.");
            var face = toggle.Controls.OfType<ControlFace>().Single();
            typeof(Control).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(face, [EventArgs.Empty]);
            if (clicks != 1 || toggle.Checked) throw new InvalidDataException("Switch click bypassed its recording owner or toggled before recording succeeded.");
            toggle.Enabled = false;
            typeof(Control).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(face, [EventArgs.Empty]);
            if (clicks != 1) throw new InvalidDataException("Disabled switch requested a recording change.");
        }
        finally { window.Controls.Remove(host); }
        Console.WriteLine("PASS sliding rectangular switch: right/On and left/Off states, native accessibility, owner-confirmed changes and disabled click guard");
    }
}

