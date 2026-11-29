using System.Reflection;
using System.Security.Cryptography;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Tray;
using Rect = System.Windows.Rect;
using InstantReplay.Poc.Platform;

internal static class MagnifyChecks
{
    internal static void Geometry()
    {
        var zoom = VideoFraming.Magnify(new(), 2);
        Require(zoom == new VideoCrop(.25, .25, .75, .75), "200% framing is not centered.");
        var panned = VideoFraming.Pan(zoom, 10, -10);
        Require(panned == new VideoCrop(.5, 0, 1, .5), "Pan crossed source boundaries or changed scale.");
        Require(VideoFraming.Magnify(panned, 1) == new VideoCrop(), "Fit retained a crop.");
        var anchor = new System.Windows.Point(.8, .2);
        var anchored = VideoFraming.MagnifyAt(2, anchor, anchor);
        Require(Math.Abs(anchored.Left + .8 * (anchored.Right - anchored.Left) - .8) < .0001 &&
            Math.Abs(anchored.Top + .2 * (anchored.Bottom - anchored.Top) - .2) < .0001,
            "Pointer zoom moved the source pixel away from the cursor.");
        Require(VideoFraming.MagnifyAt(1, anchor, anchor) == new VideoCrop(), "Pointer zoom-out did not restore full frame.");
        Require(VideoFraming.Valid(VideoFraming.MagnifyAt(4, new System.Windows.Point(1, 0), new System.Windows.Point(0, 1))),
            "Pointer zoom crossed source edges.");
        foreach (var ratio in new[] { (800d, 800d), (1200d, 500d), (500d, 1000d) })
        {
            var full = VideoFraming.Fit(ratio.Item1, ratio.Item2, 1920, 1080);
            var source = VideoFraming.SourceBounds(full, panned);
            var matrix = VideoFraming.Transform(source, ratio.Item1, ratio.Item2);
            var actual = Rect.Transform(source, matrix);
            var expected = VideoFraming.Fit(ratio.Item1, ratio.Item2, 960, 540);
            Require(Math.Abs(actual.X - expected.X) < .001 && Math.Abs(actual.Y - expected.Y) < .001 &&
                Math.Abs(actual.Width - expected.Width) < .001 && Math.Abs(actual.Height - expected.Height) < .001,
                "Letterboxing maps a different source rectangle than export.");
        }
        foreach (var invalid in new[] { double.NaN, double.PositiveInfinity, 0, 4.1 })
        {
            try { VideoFraming.Magnify(new(), invalid); }
            catch (ArgumentOutOfRangeException) { continue; }
            throw new InvalidDataException("Invalid magnification was accepted.");
        }
    }

