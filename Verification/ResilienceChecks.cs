using System.Runtime.InteropServices;
using InstantReplay.Tray;

// Damaged clips must show a message and leave the library usable, and turning
// motion off must reach every destination at once without drawing frames.
internal static class ResilienceChecks
{
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }
    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(child => All(child).Prepend(child));

    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        var motion = window.Controls.OfType<UiTransition>().Single();
        var sidebar = All(window).OfType<NavigationSidebar>().First();
        var toggle = (Button)window.Controls.Find("ToggleSidebar", true).Single();
        Button Page(string name) => sidebar.Controls.OfType<Button>().Single(button => button.Text == name);
        void Pass(string text) => Console.WriteLine("PASS " + text);

        // One frame from the middle of the sidebar animation, for visual review.
        window.Bounds = new(new Point(0, 0), new Size(1500, 1000)); await Task.Delay(4000);
        var frames = 0;
        void Middle(object? sender, EventArgs args)
        {
            if (!motion.Animating || ++frames != 20 || motion.CaptureFrame() is not { } image) return;
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
            using var file = File.Create(Path.Combine(evidence, "sidebar-middle.png")); encoder.Save(file);
        }
        motion.FramePresented += Middle; toggle.PerformClick(); await Task.Delay(60); await motion.Completion; motion.FramePresented -= Middle;
        Console.WriteLine($"sidebar frames {frames}");
        toggle.PerformClick(); await Task.Delay(60); await motion.Completion;

        var good = window.Gallery.Clips.First(clip => Path.GetFileName(clip.Path).StartsWith("Good", StringComparison.Ordinal));
        foreach (var name in new[] { "Empty", "Noise", "Truncated" })
        {
            var clip = window.Gallery.Clips.FirstOrDefault(item => Path.GetFileName(item.Path).StartsWith(name, StringComparison.Ordinal));
            if (clip is null) { Console.WriteLine($"NOTE {name} is not listed in the library."); continue; }
            var before = File.ReadAllBytes(clip.Path);
            Page("Clips").PerformClick(); await Task.Delay(60); await motion.Completion;
            window.OpenClip(clip); var error = "";
            try { await window.PreviewLoad.WaitAsync(TimeSpan.FromSeconds(20)); } catch (Exception failure) when (failure is not TimeoutException) { error = failure.Message; }
            await motion.Completion; await Task.Delay(300);
            var message = All(window.Preview).Where(control => control.Visible).Select(control => control.Text).FirstOrDefault(text => text.StartsWith("Could not preview", StringComparison.Ordinal));
            var label = window.Preview.Controls.Find("MediaMessage", true).Single(); var lit = 0;
            using (var image = new Bitmap(window.Width, window.Height))
            {
                using (var g = Graphics.FromImage(image)) { var dc = g.GetHdc(); try { Require(PrintWindow(window.Handle, dc, 2), "The window could not be captured."); } finally { g.ReleaseHdc(dc); } }
                image.Save(Path.Combine(evidence, "damaged-" + name + ".png"));
                // The text must reach the screen, not only exist behind the video surface.
                var at = label.PointToScreen(new Point(label.Width / 2, label.Height / 2)); at.Offset(-window.Left, -window.Top);
                for (var y = at.Y - 40; y < at.Y + 40; y++) for (var x = at.X - 200; x < at.X + 200; x++) if (image.GetPixel(x, y).GetBrightness() > .6f) lit++;
            }

            Require(message is not null, $"{name} opened without a message. Loaded={window.Preview.LoadedPath} error={error}");
            Require(lit > 100, name + " has a message that is not drawn.");
            Require(File.ReadAllBytes(clip.Path).AsSpan().SequenceEqual(before), name + " was changed by opening it.");
            Pass($"{name}: {message!.ReplaceLineEndings(" ")}");
        }
        Page("Clips").PerformClick(); await Task.Delay(60); await motion.Completion;
        window.OpenClip(good); await window.PreviewLoad.WaitAsync(TimeSpan.FromSeconds(20)); await motion.Completion; window.Preview.Pause();
        Require(window.Preview.LoadedPath == good.Path, "A good clip did not open after the damaged ones.");
        Pass("a good clip opens after the damaged ones");

        UiMotion.ForceReduced = true;
        try
        {
            var drawn = 0; void Count(object? sender, EventArgs args) { if (motion.Animating) drawn++; }
            motion.FramePresented += Count;
            foreach (var name in new[] { "Home", "Clips", "Settings", "Customisation", "Home" })
            {
                Page(name).PerformClick(); await Task.Delay(250);
                Require(!motion.Animating && !motion.CoversNativeVideo, name + " is still covered with motion off.");
            }
            var width = sidebar.Width; toggle.PerformClick(); await Task.Delay(250); Require(sidebar.Width != width, "The sidebar did not move with motion off.");
            toggle.PerformClick(); await Task.Delay(250); Require(sidebar.Width == width, "The sidebar did not return with motion off.");
            window.OpenClip(good); await window.PreviewLoad.WaitAsync(TimeSpan.FromSeconds(20)); await Task.Delay(250); window.Preview.Pause();
            var editor = window.Editor;
            foreach (var button in editor.Rail.Buttons.ToArray())
            {
                if (!window.InspectorExpanded || editor.SelectedTool != button.Tool) button.PerformClick();
                await Task.Delay(250); Require(window.InspectorExpanded && editor.SelectedTool == button.Tool, button.Tool + " did not open with motion off.");
            }
            var open = window.InspectorExpanded; window.ToggleInspector(); await Task.Delay(250); Require(window.InspectorExpanded != open, "The editing pane did not close with motion off.");
            motion.FramePresented -= Count;
            Require(drawn == 0, $"{drawn} animation frames were drawn with motion off.");
            Pass("pages, sidebar, editing tools and pane reach their end state with motion off, with no animation frames");
        }
        finally { UiMotion.ForceReduced = false; }
    }
}
