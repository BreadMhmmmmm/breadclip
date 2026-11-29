using System.Runtime.InteropServices;
using InstantReplay.Poc.Encoding;
using InstantReplay.Tray;

internal static class EditorRecoveryChecks
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindow(string className, string title);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] private static extern nint GetDlgItem(nint dialog, int id);
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);
    private static IEnumerable<Control> Find(Control parent) => parent.Controls.Cast<Control>().SelectMany(control => new[] { control }.Concat(Find(control)));
    private static void Require(bool value, string message) { if (!value) throw new InvalidDataException(message); }
    internal static async Task RunAsync(RecorderWindow window, SavedClip source, string evidence)
    {
        window.OpenClip(source); await window.PreviewLoad;
        if(!window.InspectorExpanded){window.ToggleInspector();await window.Controls.OfType<UiTransition>().Single().Completion;}
        var editor = window.Editor; var preview = window.Preview;
        await editor.ShowSectionAsync((int)ClipToolSection.Video);
        editor.OpenTool("Magnify");
        var controls = Find(editor).ToArray();
        var slider = controls.OfType<TrackBar>().Single(control => control.Name == "MagnifySlider");
        var zoom = controls.OfType<NumericUpDown>().Single(control => control.Name == "MagnifyPercent");
        var x = controls.OfType<NumericUpDown>().Single(control => control.Name == "FrameCenterX");
        slider.Value = 180; Require(Math.Abs(preview.Magnification - 1.8) < .001 && zoom.Value == 180, "Zoom slider is not bound to framing");
        zoom.Value = 250; x.Value = 95;
        Require(preview.Crop.Right <= 1 && Math.Abs((preview.Crop.Left + preview.Crop.Right) / 2 - .8) < .001, "Position did not clamp to source bounds");
        controls.OfType<Button>().Single(button => button.Name == "CenterVideoFrame").PerformClick();
        Require(Math.Abs((preview.Crop.Left + preview.Crop.Right) / 2 - .5) < .001, "Recenter lost framing");
        editor.OpenTool("Crop"); controls.OfType<CheckBox>().Single(control => control.Text == "Crop video").Checked = true;
        controls.OfType<ComboBox>().Single(control => control.Name == "CropAspect").SelectedIndex = 4;
        var crop = preview.Crop; var size = preview.SourceSize;
        Require(Math.Abs((crop.Right - crop.Left) * size.Width / ((crop.Bottom - crop.Top) * size.Height) - 1) < .001, "Square crop preset has wrong output ratio");
        var right = controls.OfType<NumericUpDown>().Single(control => control.AccessibleName == "Crop right percent");
        right.Value = 1;
        Require(preview.Crop == crop, "Invalid numeric crop replaced valid framing");
        var reset = controls.OfType<Button>().Single(button => button.Name == "ResetAllEdits");
        foreach (var size2 in new[] { new Size(1060, 760), new Size(1560, 950) })
        {
            window.ClientSize = size2; await Task.Delay(80);
            Require(reset.Visible && reset.RectangleToScreen(reset.ClientRectangle).Bottom <= editor.RectangleToScreen(editor.ClientRectangle).Bottom, "Reset footer is clipped");
            using var image = new Bitmap(window.Width, window.Height); window.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); image.Save(Path.Combine(evidence, $"framing-{size2.Width}.png"));
        }
        editor.UpdateShareOptions(new SharingPreset("Native",3,50,false,Native:true,FrameRate:30));
        ConfirmReset(reset, yes: false); Require(preview.Crop == crop, "Cancel reset still reset edits");
        ConfirmReset(reset, yes: true);Require(editor.ShareOptions is {Native:false,Discord:true,Quality:2,FrameRate:60,LimitMb:20},"Reset omitted export defaults"); Require(preview.Crop == new VideoCrop() && zoom.Value == 100, "Confirmed reset did not reset framing");
        await editor.ShowSectionAsync((int)ClipToolSection.Export);
        for (var cycle = 0; cycle < 3; cycle++)
        {
            var trackCount = editor.Timeline.TrackCount; var duration = editor.Timeline.Duration;
            await CompressAsync(window, cancel: cycle == 2);
            await window.PreviewLoad;
            Require(preview.LoadedPath == source.Path && editor.Timeline.TrackCount == trackCount && editor.Timeline.Duration == duration, "Compression dismissal lost the open media or timeline data");
            Require(editor.Controls.Find("EditorActions", true).Single().Visible && Find(editor).OfType<Button>().Single(button => button.Text == "Save video copy").Enabled,
                "Done after compression left export actions missing/disabled");
            Require(!editor.Controls.OfType<UiTransition>().Single().CoversNativeVideo, "Compression left a stale inspector overlay");
        }
        await CompressionAfterEditAsync(window, source, evidence);
        Console.WriteLine("PASS repeated real compression Done/cancel, original clip restoration without a permanent edited copy, timeline/actions/overlay recovery, precise zoom/position/ratio bounds, bottom reset footer and actual Yes/No confirmation");
    }
    internal static async Task CompressionAfterEditAsync(RecorderWindow window, SavedClip source, string evidence)
    {
        window.OpenClip(source); await window.PreviewLoad.WaitAsync(TimeSpan.FromSeconds(40));
        if (!window.InspectorExpanded) { window.ToggleInspector(); await window.Controls.OfType<UiTransition>().Single().Completion; }
        var editor = window.Editor; var preview = window.Preview;
        var start = window.Controls.Find("Trim start in seconds", true).OfType<NumericUpDown>().Single(); start.Value = .2m;
        window.Controls.Find("Trim end in seconds", true).OfType<NumericUpDown>().Single().Value = 2.8m;
        await editor.ShowSectionAsync((int)ClipToolSection.Export);
        Require(editor.HasChanges, "The compression fixture did not produce pending edits");
        var clipDirectory = Path.GetDirectoryName(source.Path)!;
        var existingEditedCopies = Directory.EnumerateFiles(clipDirectory, "Edit-*.mp4").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var compressionInput = await CompressAsync(window, cancel: false); await window.PreviewLoad;
        var editedCopiesAfter = Directory.EnumerateFiles(clipDirectory, "Edit-*.mp4").ToHashSet(StringComparer.OrdinalIgnoreCase);
        Require(preview.LoadedPath == source.Path && editor.Timeline.TrackCount > 0 && Find(editor).OfType<Button>().Single(button => button.Text == "Save video copy").Enabled,
            "Compression after edits did not return to the clip being edited");
        Require(!string.Equals(compressionInput, source.Path, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(Path.GetDirectoryName(compressionInput), clipDirectory, StringComparison.OrdinalIgnoreCase) &&
                !File.Exists(compressionInput) && !File.Exists(ClipNotes.PathFor(compressionInput)) &&
                existingEditedCopies.SetEquals(editedCopiesAfter),
            "Compression left a temporary input behind or saved a permanent edited copy");
        using var image = new Bitmap(window.Width, window.Height);
        window.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); image.Save(Path.Combine(evidence, "after-compression-done.png"));
        Console.WriteLine("PASS edited compression returns to original, deletes its temporary input, and creates no permanent Edit copy");
    }
    internal static void ConfirmReset(Button reset, bool yes)
    {
        var clicked = false;
        using var timer = new System.Windows.Forms.Timer { Interval = 50 };
        timer.Tick += (_, _) =>
        {
            var dialog = Application.OpenForms.OfType<ResetEditsDialog>().FirstOrDefault(); if (dialog is null) return;
            timer.Stop(); clicked = true; dialog.Controls.Find(yes ? "ConfirmResetEdits" : "CancelResetEdits",true).OfType<Button>().Single().PerformClick();
        };
        timer.Start(); reset.PerformClick(); Require(clicked, "Reset did not request confirmation");
    }
    private static async Task<string> CompressAsync(RecorderWindow window, bool cancel)
    {
        Exception? failure = null; var handled = false; string? source = null;
        using var timer = new System.Windows.Forms.Timer { Interval = 50 };
        timer.Tick += async (_, _) =>
        {
            var dialog = Application.OpenForms.OfType<CompressionDialog>().FirstOrDefault(); if (dialog is null || handled) return;
            handled = true; timer.Stop();
            try
            {
                source = (string)typeof(CompressionDialog).GetField("_source", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(dialog)!;
                dialog.Controls.Find("ShareDestination", true).OfType<CompressionChoices>().Single().SelectedIndex = 0;
                dialog.Controls.Find("ShareQuality", true).OfType<CompressionChoices>().Single().SelectedIndex = 0;
                var task = dialog.StartCompressionAsync();
                if (cancel) await dialog.CancelAndWaitAsync();
                else
                {
                    await task.WaitAsync(TimeSpan.FromSeconds(35));
                    Require(dialog.Result is not null && new FileInfo(dialog.Result.Path).Length > 0, "Real compression did not finish");
                    Find(dialog).OfType<Button>().Single(button => button.Text == "Done").PerformClick();
                }
            }
            catch (Exception error) { failure = error; await dialog.CancelAndWaitAsync(); }
        };
        timer.Start(); await window.CompressSelectedAsync().WaitAsync(TimeSpan.FromSeconds(120));
        Require(handled, "Compression dialog did not open"); if (failure is not null) throw failure;
        return source ?? throw new InvalidDataException("Compression dialog did not expose its input.");
    }
}
