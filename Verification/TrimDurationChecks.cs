using System.Reflection;
using InstantReplay.Tray;

internal static class TrimDurationChecks
{
    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        window.OpenClip(window.Gallery.Clips.First());
        await window.PreviewLoad;
        window.Preview.Pause();
        var timeline = window.Editor.Timeline;
        var start = (NumericUpDown)typeof(PreviewEditor).GetField("_start", fields)!.GetValue(window.Editor)!;
        var end = (NumericUpDown)typeof(PreviewEditor).GetField("_end", fields)!.GetValue(window.Editor)!;
        File.WriteAllText(Path.Combine(evidence, "duration.txt"),
            $"preview={window.Preview.Duration}, timeline={timeline.Duration}, end={end.Value}, maximum={end.Maximum}");
        var x = typeof(WaveformTimeline).GetMethod("X", fields)!;
        int X(double seconds) => (int)Math.Round((float)x.Invoke(timeline, [seconds])!);
        void Mouse(string method, int at) => typeof(WaveformTimeline).GetMethod(method, fields)!
            .Invoke(timeline, [new MouseEventArgs(MouseButtons.Left, 1, at, 45, 0)]);
        window.Preview.Seek(TimeSpan.Zero);
        var originalStart = start.Value;
        Mouse("OnMouseDown", X(0) + 11);
        if (start.Value != originalStart || window.Preview.Position != TimeSpan.Zero)
            throw new InvalidDataException("Grabbing the trim handle moved the trim or scrubbed the playhead.");
        Mouse("OnMouseUp", X(.5) + 11);
        if (Math.Abs((double)start.Value - .5) > .03)
            throw new InvalidDataException("The trim handle lost its pointer offset when overlapping the playhead.");
        start.Value = 0;
        var target = timeline.Duration.TotalSeconds * .98;
        end.Value = 2;
        Mouse("OnMouseDown", X((double)end.Value));
        Mouse("OnMouseUp", X(target));
        File.AppendAllText(Path.Combine(evidence, "duration.txt"), $"{Environment.NewLine}dragTarget={target}, actualEnd={end.Value}");
        using var snapshot = UiTransition.Snapshot(window, includeWindowFrame: true);
        snapshot!.Image.Save(Path.Combine(evidence, "trim.png"));
        if ((double)end.Value < target - .03)
            throw new InvalidDataException("End trim could not reach the final timeline region.");
        window.Preview.Seek(TimeSpan.FromSeconds(target - .02));
        await Task.Delay(250);
        if (window.Preview.Position.TotalSeconds < target - .05)
            throw new InvalidDataException("Preview could not seek into the extended trim.");
        var media = (System.Windows.Controls.MediaElement)typeof(ClipPreview).GetField("_media", fields)!.GetValue(window.Preview)!;
        if (media.Position.TotalSeconds < target - .1)
            throw new InvalidDataException("Video decoder did not reach the restored tail.");
        if (window.Preview.Duration != timeline.Duration)
            throw new InvalidDataException("Preview and timeline disagree about the source duration.");
    }
}
