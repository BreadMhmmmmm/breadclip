using System.Diagnostics;
using System.Reflection;
using InstantReplay.Tray;

// The wide editing pane and the tools that work on the video: layout at real
// window sizes, the pane's spring, and how evenly it moves.
internal static class EditorOnVideoChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }
    private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Flags)!.GetValue(owner)!;

    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        window.OpenClip(window.Gallery.Clips.First()); await window.PreviewLoad;
        var transition = window.Controls.OfType<UiTransition>().Single(); await transition.Completion;
        for (var wait = 0; wait < 100 && Field<object?>(window.Editor, "_waveforms") is null; wait++) await Task.Delay(50);
        var editor = window.Editor; var workspace = Field<TimelineWorkspace>(window, "_editorWorkspace"); window.Preview.Pause();
        var passed = new List<string>();
        void Pass(string text) { passed.Add("PASS " + text); Console.WriteLine(passed[^1]); }
        void Save(string name)
        {
            window.Refresh();
            using var image = new Bitmap(window.Width, window.Height);
            using (var graphics = Graphics.FromImage(image)) graphics.CopyFromScreen(window.Location, Point.Empty, window.Size);
            image.Save(Path.Combine(evidence, name + ".png"));
        }
        Require(UiMotion.Enabled, "Windows animations are off, so motion cannot be measured here.");

        // Springs: no overshoot when calm, and a new target keeps the current speed.
        var value = 0d; var velocity = 0d; var peak = 0d;
        for (var i = 0; i < 240; i++) { (value, velocity) = UiSpring.Step(value, velocity, 100, 1 / 120d, .36, 1); peak = Math.Max(peak, value); }
        Require(Math.Abs(value - 100) < .01 && peak < 100.05, $"A calm spring ended at {value:0.00} and peaked at {peak:0.00}.");
        Pass("springs settle without overshoot");

        var area = Screen.FromControl(window).WorkingArea;
        foreach (var size in new[] { area.Size, new Size(1920, 1032), new Size(1366, 720), window.MinimumSize })
        {
            window.WindowState = FormWindowState.Normal; window.Location = area.Location; window.Size = size; await Task.Delay(350);
            if (!window.InspectorExpanded) window.ToggleInspector();
            await window.InspectorMotion; await Task.Delay(120);
            Save($"open-{size.Width}x{size.Height}");
            var lanes = editor.Timeline.Parent!;
            Console.WriteLine($"{size.Width}x{size.Height}: pane {editor.Width}, rail {editor.Rail.Width}, video {window.Preview.Width}x{window.Preview.Height}, timeline {lanes.ClientSize.Height} of {editor.Timeline.ContentHeight}");
            if (size.Height >= 1000) Require(editor.Timeline.ContentHeight <= lanes.ClientSize.Height, $"The audio tracks still need scrolling at {size}.");
            Require(editor.Rail.Buttons.All(button => button.Bottom <= editor.Rail.Height && button.Height >= 20), $"The rail does not fit at {size}.");
            window.ToggleInspector(); await window.InspectorMotion; await Task.Delay(80);
            Require(!window.InspectorExpanded && editor.Width == workspace.ClosedPaneWidth, $"The closed pane is {editor.Width} wide at {size}.");
            Save($"closed-{size.Width}x{size.Height}");
        }
        Pass("pane, rail and timeline fit; every audio track shows on 1080p and larger windows");

        window.Location = area.Location; window.Size = area.Size; await Task.Delay(350);
        foreach (var playing in new[] { false, true })
        {
            if (playing) { window.Preview.Play(); await Task.Delay(400); }
            var gaps = new List<double>(); var work = new List<double>(); var widths = new List<int>();
            long last = 0;
            void Sample() { var now = Stopwatch.GetTimestamp(); if (workspace.PaneMoving && last != 0) { gaps.Add(Stopwatch.GetElapsedTime(last, now).TotalMilliseconds); widths.Add(Field<Control>(window, "_inspectorHost").Width); } last = workspace.PaneMoving ? now : 0; }
            UiFrameClock.PassiveTick += Sample;
            try { for (var i = 0; i < 6; i++) { last = 0; window.ToggleInspector(); await window.InspectorMotion; await Task.Delay(60); } }
            finally { UiFrameClock.PassiveTick -= Sample; }
            gaps.Sort();
            Console.WriteLine($"pane motion, video {(playing ? "playing" : "paused")}: {gaps.Count} frames, median {gaps[gaps.Count / 2]:0.0} ms, 95% {gaps[(int)(gaps.Count * .95)]:0.0} ms, worst {gaps[^1]:0.0} ms");
        }
        window.Preview.Pause();

        // Reversing mid-way must continue from the width on screen.
        if (!window.InspectorExpanded) { window.ToggleInspector(); await window.InspectorMotion; }
        var host = Field<Control>(window, "_inspectorHost");
        window.ToggleInspector(); await Task.Delay(110); var middle = (int)(workspace.Stage is { Up: true } stage ? stage.Shown : host.Width); Save("moving");
        Require(middle < workspace.OpenPaneWidth && middle > workspace.ClosedPaneWidth, $"The pane was not caught part-way ({middle}).");
        window.ToggleInspector(); await Task.Yield(); var after = (int)(workspace.Stage is { Up: true } again ? again.Shown : host.Width);
        Require(Math.Abs(after - middle) < 160, $"Reversing jumped from {middle} to {after}.");
        await window.InspectorMotion; Require(window.InspectorExpanded && host.Width == workspace.OpenPaneWidth && editor.PaneContentVisible, "A reversed pane did not reopen.");
        for (var i = 0; i < 7; i++) { window.ToggleInspector(); await Task.Delay(45); }
        await window.InspectorMotion; await Task.Delay(100);
        Require(!window.InspectorExpanded && host.Width == workspace.ClosedPaneWidth && !editor.PaneContentVisible, "Rapid toggling settled in the wrong state.");
        Pass("the pane can be reversed part-way and settles on the last request");
        File.WriteAllLines(Path.Combine(evidence, "editor-on-video.txt"), passed);
    }
}
