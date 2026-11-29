using System.Reflection;
using System.Runtime.InteropServices;
using InstantReplay.Tray;

internal static class CopyDockChecks
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(nint window);
    private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Fields)!.GetValue(owner)!;
    private static void Check(bool condition, string reason) { if (!condition) throw new InvalidDataException(reason); }

    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        var specs = window.Controls.Find("DashboardSpecifications", true).OfType<SystemSpecsCard>().Single();
        var copy = specs.Controls.Find("CopySystemSpecifications", true).OfType<RoundedButton>().Single();
        specs.ShowCopyConfirmation();
        await Task.Delay(100);
        var halfway = Field<double>(specs, "_copyProgress");
        Check(!UiMotion.Enabled || halfway is > 0 and < 1, "Copy icon skipped its intermediate geometry.");
        using (var image = new Bitmap(copy.Width, copy.Height))
        { copy.DrawToBitmap(image, copy.ClientRectangle); image.Save(Path.Combine(evidence, "copy-morph.png")); }
        await Task.Delay(230);
        Check(Field<double>(specs, "_copyProgress") == 1, "Copy icon did not finish its tick.");
        typeof(System.Windows.Forms.Timer).GetMethod("OnTick", Fields)!.Invoke(Field<System.Windows.Forms.Timer>(specs, "_copyReset"), [EventArgs.Empty]);
        await Task.Delay(100);
        Check(!UiMotion.Enabled || Field<double>(specs, "_copyProgress") is > 0 and < 1, "Copy icon did not morph back.");
        await Task.Delay(230);
        Check(copy.Glyph == "\uE8C8" && Field<double>(specs, "_copyProgress") == 0, "Copy icon did not restore.");

        var transition = Field<UiTransition>(window, "_transition");
        var openingFrames = 0;
        void OpeningPresented(object? sender, EventArgs args) { if (transition.Kind == NavigationMotion.Inline) openingFrames++; }
        transition.FramePresented += OpeningPresented;
        Console.WriteLine("Opening replay pop-out.");
        window.ShowCaptureControls();
        Console.WriteLine("Replay pop-out shown.");
        await transition.Completion.WaitAsync(TimeSpan.FromSeconds(8));
        transition.FramePresented -= OpeningPresented;
        Check(!UiMotion.Enabled || openingFrames > 5, "Recording controls popped out without intermediate frames.");
        using var popout = Application.OpenForms.OfType<CaptureControlsWindow>().Single();
        var toolbar = popout.Controls.Find("CaptureToolbar", true).OfType<RecordingToolbar>().Single();
        Check(!popout.Modal && popout.Owner is null && !popout.TopMost, "Pop-out cannot be independently stacked.");
        Check(IsWindowEnabled(window.Handle) && IsWindowEnabled(popout.Handle), "A replay window is disabled.");
        window.TopMost = false;
        window.Activate();
        window.BringToFront();
        var hit = popout.PointToScreen(new Point(popout.ClientSize.Width / 2, popout.ClientSize.Height / 2));
        if (window.RectangleToScreen(window.ClientRectangle).Contains(hit))
            Check(Control.FromChildHandle(WindowFromPoint(hit))?.FindForm() == window, "Overlapping pop-out blocks the active main window.");
        var pending = typeof(RecorderWindow).GetField("_updatePopupPending", Fields)!;
        var available = typeof(RecorderWindow).GetField("_availableUpdate", Fields)!;
        available.SetValue(window, new AppRelease(new Version(99, 0), new Uri("https://github.com/"), 1, "", "Fixture update"));
        pending.SetValue(window, true);
        var showUpdate = typeof(RecorderWindow).GetMethod("ShowUpdatePopupAsync", Fields)!;
        await ((Task)showUpdate.Invoke(window, null)!).WaitAsync(TimeSpan.FromSeconds(3));
        Check(Field<bool>(window, "_updatePopupPending") && IsWindowEnabled(window.Handle) && IsWindowEnabled(popout.Handle),
            "The pending update blocked the main window or replay pop-out.");
        pending.SetValue(window, false);
        Console.WriteLine("Both native windows can receive input.");
        var sidebarWhileOpen = window.Controls.Find("Sidebar", true).Single();
        sidebarWhileOpen.Controls.OfType<Button>().Single(button => button.Text == "Clips").PerformClick();
        await transition.Completion.WaitAsync(TimeSpan.FromSeconds(8));
        Check(window.Gallery.Visible && popout.Visible && toolbar.FindForm() == popout, "Main navigation interrupted the replay pop-out.");
        popout.Activate();
        popout.BringToFront();
        Check(Control.FromChildHandle(WindowFromPoint(hit))?.FindForm() == popout, "Pop-out did not regain interaction after switching windows.");
        Console.WriteLine("Main window navigated while the pop-out stayed open.");
        Field<Button>(window, "_shortcutButton").PerformClick();
        var shortcut = Field<CaptureOptionsDropdown>(window, "_captureDropdown");
        Check(shortcut.Visible,
            "The moved shortcut button did not open its dropdown.");
        shortcut.Close();
        var frames = 0;
        void Presented(object? sender, EventArgs args) { if (transition.Kind == NavigationMotion.Inline) frames++; }
        transition.FramePresented += Presented;
        popout.Close();
        await transition.Completion.WaitAsync(TimeSpan.FromSeconds(8));
        transition.FramePresented -= Presented;
        Check(toolbar.FindForm() == window && !toolbar.Compact && toolbar.Visible, "Recording controls did not return intact.");
        Check(!UiMotion.Enabled || frames > 5, "Recording controls returned without intermediate frames.");
        var sidebar = window.Controls.Find("Sidebar", true).Single();
        sidebar.Controls.OfType<Button>().Single(button => button.Text == "Clips").PerformClick();
        await transition.Completion.WaitAsync(TimeSpan.FromSeconds(8));
        var select = window.Controls.Find("SelectClips", true).Single();
        var grid = window.Controls.Find("ClipsGridView", true).Single();
        Check(select.PointToScreen(Point.Empty).X >= grid.PointToScreen(new Point(grid.Width, 0)).X,
            "Select is not to the right of the clip view controls.");
        foreach (var size in new[] { new Size(1060, 760), new Size(1560, 920) })
        {
            window.ClientSize = size;
            await Task.Delay(350);
            ((Button)select).PerformClick();
            await transition.Completion.WaitAsync(TimeSpan.FromSeconds(8));
            Check(window.Gallery.SelectionMode && select.Parent!.ClientRectangle.Contains(select.Bounds),
                "Selection controls are clipped at a supported window size.");
            ((Button)select).PerformClick();
            await transition.Completion.WaitAsync(TimeSpan.FromSeconds(8));
            Check(!window.Gallery.SelectionMode, "Done did not leave selection mode.");
        }
        using var snapshot = UiTransition.Snapshot(window, includeWindowFrame: true);
        snapshot!.Image.Save(Path.Combine(evidence, "clips.png"));
        File.WriteAllText(Path.Combine(evidence, "copy-dock.txt"),
            $"PASS forward/reverse copy morph, independent replay windows, shortcut dropdown, {openingFrames} pop-out frames, {frames} recording-return frames and Select placement.");
    }
}
