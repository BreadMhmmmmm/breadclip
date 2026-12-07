using System.Diagnostics;
using System.Reflection;
using InstantReplay.Tray;

internal static class DesktopCompanionChecks
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint WindowFromPoint(Point point);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    internal static int Run()
    {
        var directory = Path.Combine(Path.GetTempPath(), "BreadClip-companion-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                using var context = new TrayApplicationContext(directory, enableEdgeTab: false, startRecording: false);
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var ready = (TaskCompletionSource)typeof(TrayApplicationContext).GetField("_startupReady", flags)!.GetValue(context)!;
                var field = typeof(TrayApplicationContext).GetField("_companion", flags)!;
                async void Check(object? sender, EventArgs args)
                {
                    Application.Idle -= Check;
                    try
                    {
                        await ready.Task.WaitAsync(TimeSpan.FromSeconds(20));
                        if (field.GetValue(context) is not null) throw new InvalidOperationException("Companion is enabled by default.");
                        if (new DesktopCompanionPreferences().Size != 0)
                            throw new InvalidOperationException("The default bread size is not Small.");
                        using var self = Process.GetCurrentProcess();
                        async Task Measure(string mode)
                        {
                            await Task.Delay(1000);
                            Console.WriteLine($"Sampling {mode} (PID {self.Id}).");
                            self.Refresh();
                            var cpu = self.TotalProcessorTime;
                            var start = Stopwatch.StartNew();
                            await Task.Delay(6000);
                            self.Refresh();
                            Console.WriteLine($"{mode}: {(self.TotalProcessorTime - cpu).TotalSeconds / start.Elapsed.TotalSeconds:P2} of one CPU core, {self.WorkingSet64 / 1048576d:F1} MiB working set, {self.PrivateMemorySize64 / 1048576d:F1} MiB private.");
                        }
                        await Measure("Disabled");
                        var foreground = GetForegroundWindow();
                        var enabled = new DesktopCompanionPreferences(Enabled: true, X: int.MaxValue, Y: int.MaxValue);
                        context.SetCompanionPreferences(enabled);
                        var pet = (DesktopCompanion?)field.GetValue(context) ?? throw new InvalidOperationException("Companion failed to initialize.");
                        var window = pet;
                        if (!window.Visible || Form.ActiveForm == window || GetForegroundWindow() != foreground)
                            throw new InvalidOperationException("Companion is hidden or stole activation.");
                        if (!Screen.FromControl(window).WorkingArea.Contains(window.Bounds)) throw new InvalidOperationException("Companion escaped the working area.");
                        var sprite = (Rectangle)typeof(DesktopCompanion).GetField("_sprite", flags)!.GetValue(pet)!;
                        if (WindowFromPoint(window.PointToScreen(new(1, 1))) == window.Handle ||
                            WindowFromPoint(window.PointToScreen(new(sprite.X + sprite.Width / 2, sprite.Y + sprite.Height / 2))) != window.Handle)
                            throw new InvalidOperationException("The layered window did not distinguish transparent space from the sprite.");
                        if (DesktopCompanionPreferences.Load(directory) != enabled) throw new InvalidOperationException("Settings did not round-trip.");
                        await Measure("Enabled");
                        if (typeof(DesktopCompanion).GetField("_bobOffset", flags) is not null)
                            throw new InvalidOperationException("The bread sprite still has an idle bob offset.");
                        var dragging = typeof(DesktopCompanion).GetField("_dragging", flags)!;
                        var runDirection = typeof(DesktopCompanion).GetMethod("SetRunDirection", flags)!;
                        var advance = typeof(DesktopCompanion).GetMethod("Advance", flags)!;
                        dragging.SetValue(pet, true);
                        runDirection.Invoke(pet, [1, true]);
                        advance.Invoke(pet, null);
                        if ((int)typeof(DesktopCompanion).GetField("_row", flags)!.GetValue(pet)! != 1 ||
                            (int)typeof(DesktopCompanion).GetField("_frame", flags)!.GetValue(pet)! != 1)
                            throw new InvalidOperationException("The pet did not continue its side-running cycle while dragged.");
                        runDirection.Invoke(pet, [2, true]);
                        advance.Invoke(pet, null);
                        if ((int)typeof(DesktopCompanion).GetField("_row", flags)!.GetValue(pet)! != 2 ||
                            (int)typeof(DesktopCompanion).GetField("_frame", flags)!.GetValue(pet)! != 1)
                            throw new InvalidOperationException("The running animation did not turn with the drag direction.");
                        dragging.SetValue(pet, false);
                        typeof(DesktopCompanion).GetMethod("Rest", flags)!.Invoke(pet, null);
                        if ((int)typeof(DesktopCompanion).GetField("_row", flags)!.GetValue(pet)! != 0)
                            throw new InvalidOperationException("The running animation did not stop on release.");
                        var place = typeof(DesktopCompanion).GetMethod("Place", flags)!;
                        var area = Screen.FromControl(pet).WorkingArea;
                        place.Invoke(pet, [new Point(area.Left + 50, area.Top + 50)]);
                        var originalCursor = Cursor.Position;
                        try
                        {
                            sprite = (Rectangle)typeof(DesktopCompanion).GetField("_sprite", flags)!.GetValue(pet)!;
                            var start = pet.PointToScreen(new Point(sprite.Left + sprite.Width / 2, sprite.Top + sprite.Height / 2));
                            Cursor.Position = start;
                            typeof(DesktopCompanion).GetMethod("OnMouseDown", flags)!.Invoke(pet, [new MouseEventArgs(MouseButtons.Left, 1, sprite.Left + sprite.Width / 2, sprite.Top + sprite.Height / 2, 0)]);
                            var origin = (Point)typeof(DesktopCompanion).GetField("_position", flags)!.GetValue(pet)!;
                            foreach (var offset in new[] { new Point(30, 20), new Point(15, 30), new Point(35, 40) })
                            {
                                Cursor.Position = new Point(start.X + offset.X, start.Y + offset.Y);
                                typeof(DesktopCompanion).GetMethod("OnMouseMove", flags)!.Invoke(pet, [new MouseEventArgs(MouseButtons.Left, 0, 0, 0, 0)]);
                                var actual = (Point)typeof(DesktopCompanion).GetField("_position", flags)!.GetValue(pet)!;
                                if (actual != new Point(origin.X + offset.X, origin.Y + offset.Y))
                                    throw new InvalidOperationException($"Drag lost pointer alignment: {actual} at offset {offset}.");
                            }
                            var frames = (System.Collections.IDictionary)typeof(DesktopCompanion).GetField("_frames", flags)!.GetValue(pet)!;
                            if (!frames.Contains(1) || !frames.Contains(2))
                                throw new InvalidOperationException("Drag direction changes discarded running frames.");
                            typeof(DesktopCompanion).GetMethod("OnMouseUp", flags)!.Invoke(pet, [new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0)]);
                        }
                        finally { Cursor.Position = originalCursor; }
                        sprite = (Rectangle)typeof(DesktopCompanion).GetField("_sprite", flags)!.GetValue(pet)!;
                        var motion = typeof(DesktopCompanion).GetField("_openness", flags)!;
                        var motionClock = (UiMotion)typeof(DesktopCompanion).GetField("_motion", flags)!.GetValue(pet)!;
                        async Task<(int Frames, double MaxGapMs)> TrackMotion(UiMotion clock, Func<double> readValue)
                        {
                            var watch = Stopwatch.StartNew();
                            var lastChange = 0d;
                            var lastValue = readValue();
                            var changes = 0;
                            var maxGap = 0d;
                            while (clock.Running)
                            {
                                await Task.Delay(1);
                                var value = readValue();
                                if (value == lastValue) continue;
                                var now = watch.Elapsed.TotalMilliseconds;
                                if (changes > 0) maxGap = Math.Max(maxGap, now - lastChange);
                                changes++;
                                lastChange = now;
                                lastValue = value;
                            }
                            return (changes, maxGap);
                        }
                        void SaveSurfaceProof(string path)
                        {
                            var source = (Bitmap)typeof(DesktopCompanion).GetField("_surface", flags)!.GetValue(pet)!;
                            using var capture = new Bitmap(source.Width, source.Height);
                            using var graphics = Graphics.FromImage(capture);
                            graphics.Clear(Color.FromArgb(40, 40, 40));
                            using var tile = new SolidBrush(Color.FromArgb(196, 196, 196));
                            for (var y = 0; y < source.Height; y += 24)
                                for (var x = 0; x < source.Width; x += 24)
                                    if ((x / 24 + y / 24) % 2 == 0) graphics.FillRectangle(tile, x, y, 24, 24);
                            graphics.DrawImageUnscaled(source, Point.Empty);
                            capture.Save(path);
                        }
                        var mouse = new MouseEventArgs(MouseButtons.None, 0, sprite.X + sprite.Width / 2, sprite.Y + sprite.Height / 2, 0);
                        context.SetReplaySeconds(120);
                        typeof(DesktopCompanion).GetMethod("OnMouseMove", flags)!.Invoke(pet, [mouse]);
                        var openMotion = await TrackMotion(motionClock, () => (double)motion.GetValue(pet)!);
                        if (UiMotion.Enabled && (openMotion.Frames < 20 || openMotion.MaxGapMs > 65))
                            throw new InvalidOperationException($"Dock expansion was not smooth enough ({openMotion.Frames} frames, {openMotion.MaxGapMs:F1} ms max gap).");
                        if ((double)motion.GetValue(pet)! != 1) throw new InvalidOperationException("Hover did not reveal the controls.");
                        ((System.Windows.Forms.Timer)typeof(DesktopCompanion).GetField("_dismiss", flags)!.GetValue(pet)!).Stop();
                        typeof(DesktopCompanion).GetMethod("SetPill", flags)!.Invoke(pet, [true]);
                        _ = await TrackMotion(motionClock, () => (double)motion.GetValue(pet)!);
                        var switchPosition = typeof(DesktopCompanion).GetField("_switchPosition", flags)!;
                        var switchTarget = typeof(DesktopCompanion).GetField("_switchTo", flags)!;
                        foreach (var target in new[] { 1d, 0d })
                        {
                            switchPosition.SetValue(pet, 1d - target);
                            switchTarget.SetValue(pet, target);
                            typeof(DesktopCompanion).GetMethod("StartMotion", flags)!.Invoke(pet, null);
                            await Task.Delay(35);
                            var intermediate = (double)switchPosition.GetValue(pet)!;
                            if (UiMotion.Enabled && (intermediate <= 0 || intermediate >= 1))
                                throw new InvalidOperationException($"Recording switch skipped its transition toward {target}.");
                            _ = await TrackMotion(motionClock, () => (double)switchPosition.GetValue(pet)!);
                            if ((double)switchPosition.GetValue(pet)! != target)
                                throw new InvalidOperationException("Recording switch did not reach its target.");
                        }
                        var panel = (Rectangle)typeof(DesktopCompanion).GetField("_panel", flags)!.GetValue(pet)!;
                        var actionGroup = (Rectangle)typeof(DesktopCompanion).GetField("_actionGroup", flags)!.GetValue(pet)!;
                        if (panel.Width < 300 || panel.Height < 80 || actionGroup.Width < 200)
                            throw new InvalidOperationException("The grouped companion dock is too small or its action group is clipped.");
                        var label = typeof(DesktopCompanion).GetMethod("Label", flags)!;
                        if ((string)label.Invoke(pet, [2])! != "Open recent clip" ||
                            (string)label.Invoke(pet, [3])! != "Save clip")
                            throw new InvalidOperationException("The dock action labels do not match its recent-clip and save controls.");
                        if (((Array)typeof(DesktopCompanion).GetField("HoverSequences", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!).Length != 10)
                            throw new InvalidOperationException("The pet does not have ten hover animation sets.");
                        if (((int[])typeof(DesktopCompanion).GetField("_playback", flags)!.GetValue(pet)!).Length == 0)
                            throw new InvalidOperationException("Hover did not select a sprite animation.");
                        var durationText = typeof(DesktopCompanion).GetMethod("ReplayDurationText", flags | BindingFlags.Static)!;
                        var recordText = typeof(DesktopCompanion).GetMethod("RecordingStateLabel", flags | BindingFlags.Static)!;
                        if ((string)durationText.Invoke(null, [120])! != "2 minutes" ||
                            (string)recordText.Invoke(null, [0d])! != "OFF" ||
                            (string)recordText.Invoke(null, [1d])! != "ON")
                            throw new InvalidOperationException("Replay minutes or recording switch states are not labeled clearly.");
                        var proof = Path.Combine(AppContext.BaseDirectory, "desktop-companion-dock-proof.png");
                        var panelSurface = (Bitmap)typeof(DesktopCompanion).GetField("_surface", flags)!.GetValue(pet)!;
                        if (panelSurface.GetPixel(panel.Left + 30, panel.Top + 3).A >= 255)
                            throw new InvalidOperationException("The dock surface is not translucent.");
                        SaveSurfaceProof(proof);
                        Console.WriteLine($"Dock capture: {proof}; expand {openMotion.Frames} frames, {openMotion.MaxGapMs:F1} ms max gap.");
                        var durationMotion = (UiMotion)typeof(DesktopCompanion).GetField("_durationMotion", flags)!.GetValue(pet)!;
                        var durationProgress = typeof(DesktopCompanion).GetField("_durationProgress", flags)!;
                        context.SetReplaySeconds(180);
                        var durationRoll = await TrackMotion(durationMotion, () => (double)durationProgress.GetValue(pet)!);
                        if (UiMotion.Enabled && (durationRoll.Frames < 8 || durationRoll.MaxGapMs > 55))
                            throw new InvalidOperationException($"Replay duration did not roll smoothly ({durationRoll.Frames} frames, {durationRoll.MaxGapMs:F1} ms max gap).");
                        context.SetReplaySeconds(120);
                        _ = await TrackMotion(durationMotion, () => (double)durationProgress.GetValue(pet)!);
                        typeof(DesktopCompanion).GetMethod("OnMouseLeave", flags)!.Invoke(pet, [EventArgs.Empty]);
                        await Task.Delay(260);
                        var closeMotion = await TrackMotion(motionClock, () => (double)motion.GetValue(pet)!);
                        if (UiMotion.Enabled && (closeMotion.Frames < 14 || closeMotion.MaxGapMs > 65))
                            throw new InvalidOperationException($"Dock dismissal was not smooth enough ({closeMotion.Frames} frames, {closeMotion.MaxGapMs:F1} ms max gap).");
                        if ((double)motion.GetValue(pet)! != 0) throw new InvalidOperationException("Controls stayed visible after dismissal.");
                        if ((int)typeof(DesktopCompanion).GetMethod("NextReplaySeconds", flags)!.Invoke(pet, null)! != 180)
                            throw new InvalidOperationException("The replay timer did not advance to the next preset.");
                        pet.BeginSaving();
                        if (!(bool)typeof(DesktopCompanion).GetField("_saving", flags)!.GetValue(pet)! ||
                            (int)typeof(DesktopCompanion).GetField("_row", flags)!.GetValue(pet)! != 0 ||
                            ((System.Windows.Forms.Timer)typeof(DesktopCompanion).GetField("_animation", flags)!.GetValue(pet)!).Enabled)
                            throw new InvalidOperationException("Saving started a running animation or an unnecessary animation timer.");
                        pet.PlaySavedReaction();
                        if (!(bool)typeof(DesktopCompanion).GetField("_thumbsUp", flags)!.GetValue(pet)! ||
                            (int)typeof(DesktopCompanion).GetField("_row", flags)!.GetValue(pet)! != 0 ||
                            (bool)typeof(DesktopCompanion).GetField("_saving", flags)!.GetValue(pet)!)
                            throw new InvalidOperationException("The successful-save thumbs-up reaction did not start cleanly.");
                        advance.Invoke(pet, null);
                        if ((int)typeof(DesktopCompanion).GetField("_frame", flags)!.GetValue(pet)! != 1)
                            throw new InvalidOperationException("The thumbs-up reaction did not advance its thumbs-up animation.");
                        for (var i = 1; i < 4; i++) advance.Invoke(pet, null);
                        if ((int)typeof(DesktopCompanion).GetField("_frame", flags)!.GetValue(pet)! != 4)
                            throw new InvalidOperationException("The thumbs-up hold frame was not reached.");
                        SaveSurfaceProof(Path.Combine(AppContext.BaseDirectory, "desktop-companion-thumbs-up-proof.png"));
                        for (var i = 4; i < 8; i++) advance.Invoke(pet, null);
                        if ((bool)typeof(DesktopCompanion).GetField("_thumbsUp", flags)!.GetValue(pet)!)
                            throw new InvalidOperationException("The thumbs-up reaction did not return to idle.");
                        await Task.Delay(150);
                        pet.React(5);
                        await Task.Delay(1300);
                        pet.Refresh(enabled, true, true, saveReady: false, gaming: true, hide: true);
                        if (pet.Visible) throw new InvalidOperationException("Fullscreen suppression did not hide the companion.");
                        pet.Refresh(enabled, true, false, saveReady: false, gaming: true, hide: false);
                        if (!pet.Visible || ((System.Windows.Forms.Timer)typeof(DesktopCompanion).GetField("_animation", flags)!.GetValue(pet)!).Enabled)
                            throw new InvalidOperationException("Gaming Mode left the animation running.");
                        for (var i = 0; i < 3; i++)
                        {
                            context.SetCompanionPreferences(enabled with { Enabled = false });
                            if (field.GetValue(context) is not null || !window.IsDisposed) throw new InvalidOperationException("Companion remained loaded after disabling.");
                            context.SetCompanionPreferences(enabled with { Size = i });
                            pet = (DesktopCompanion?)field.GetValue(context) ?? throw new InvalidOperationException("Companion could not reopen.");
                            window = pet;
                        }
                        Console.WriteLine("PASS default off, persisted settings, screen clamping, alpha hit testing, non-activation, smooth dock motion and pointer tracking, minutes/animated On-Off labels, thumbs-up reaction, Gaming Mode suppression and disposal.");
                    }
                    catch (Exception error) { failure = error; }
                    finally { await context.ExitAsync(); Application.ExitThread(); }
                }
                Application.Idle += Check;
                Application.Run(context);
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(55))) { Console.Error.WriteLine("Desktop Companion fixture timed out."); return 1; }
        if (failure is not null) { Console.Error.WriteLine(failure); return 1; }
        Directory.Delete(directory, recursive: true);
        return 0;
    }
}
