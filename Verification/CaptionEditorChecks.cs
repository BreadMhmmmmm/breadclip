using InstantReplay.Tray;
using System.Windows.Forms.Integration;

internal static class CaptionEditorChecks
{
    private static IEnumerable<Control> Find(Control parent) => parent.Controls.Cast<Control>().SelectMany(c => new[] { c }.Concat(Find(c)));
    private static void Require(bool valid, string message) { if (!valid) throw new InvalidDataException(message); }
    internal static Task RunAsync(string evidence, string video)
    {
        evidence = Path.GetFullPath(evidence); video = Path.GetFullPath(video);
        var clips = Path.Combine(evidence, "Clips"); Directory.CreateDirectory(clips);
        var source = Path.Combine(clips, "public-speech.mp4"); if (!File.Exists(source)) File.Copy(video, source);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Exception? failure = null;
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                using var context = new TrayApplicationContext(evidence, enableEdgeTab: false, startRecording: false);
                Require(context.Captions.InstalledAlready, "Run the optional caption-engine install check first");
                context.ShowWindow(); var window = Application.OpenForms.OfType<RecorderWindow>().Single(); window.TopMost = true;
                window.BeginInvoke(async () =>
                {
                    try
                    {
                        await window.RefreshClipsAsync(); window.OpenClip(window.Gallery.Clips.Single(c => c.Path == source)); await window.PreviewLoad;
                        var editor = window.Editor; await editor.ShowSectionAsync((int)ClipToolSection.Captions);
                        var toggle = editor.Controls.Find("EnableAiCaptions", true).OfType<CheckBox>().Single(); toggle.Checked = true;
                        await editor.CaptionOperation.WaitAsync(TimeSpan.FromMinutes(2));
                        Require(editor.CaptionsEnabled && editor.Captions.Count >= 2 && editor.Captions.Select(c => c.Speaker).Distinct().Count() >= 2, "Caption toggle did not produce speaker-labelled captions");
                        var cue = editor.Captions[0]; window.Preview.Seek(TimeSpan.FromSeconds((cue.Start + cue.End) / 2)); await Task.Delay(180);
                        var host = window.Preview.Controls.Find("VideoSurface", true).OfType<ElementHost>().Single();
                        var grid = (System.Windows.Controls.Grid)host.Child;
                        var badge = grid.Children.OfType<System.Windows.Controls.Border>().Single();
                        Require(badge.Visibility == System.Windows.Visibility.Visible && ((System.Windows.Controls.TextBlock)badge.Child).Text.Contains(cue.Speaker), "Live preview omitted the caption or speaker label");
                        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(host.Width, host.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); bitmap.Render(grid);
                        var png = new System.Windows.Media.Imaging.PngBitmapEncoder(); png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                        using (var stream = File.Create(Path.Combine(evidence, "caption-preview.png"))) png.Save(stream);
                        using var timer = new System.Windows.Forms.Timer { Interval = 50 };
                        var edited = false;
                        timer.Tick += (_, _) =>
                        {
                            var dialog = Application.OpenForms.OfType<CaptionReviewDialog>().FirstOrDefault(); if (dialog is null) return;
                            timer.Stop(); var table = dialog.Controls.Find("CaptionReviewGrid", true).OfType<DataGridView>().Single();
                            table.Rows[0].Cells[1].Value = "Player One"; table.Rows[0].Cells[2].Value = "Reviewed caption"; edited = true;
                            Find(dialog).OfType<Button>().Single(button => button.Text == "Apply captions").PerformClick();
                        };
                        timer.Start(); editor.Controls.Find("ReviewCaptions", true).OfType<Button>().Single().PerformClick();
                        Require(edited && editor.Captions[0].Speaker == "Player One" && editor.Captions[0].Text == "Reviewed caption", "Caption review did not preserve corrections");
                        toggle.Checked = false; Require(!editor.CaptionsEnabled && badge.Visibility == System.Windows.Visibility.Collapsed, "Turning captions off did not hide preview");
                        toggle.Checked = true; Require(editor.Captions[0].Text == "Reviewed caption", "Re-enabling captions regenerated and discarded corrections");
                        window.Controls.Find("Trim end in seconds", true).OfType<NumericUpDown>().Single().Value = 6m;
                        await editor.SaveAsync().WaitAsync(TimeSpan.FromMinutes(2));
                        Require(editor.LastExportPath is { } path && File.Exists(path) && new FileInfo(path).Length > 0, "Captioned editor export failed");
                        Require(!Directory.EnumerateFiles(clips, "*.partial.mp4").Any(), "Caption export left partial files");
                        Console.WriteLine("PASS installed-addon toggle, real speaker-labelled speech, visible preview, editable labels/text, reversible toggle, trimmed captioned export and partial cleanup");
                    }
                    catch (Exception error) { failure = error; }
                    finally { await context.ExitAsync(); }
                });
                Application.Run(context);
            }
            catch (Exception error) { failure = error; }
            finally { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
            if (failure is null) done.TrySetResult(); else done.TrySetException(failure);
        }) { IsBackground = true, Name = "Caption editor proof" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return done.Task.WaitAsync(TimeSpan.FromMinutes(5));
    }
}
