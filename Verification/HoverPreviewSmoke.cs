using System.Reflection;
using System.Security.Cryptography;
using InstantReplay.Tray;

internal static class HoverPreviewSmoke
{
    internal static Task RunAsync(string source, string evidence)
    {
        source = Path.GetFullPath(source); evidence = Path.GetFullPath(evidence);
        if (Directory.Exists(evidence)) throw new IOException("Choose a new evidence directory.");
        Directory.CreateDirectory(evidence);
        var path = Path.Combine(evidence, "source.mp4"); File.Copy(source, path);
        var hash = SHA256.HashData(File.ReadAllBytes(path));
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Exception? failure = null;
            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles();
                using var form = new Form { Text = "Bread Clip — hover preview check", ClientSize = new Size(700, 230) };
                using var left = new Panel { Bounds = new Rectangle(15, 15, 320, 180) };
                using var right = new Panel { Bounds = new Rectangle(350, 15, 320, 180) };
                form.Controls.AddRange([left, right]);
                var errors = new List<string>();
                using var hover = new ClipHoverPreview((name, error) => errors.Add(name + ": " + error.Message));
                var clip = new SavedClip(path, "source.mp4", File.GetLastWriteTime(path), new FileInfo(path).Length);
                bool inside = true;
                byte[] Paint(Control owner, string? filename = null)
                {
                    using var image = new Bitmap(320, 180);
                    using (var graphics = Graphics.FromImage(image))
                    { graphics.Clear(Color.Black); hover.Draw(graphics, owner, clip, new Rectangle(0, 0, 320, 180), false); }
                    if (filename is not null) image.Save(Path.Combine(evidence, filename));
                    var bytes = new List<byte>();
                    for (var y = 5; y < 180; y += 7) for (var x = 5; x < 320; x += 7)
                    { var pixel = image.GetPixel(x, y); bytes.AddRange([pixel.R, pixel.G, pixel.B]); }
                    return bytes.ToArray();
                }
                async Task WaitUntil(Func<bool> predicate)
                {
                    var until = DateTime.UtcNow.AddSeconds(6);
                    while (!predicate())
                    { if (DateTime.UtcNow > until) throw new TimeoutException(string.Join("; ", errors)); await Task.Delay(40); }
                }
                form.Shown += async (_, _) =>
                {
                    try
                    {
                        hover.Hover(left, clip, () => inside);
                        await WaitUntil(() => Paint(left).Average(value => (double)value) > 5);
                        await Task.Delay(180);
                        var first = Paint(left, "frame-a.png"); await Task.Delay(400);
                        var second = Paint(left, "frame-b.png");
                        var mean = first.Zip(second, (a, b) => Math.Abs(a - b)).Average();
                        if (mean < .5) throw new InvalidDataException($"Hover video is static/black: RGB change {mean:F2}.");
                        var decoderField = typeof(ClipHoverPreview).GetField("_decodeCts", BindingFlags.Instance | BindingFlags.NonPublic)!;
                        if (!hover.IsMuted) throw new InvalidDataException("Hover preview is audible.");
                        hover.SeekForTest(hover.NaturalDuration - TimeSpan.FromMilliseconds(150));
                        await Task.Delay(800);
                        if (!hover.IsFor(left, clip) || hover.PositionFor(clip) > TimeSpan.FromSeconds(2)) throw new InvalidDataException("Hover preview did not loop at the end.");
                        hover.Hover(right, clip, () => inside);
                        if (hover.IsFor(left, clip) || Paint(left).Any(value => value != 0)) throw new InvalidDataException("Previous card retained playback.");
                        await WaitUntil(() => Paint(right).Average(value => (double)value) > 5);
                        inside = false;
                        await WaitUntil(() => !hover.IsFor(right, clip));
                        if (Paint(right).Any(value => value != 0)) throw new InvalidDataException("Leaving hover retained video pixels.");
                        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                        inside = true; hover.Hover(left, clip, () => inside); hover.Stop(left);
                        await Task.Delay(300);
                        if (hover.IsFor(left, clip) || decoderField.GetValue(hover) is not null) throw new InvalidDataException("Canceled hover started a player.");
                        hover.Hover(left, clip, () => inside);
                        await WaitUntil(() => Paint(left).Average(value => (double)value) > 5);
                        form.WindowState = FormWindowState.Minimized;
                        await WaitUntil(() => !hover.IsFor(left, clip));
                        form.WindowState = FormWindowState.Normal;
                        var missing = new SavedClip(Path.Combine(evidence, "missing.mp4"), "missing.mp4", DateTime.Now, 1);
                        hover.Hover(left, missing, () => inside);
                        await WaitUntil(() => errors.Count == 1);
                        hover.Hover(left, missing, () => inside); await Task.Delay(250);
                        if (errors.Count != 1 || decoderField.GetValue(hover) is not null) throw new InvalidDataException("Failed hover retried or retained its player.");
                        errors.Clear(); hover.Stop(); hover.Hover(left, clip, () => inside);
                        await WaitUntil(() => Paint(left).Average(value => (double)value) > 5);
                        using var savedClips = new ClipGallery((name, error) => errors.Add(name + ": " + error.Message),
                            hover, new ClipThumbnailCache(Path.Combine(evidence, "Thumbnails")), compact: true)
                        { FlatDashboard = true, Dock = DockStyle.Fill };
                        form.Controls.Add(savedClips);
                        savedClips.BringToFront();
                        savedClips.SetClips([clip]);
                        await savedClips.PrepareVisibleThumbnailsAsync(waitForCompletion: true);
                        form.Activate();
                        var previousCursor = Cursor.Position;
                        try
                        {
                            var card = savedClips.VisibleClipBounds(clip) ?? throw new InvalidDataException("Saved clip not visible.");
                            Cursor.Position = new Point(card.Left + card.Width / 2, card.Top + 36);
                            await WaitUntil(() => hover.IsFor(savedClips, clip) && hover.PositionFor(clip) > TimeSpan.FromMilliseconds(150));
                            using var frame = hover.CopyFrameFor(clip) ?? throw new InvalidDataException("Saved Clips hover did not render a frame.");
                            frame.Save(Path.Combine(evidence, "saved-clips-hover.png"));
                        }
                        finally { Cursor.Position = previousCursor; }
                        hover.Hover(left, clip, () => inside);
                        await WaitUntil(() => Paint(left).Average(value => (double)value) > 5);
                        form.Hide();
                        await WaitUntil(() => !hover.IsFor(left, clip));
                        if (errors.Count != 0) throw new InvalidDataException(string.Join("; ", errors));
                        if (!SHA256.HashData(File.ReadAllBytes(path)).SequenceEqual(hash)) throw new InvalidDataException("Hover changed the original clip.");
                        File.WriteAllText(Path.Combine(evidence, "result.txt"), $"PASS moving native video frames (RGB change {mean:F2}/255), muted playback, end loop, single active card, pointer exit, dwell cancellation, minimize/hide cleanup, missing-file fallback without retry loops, exclusive file access after stop and unchanged original.");
                        Console.WriteLine(File.ReadAllText(Path.Combine(evidence, "result.txt")));
                    }
                    catch (Exception error) { failure = error; }
                    finally { hover.Stop(); form.Close(); }
                };
                Application.Run(form);
            }
            catch (Exception error) { failure = error; }
            finally { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
            if (failure is null) done.TrySetResult(); else done.TrySetException(failure);
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return done.Task;
    }
}
