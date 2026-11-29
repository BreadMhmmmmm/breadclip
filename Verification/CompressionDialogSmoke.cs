using System.Drawing.Imaging;
using System.Security.Cryptography;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using InstantReplay.Tray;
using Vortice.MediaFoundation;

internal static class CompressionDialogSmoke
{
    internal static Task RunAsync(string source, string evidence)
    {
        evidence = Path.GetFullPath(evidence);
        if (Directory.Exists(evidence)) throw new IOException("Choose a new evidence directory.");
        Directory.CreateDirectory(Path.Combine(evidence, "Clips"));
        var input = Path.Combine(evidence, "Clips", Path.GetFileName(source)); File.Copy(source, input);
        var hash = SHA256.HashData(File.ReadAllBytes(input));
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Exception? failure = null;
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                RecorderPreferences.Save(Path.Combine(evidence,"settings.json"),30,shortcut:new ReplayShortcut(0x86,7));
                using var context = new TrayApplicationContext(evidence, enableEdgeTab: false,startRecording:false);
                var file = new FileInfo(input);
                using var dialog = new CompressionDialog(context, new SavedClip(input, file.Name, file.LastWriteTime, file.Length));
                dialog.Text = "Share a clip — design check";
                dialog.Shown += async (_, _) =>
                {
                    try
                    {
                        await Task.Delay(200);
                        var quality = dialog.Controls.Find("ShareQuality", true).OfType<CompressionChoices>().Single();
                        var destination = dialog.Controls.Find("ShareDestination", true).OfType<CompressionChoices>().Single();
                        var custom = dialog.Controls.Find("ShareCustomLimit", true).OfType<NumericUpDown>().Single();
                        if (destination.SelectedIndex != 2 || quality.SelectedIndex != quality.Items.Count-1 || !quality.Visible || quality.Enabled || custom.Visible || dialog.Preview.Ready || dialog.Controls.Find("CompressionPreset",true).Any())
                            throw new InvalidDataException("The default state does not show locked original source quality.");
                        var fps=dialog.Controls.Find("CompressionFrameRate",true).OfType<CompressionChoices>().Single();
                        var sourceMetadata=ClipMediaAnalysis.ReadMetadata(input,CancellationToken.None);
                        if(fps.Items.Cast<int>().Any(rate=>rate>Math.Ceiling(sourceMetadata.FrameRate)))throw new InvalidDataException("FPS choices exceed the source.");
                        var refused = false;
                        try { dialog.CreateFileDropData(); } catch (InvalidOperationException) { refused = true; }
                        if (!refused) throw new InvalidDataException("A partial/uncreated file can be dragged.");
                        if(Descendants(dialog).OfType<Label>().Any(label=>label.Text==file.Name||label.Text.Contains("Local processing")))throw new InvalidDataException("Compression dialog retained redundant filename/privacy copy.");
                        if(Descendants(dialog).OfType<Button>().Count(button=>button.Text=="Compress")!=1||Descendants(dialog).OfType<Button>().Any(button=>button.Text=="Copy file"))throw new InvalidDataException("Compression action is duplicated.");
                        Capture(dialog, Path.Combine(evidence, "idle.png"));
                        foreach (var width in new[] { 736, 820 })
                        {
                            dialog.Width = width; destination.SelectedIndex = 3; await Task.Delay(60);
                            if (!custom.Visible) throw new InvalidDataException("Custom limit cannot be reached.");
                            CheckBounds(dialog);
                            custom.Value = 10;
                            destination.SelectedIndex = 0;
                            if (custom.Visible) throw new InvalidDataException("Custom controls remain over the free preset.");
                            CheckBounds(dialog);
                        }
                        dialog.Width = 776;
                        dialog.Preview.BeginBake(); dialog.Preview.SetProgress(1); await Task.Delay(180);
                        Capture(dialog, Path.Combine(evidence, "dough.png"));
                        dialog.Preview.SetProgress(50); await Task.Delay(180); Capture(dialog, Path.Combine(evidence, "baking.png"));
                        dialog.Preview.SetProgress(99); await Task.Delay(180); Capture(dialog, Path.Combine(evidence, "golden.png"));
                        if (UiMotion.Enabled && !dialog.Preview.AnimationRunning) throw new InvalidDataException("Cooking animation did not run.");
                        dialog.Hide();
                        if (dialog.Preview.AnimationRunning) throw new InvalidDataException("Hidden preview retained animation timers.");
                        dialog.Show(); dialog.Preview.Reset();
                        foreach (var preset in Enum.GetValues<CompressionQuality>().Take(quality.Items.Count))
                        {
                            quality.SelectedIndex = (int)preset;
                            fps.SelectedItem=preset==CompressionQuality.Smaller&&fps.Items.Contains(30)?30:fps.Items.Cast<int>().Max();
                            await dialog.StartCompressionAsync().WaitAsync(TimeSpan.FromSeconds(30));
                            var result = dialog.Result ?? throw new InvalidDataException("Compression did not produce a result.");
                            if (!dialog.Preview.Ready || dialog.Busy || result.Bytes > 19_500_000) throw new InvalidDataException("Ready/size state is invalid.");
                            var data = dialog.CreateFileDropData(); var paths = data.GetFileDropList();
                            if (!data.GetDataPresent(DataFormats.FileDrop) || paths.Count != 1 || paths[0] != WindowsStorage.ResolveFile(result.Path) ||
                                new FileInfo(paths[0]!).Length != result.Bytes)
                                throw new InvalidDataException("Drag data does not contain exactly the measured output file.");
                            using (var runtime = new MediaFoundationRuntime())
                            using (var reader = MediaFactory.MFCreateSourceReaderFromURL(result.Path, null))
                            using (var type = reader.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0))
                            {
                                var size = type.GetUInt64(MediaTypeAttributeKeys.FrameSize); var profile = preset.Profile();
                                var scale=Math.Min(1,Math.Min(profile.Width/(double)sourceMetadata.Width,profile.Height/(double)sourceMetadata.Height));
                                if((size>>32)!=(uint)Math.Max(2,(int)(sourceMetadata.Width*scale)&~1)||(uint)size!=(uint)Math.Max(2,(int)(sourceMetadata.Height*scale)&~1))
                                    throw new InvalidDataException("Selected resolution was silently changed during compression.");
                            }
                            Mp4Inspector.Inspect(result.Path, expectAudio: true, maximumFrameRate: (int)fps.SelectedItem!);
                            await Task.Delay(200);
                            if (dialog.Preview.AnimationRunning) throw new InvalidDataException("Ready state retained idle animation timers.");
                            var progress=(ExportProgressBar)typeof(CompressionDialog).GetField("_progress",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(dialog)!;
                            if(!progress.Visible||progress.Value!=100||Descendants(dialog).OfType<Button>().Count(button=>button.Text=="Copy file")!=1||Descendants(dialog).OfType<Button>().Any(button=>button.Text.Contains("again")))throw new InvalidDataException("Ready compression did not retain its completed progress bar.");
                            Capture(dialog, Path.Combine(evidence, $"ready-{preset}.png"));
                            Console.WriteLine($"PASS {preset}: {result.Bytes} bytes; completed-only CF_HDROP; quality cap and decoding.");
                            // A changed output cannot be shared under a stale measured result.
                            var before = new FileInfo(result.Path).Length;
                            using (var changed = new FileStream(result.Path, FileMode.Append, FileAccess.Write)) changed.WriteByte(0);
                            refused = false;
                            try { dialog.CreateFileDropData(); } catch (IOException) { refused = true; }
                            using (var restore = new FileStream(result.Path, FileMode.Open, FileAccess.Write)) restore.SetLength(before);
                            if (!refused) throw new InvalidDataException("A changed output passed the transfer check.");
                        }
                        var detailed = dialog.Result!;
                        var clipboard=new DataObject();
                        var originalClipboard=Clipboard.GetDataObject();
                        foreach(var format in originalClipboard?.GetFormats(false)??[])
                        {
                            var value=originalClipboard!.GetData(format,false);
                            if(value is MemoryStream stream)value=new MemoryStream(stream.ToArray());
                            else if(value is Bitmap bitmap)value=new Bitmap(bitmap);
                            if(value is not null)clipboard.SetData(format,false,value);
                        }
                        try
                        {
                            var action=dialog.Controls.OfType<Control>().SelectMany(root=>Descendants(root)).OfType<RoundedButton>().Single(button=>button.Text=="Copy file");
                            action.PerformClick();
                            if(!Clipboard.ContainsFileDropList()||Clipboard.GetFileDropList()[0]!=WindowsStorage.ResolveFile(dialog.Result!.Path))
                                throw new InvalidDataException("Quick Share did not copy the completed file automatically.");
                        }
                        finally{dialog.CopyWhenReady=false;Clipboard.SetDataObject(clipboard,true,10,100);}
                        var reused = await Mp4Transcoder.CompressAsync(detailed.Path, Path.Combine(evidence, "unneeded.mp4"), 19_500_000,
                            new JsonLog(TextWriter.Null), null, CancellationToken.None, (CompressionQuality)quality.SelectedIndex,dialog.Options.FrameRate);
                        if (reused.Reencoded || reused.Path != detailed.Path || File.Exists(Path.Combine(evidence, "unneeded.mp4")))
                            throw new InvalidDataException("A fitting higher-detail output was unnecessarily encoded.");
                        var downscaled = await Mp4Transcoder.CompressAsync(detailed.Path, Path.Combine(evidence, "profile-downscale.mp4"), 19_500_000,
                            new JsonLog(TextWriter.Null), null, CancellationToken.None, CompressionQuality.Balanced);
                        if (!downscaled.Reencoded) throw new InvalidDataException("Already-small original bypassed the selected resolution cap.");
                        Console.WriteLine("PASS fitting output reuse and already-small higher-resolution input still honors the selected profile.");
                        quality.SelectedIndex = 0;
                        if (dialog.Result is not null || dialog.Preview.Ready) throw new InvalidDataException("Changed settings retained a stale result.");
                        var cancelButton = Descendants(dialog).OfType<Button>().Single(b => b.Text == "Done");
                        var cancelled = dialog.StartCompressionAsync(); cancelButton.PerformClick(); await cancelled.WaitAsync(TimeSpan.FromSeconds(30));
                        if (dialog.Result is not null || Directory.EnumerateFiles(Path.Combine(evidence, "Clips"), "*.partial.mp4").Any())
                            throw new InvalidDataException("Cancelled UI operation retained a result/partial file.");
                        if (!hash.AsSpan().SequenceEqual(SHA256.HashData(File.ReadAllBytes(input)))) throw new InvalidDataException("UI compression changed the original.");
                        Console.WriteLine("PASS free/custom layout, raw-to-golden progress, hidden/idle timer suspension, stale-result reset, changed-file refusal, UI cancellation cleanup and original preservation.");
                    }
                    catch (Exception error) { failure = error; }
                    finally { await dialog.CancelAndWaitAsync(); await context.ExitAsync(); }
                };
                dialog.Show(); Application.Run(context);
            }
            catch (Exception error) { failure = error; }
            finally
            {
                try { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
                catch (Exception error) { failure ??= error; }
            }
            if (failure is null) done.TrySetResult(); else done.TrySetException(failure);
        }) { IsBackground = true, Name = "Share dialog checks" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return done.Task.WaitAsync(TimeSpan.FromMinutes(2));
    }
    private static IEnumerable<Control> Descendants(Control root) => root.Controls.Cast<Control>().SelectMany(c => new[] { c }.Concat(Descendants(c)));
    private static void CheckBounds(Form dialog)
    {
        foreach (var control in Descendants(dialog).Where(c => c.Visible && c is Button or ComboBox or NumericUpDown))
        {
            var parent = control.Parent!;
            if (!parent.ClientRectangle.Contains(control.Bounds)) throw new InvalidDataException($"Clipped share control: {control.Text}, {control.Bounds}, parent {parent.ClientSize}");
        }
    }
    private static void Capture(Form dialog, string path)
    { using var image = new Bitmap(dialog.Width, dialog.Height); dialog.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); image.Save(path, ImageFormat.Png); }
}
