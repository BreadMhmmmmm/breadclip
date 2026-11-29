using System.Reflection;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Tray;

internal static class TimelineChecks
{
    internal static void Run()
    {
        using var timeline = new WaveformTimeline { Size = new Size(640, 200) };
        timeline.CreateControl();
        timeline.Loading(TimeSpan.FromSeconds(30));
        timeline.SetData(new ClipWaveforms(new ClipMetadata(TimeSpan.FromSeconds(30), 1920, 1080, 60),
            [new AudioWaveform("Mixed audio", 1, new float[3000], false)]));
        var trims = 0; var seeks = 0; TimeSpan trimStart = default;
        timeline.TrimChanged += (start, _) => { trims++; trimStart = start; };
        timeline.SeekRequested += _ => seeks++;
        void Invoke(string name, EventArgs args) => typeof(WaveformTimeline)
            .GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(timeline, [args]);
        var left = (int)Math.Round((float)typeof(WaveformTimeline).GetMethod("X", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(timeline,[0d])!);
        Invoke("OnMouseMove", new MouseEventArgs(MouseButtons.None, 0, left, 40, 0));
        if (timeline.Cursor != Cursors.SizeWE) throw new InvalidDataException("The trim edge did not show its resize cursor.");
        Invoke("OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, left, 40, 0));
        Invoke("OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, left + 60, 40, 0));
        Invoke("OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, left + 60, 40, 0));
        Invoke("OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, left + 60, 40, 0));
        if (trims != 1 || seeks != 0 || Math.Abs(trimStart.TotalSeconds - 60.0 / (640-left-18) * 30) > .001)
            throw new InvalidDataException("A stationary trim handle emitted a second event or sought the wrong edge.");
        timeline.Position = TimeSpan.FromSeconds(10);
        Invoke("OnKeyDown", new KeyEventArgs(Keys.Shift | Keys.Right));
        if (Math.Abs(timeline.Position.TotalSeconds - 11) > .0001) throw new InvalidDataException("Shift+arrow did not step one second.");
        Invoke("OnKeyDown", new KeyEventArgs(Keys.Right));
        if (Math.Abs(timeline.Position.TotalSeconds - (11 + 1.0 / 60)) > .0001) throw new InvalidDataException("Arrow did not step one source frame.");
        timeline.Zoom = 16; timeline.ViewFraction = 1;
        var wheelPosition = timeline.Position;
        Invoke("OnMouseWheel", new HandledMouseEventArgs(MouseButtons.None, 0, 350, 45, -60));
        if (timeline.Position != wheelPosition) throw new InvalidDataException("A partial wheel detent skipped a frame.");
        Invoke("OnMouseWheel", new HandledMouseEventArgs(MouseButtons.None, 0, 350, 45, -60));
        if (Math.Abs((timeline.Position - wheelPosition).TotalSeconds - 1.0 / 60) > .000001) throw new InvalidDataException("Wheel down did not advance exactly one frame.");
        Invoke("OnMouseWheel", new HandledMouseEventArgs(MouseButtons.None, 0, 350, 45, 120));
        if (Math.Abs((timeline.Position - wheelPosition).TotalSeconds) > .000001) throw new InvalidDataException("Wheel up did not reverse one frame.");
        timeline.Position = TimeSpan.Zero;
        Invoke("OnMouseWheel", new HandledMouseEventArgs(MouseButtons.None, 0, 350, 45, 120));
        if (timeline.Position != TimeSpan.Zero) throw new InvalidDataException("Wheel scrub crossed the beginning.");
        timeline.ViewFraction = 1;
        if (!double.IsFinite(timeline.ViewFraction) || timeline.ViewFraction != 1) throw new InvalidDataException("Timeline scrolling lost its bounds.");
        var changedStream = -1; double changedGain = -1;
        timeline.TrackGainChanged += (stream, gain) => { changedStream = stream; changedGain = gain; };
        timeline.Controls.Find("TrackGain-1", false).OfType<TrackBar>().Single().Value = 73;
        if (changedStream != 1 || changedGain != .73 || timeline.TrackGains[1] != .73)
            throw new InvalidDataException("The waveform slider did not update its own audio stream.");
        timeline.SetData(new ClipWaveforms(new ClipMetadata(TimeSpan.FromSeconds(30), 1920, 1080, 60), [],
            VideoFrames: [0, 100000, 800000, 2000000, 10000000]));
        timeline.Position = TimeSpan.FromSeconds(.15);
        Invoke("OnMouseWheel", new HandledMouseEventArgs(MouseButtons.None, 0, 350, 45, 120));
        if (timeline.Position.Ticks != 800000) throw new InvalidDataException("Backward scrub missed the preceding variable-rate frame.");
        Invoke("OnMouseWheel", new HandledMouseEventArgs(MouseButtons.None, 0, 350, 45, -120));
        if (timeline.Position.Ticks != 2000000) throw new InvalidDataException("Forward scrub missed the next variable-rate frame.");
        Console.WriteLine("PASS timeline drag, keyboard stepping, precise variable-rate wheel frames, partial deltas, zoom and bounds");
    }
}