    internal static Task RunAsync(string source, string evidence)
    {
        source = Path.GetFullPath(source); evidence = Path.GetFullPath(evidence);
        if (Directory.Exists(evidence)) throw new IOException("Choose new evidence directory.");
        Directory.CreateDirectory(evidence);
        var clips = Directory.CreateDirectory(Path.Combine(evidence, "Clips")).FullName;
        var original = Path.Combine(clips, "magnify-source.mp4"); File.Copy(source, original);
        var hash = SHA256.HashData(File.ReadAllBytes(original));
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Exception? failure = null;
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles();
                RecorderPreferences.Save(Path.Combine(evidence, "settings.json"), 30, captureMicrophone: false);
                using var context = new TrayApplicationContext(evidence, enableEdgeTab: false);
                context.ShowWindow();
                var window = Application.OpenForms.OfType<RecorderWindow>().Single();
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var preview = (ClipPreview)typeof(RecorderWindow).GetField("_preview", flags)!.GetValue(window)!;
                var editor = (PreviewEditor)typeof(RecorderWindow).GetField("_editor", flags)!.GetValue(window)!;
                window.BeginInvoke(async () =>
                {
                    try
                    {
                        await window.RefreshClipsAsync(); window.OpenClip(window.Gallery.Clips.Single());
                        await window.PreviewLoad.WaitAsync(TimeSpan.FromSeconds(30));
                        var media = (System.Windows.Controls.MediaElement)typeof(ClipPreview).GetField("_media", flags)!.GetValue(preview)!;
                        var layers = (System.Windows.Controls.Grid)typeof(ClipPreview).GetField("_videoLayers", flags)!.GetValue(preview)!;
                        Console.WriteLine($"Video geometry: media {media.ActualWidth:F2}x{media.ActualHeight:F2}; viewport {layers.ActualWidth:F2}x{layers.ActualHeight:F2}; source {media.NaturalVideoWidth}x{media.NaturalVideoHeight}");
                        void CheckVisibleFraming()
                        {
                            var crop = preview.Crop;
                            var local = VideoFraming.SourceBounds(new Rect(0, 0, media.ActualWidth, media.ActualHeight), crop);
                            var visible = media.TransformToAncestor(layers).TransformBounds(local);
                            var expected = VideoFraming.Fit(layers.ActualWidth, layers.ActualHeight,
                                media.NaturalVideoWidth * (crop.Right - crop.Left), media.NaturalVideoHeight * (crop.Bottom - crop.Top));
                            Require(Math.Abs(visible.X - expected.X) < 2 && Math.Abs(visible.Y - expected.Y) < 2 &&
                                Math.Abs(visible.Width - expected.Width) < 2 && Math.Abs(visible.Height - expected.Height) < 2,
                                $"Native video framing disagrees with export: {visible}; expected {expected}.");
                        }
                        CheckVisibleFraming();
                        var magnify = (ComboBox)editor.Controls.Find("VideoMagnification", true).Single();
                        Require(magnify.Enabled && magnify.Items.Count == 6, "Magnifier presets unavailable.");
                        preview.Seek(TimeSpan.FromSeconds(2)); preview.Play();
                        var position = preview.Position;
                        var videoBounds = VideoFraming.Fit(layers.ActualWidth, layers.ActualHeight, media.NaturalVideoWidth, media.NaturalVideoHeight);
                        var pointer = new System.Windows.Point(videoBounds.X + videoBounds.Width * .8, videoBounds.Y + videoBounds.Height * .2);
                        preview.SetMagnificationAt(2, pointer);
                        await Task.Delay(240);
                        CheckVisibleFraming();
                        Require(Math.Abs(preview.Crop.Left - .4) < .003 && Math.Abs(preview.Crop.Top - .1) < .003 && preview.IsPlaying && preview.Position > position,
                            "Pointer zoom did not anchor at the cursor or changed playback.");
                        preview.SetMagnificationAt(3, pointer);
                        await Task.Delay(45);
                        var sourceAtPointer = media.TransformToAncestor(layers).Inverse!.Transform(pointer);
                        preview.SetMagnificationAt(4, pointer);
                        await Task.Delay(240);
                        var afterPointer = media.TransformToAncestor(layers).Inverse!.Transform(pointer);
                        Require((sourceAtPointer - afterPointer).Length < 2, "Interrupted scroll animation lost the pointer anchor.");
                        preview.SetMagnificationAt(1, pointer);
                        await Task.Delay(240);
                        Require(preview.Crop == new VideoCrop(), "Pointer zoom-out failed to restore Fit.");
                        if (videoBounds.Y > 2)
                        {
                            preview.SetMagnificationAt(2, new System.Windows.Point(videoBounds.X + videoBounds.Width / 2, 0));
                            Require(preview.Crop == new VideoCrop(), "Zoom targeted a letterbox margin.");
                        }
                        magnify.SelectedItem = 2d;
                        await Task.Delay(600);
                        CheckVisibleFraming();
                        Require(preview.Crop == new VideoCrop(.25, .25, .75, .75) && preview.IsPlaying && preview.Position > position,
                            "Magnify paused, sought, or failed to frame playing video.");
                        preview.SetCrop(VideoFraming.Pan(preview.Crop, .1, -.1));
                        var framed = preview.Crop;
                        Require(editor.HasChanges && (double)magnify.SelectedItem! == 2d, "Pan lost zoom selection or edit state.");
                        preview.CropMode = true; preview.CropMode = false;
                        Require(preview.Crop == framed, "Crop drawing toggle lost framing.");
                        foreach (var size in new[] { new Size(1060, 850), new Size(1600, 1000) })
                        {
                            window.Size = size; await Task.Delay(250);
                            CheckVisibleFraming();
                            Require(preview.Crop == framed && magnify.Visible && magnify.ClientSize.Height >= 20,
                                "Resize lost framing or hid magnification.");
                        }
                        preview.Pause();
                        var end = (NumericUpDown)editor.Controls.Find("Trim end in seconds", true).Single();
                        end.Value = 3;
                        await editor.SaveAsync().WaitAsync(TimeSpan.FromSeconds(60));
                        var exported = editor.LastExportPath ?? throw new InvalidDataException("Zoom export failed.");
                        var before = ClipMediaAnalysis.Waveforms(original, CancellationToken.None).Metadata;
                        var after = ClipMediaAnalysis.Waveforms(exported, CancellationToken.None).Metadata;
                        var pixels = framed.Pixels(before.Width, before.Height);
                        Require(after.Width == pixels.Right - pixels.Left && after.Height == pixels.Bottom - pixels.Top &&
                            Math.Abs(after.Duration.TotalSeconds - 3) < .1, "Export ignored magnification/pan or trim.");
                        Mp4Inspector.Inspect(exported, expectAudio: ClipMediaAnalysis.Waveforms(original, CancellationToken.None).Tracks.Count > 0);
                        using (var runtime = new MediaFoundationRuntime())
                        {
                            var input = EditorSmoke.Frame(original, 0, before.Width, before.Height);
                            var output = EditorSmoke.Frame(exported, 0, after.Width, after.Height);
                            long difference = 0; var values = 0;
                            for (var y = 16; y < after.Height - 16; y += 17)
                            for (var x = 16; x < after.Width - 16; x += 17)
                            for (var channel = 0; channel < 3; channel++)
                            {
                                difference += Math.Abs(input[((y + pixels.Top) * before.Width + x + pixels.Left) * 4 + channel] -
                                    output[(y * after.Width + x) * 4 + channel]); values++;
                            }
                            var error = difference / (double)values;
                            Require(error < 20, $"Export pixels differ from framing: {error:F2}/255.");
                            Console.WriteLine($"Panned zoom export mean RGB error: {error:F2}/255.");
                        }
                        Require(SHA256.HashData(File.ReadAllBytes(original)).SequenceEqual(hash), "Export modified original.");
                        preview.SetMagnification(1);
                        Require(preview.Crop == new VideoCrop() && !preview.CropMode, "Fit failed to reset framing.");
                        preview.SetMagnification(4); preview.Release();
                        Require(preview.Crop == new VideoCrop() && !magnify.Enabled, "Release retained framing or enabled controls.");
                        await preview.OpenAsync(original, false).WaitAsync(TimeSpan.FromSeconds(15));
                        Require(preview.Crop == new VideoCrop() && preview.Magnification == 1, "Next clip inherited zoom.");
                        File.WriteAllText(Path.Combine(evidence, "result.txt"), $"PASS cursor-anchored zoom in/out, interrupted scroll animation, letterbox exclusion, live magnify/pan, unchanged playback, preset sync, crop mode, compact/wide resize, Fit/release/reopen, original preservation and native zoom export {after.Width}x{after.Height}, {after.Duration.TotalSeconds:F3}s.\n{exported}");
                        Console.WriteLine(File.ReadAllText(Path.Combine(evidence, "result.txt")));
                    }
                    catch (Exception error) { failure = error; }
                    finally
                    {
                        try { await context.ExitAsync().WaitAsync(TimeSpan.FromSeconds(20)); }
                        catch (Exception error) { failure ??= error; context.ExitThread(); }
                    }
                });
                Application.Run(context);
            }
            catch (Exception error) { failure = error; }
            finally { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
            if (failure is null) done.TrySetResult(); else done.TrySetException(failure);
        }) { IsBackground = true, Name = "Magnification check" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return done.Task;
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
}
