using System.Drawing.Imaging;
using System.Reflection;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using InstantReplay.Tray;

internal static class CompressionRefinementChecks
{
    internal static Task RunAsync(string source,string evidence)
    {
        CompressionChecks.Budget();ControlMotionChecks.Run();
        var full=Mp4Transcoder.VideoBitrate(19_500_000,TimeSpan.FromSeconds(30),true,CompressionQuality.HigherDetail);
        var reduced=Mp4Transcoder.VideoBitrate(19_500_000,TimeSpan.FromSeconds(30),true,CompressionQuality.HigherDetail,maximumFrameRate:55);
        Require(reduced<full,"Lower frame rate did not reduce the encoder budget.");
        Require(CompressionQuality.Uhd.Profile().Height==2160,"4K export is unavailable.");
        new SharingPreset("4K",4,500,false,FrameRate:240).Validate();
        Directory.CreateDirectory(Path.Combine(evidence,"Clips"));
        var input=Path.Combine(evidence,"Clips",Path.GetFileName(source));File.Copy(source,input);
        var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>
        {
            Exception? failure=null;
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);Application.EnableVisualStyles();
                RecorderPreferences.Save(Path.Combine(evidence,"settings.json"),30,shortcut:new ReplayShortcut(0x86,7));
                using var context=new TrayApplicationContext(evidence,enableEdgeTab:false,startRecording:false);
                var file=new FileInfo(input);var clip=new SavedClip(input,file.Name,file.LastWriteTime,file.Length);
                using var dialog=new CompressionDialog(context,clip);
                dialog.Shown+=async(_,_)=>
                {
                    try
                    {
                        await Ready(dialog);
                        var quality=Choice(dialog,"ShareQuality");var rate=Choice(dialog,"CompressionFrameRate");var destination=Choice(dialog,"ShareDestination");
                        Require(dialog.Options.Native&&quality.SelectedIndex==quality.Items.Count-1,"Compression did not default to original at source maximum.");
                        Require(quality.Visible&&!quality.Enabled&&rate.Visible&&!rate.Enabled,"Original controls must stay visible and locked.");
                        Require(Field<ExportProgressBar>(dialog,"_sizeEstimate").Visible&&Field<ExportProgressBar>(dialog,"_progress").Visible,"Original mode hid a size/progress bar.");
                        Capture(dialog,Path.Combine(evidence,"original.png"));
                        destination.SelectedIndex=0;
                        var sourceMetadata=ClipMediaAnalysis.ReadMetadata(input,CancellationToken.None);
                        Require(quality.Items.Count==(sourceMetadata.Height>=2160?5:sourceMetadata.Height>=1440?4:sourceMetadata.Height>=1080?3:sourceMetadata.Height>=720?2:1),"Source resolution options were truncated.");
                        if(quality.Items.Count>1)
                        {
                            quality.SelectedIndex=quality.Items.Count-1;var high=Field<Label>(dialog,"_hint").Text;
                            quality.SelectedIndex=0;Require(high!=Field<Label>(dialog,"_hint").Text,"Resolution changes left the estimate unchanged.");
                        }
                        if(rate.Items.Contains(55)&&rate.Items.Contains(60))
                        {
                            rate.SelectedItem=60;var high=Field<Label>(dialog,"_hint").Text;
                            rate.SelectedItem=55;Require(high!=Field<Label>(dialog,"_hint").Text,"55 FPS left the estimate unchanged.");
                        }
                        using(var quick=new CompressionDialog(context,clip,automatic:true))
                        {
                            quick.Show();await Ready(quick);
                            var modes=Choice(quick,"ShareDestination");var q=Choice(quick,"ShareQuality");var fps=Choice(quick,"CompressionFrameRate");
                            foreach(var index in new[]{0,1})
                            {
                                var button=All(modes).OfType<RoundedButton>().ElementAt(index);button.PerformClick();
                                var original=(q.SelectedIndex,fps.SelectedItem);
                                Require(q.SelectedIndex==q.Items.Count-1&&(int)fps.SelectedItem! == fps.Items.Cast<int>().Max(),"Upload preset dropped source resolution or FPS.");
                                q.SelectedIndex=0;fps.SelectedItem=fps.Items.Cast<int>().Min();
                                button.PerformClick();Require(original==(q.SelectedIndex,fps.SelectedItem),"Clicking the active Discord preset did not restore its defaults.");
                                await Task.Delay(350);Capture(quick,Path.Combine(evidence,$"discord-{index}.png"));
                            }
                            var boostedLimit=ShareUploadLimit.TargetBytes(100_000_000);
                            await quick.StartCompressionAsync().WaitAsync(TimeSpan.FromSeconds(60));
                            Require(quick.Result is { } boosted && boosted.Bytes<=boostedLimit,"Boosted compression exceeded its upload limit or failed.");
                            Console.WriteLine($"Boosted output: {quick.Result!.Bytes/1_000_000d:0.00} MB.");
                            quick.Close();
                        }
                        quality.SelectedIndex=quality.Items.Count-1;
                        if(rate.Items.Contains(55))rate.SelectedItem=55;
                        await dialog.StartCompressionAsync().WaitAsync(TimeSpan.FromSeconds(60));
                        var result=dialog.Result??throw new InvalidDataException("Compression failed.");
                        var output=ClipMediaAnalysis.ReadMetadata(result.Path,CancellationToken.None);
                        Require(result.Bytes<=19_500_000,"Compressed output exceeded the buffered Discord limit.");
                        Require(output.Height==Math.Min(sourceMetadata.Height,((CompressionQuality)quality.SelectedIndex).Profile().Height),"High quality compression lost the selected resolution.");
                        Require(output.FrameRate<=dialog.Options.FrameRate+.01,"Encoder exceeded selected FPS.");
                        await Task.Delay(500);
                        Require(Field<ExportProgressBar>(dialog,"_progress").Visible&&Field<ExportProgressBar>(dialog,"_progress").Value==100,"Completed progress bar disappeared.");
                        Capture(dialog,Path.Combine(evidence,"completed.png"));
                        using var sheet=new Bitmap(700,400);
                        using(var graphics=Graphics.FromImage(sheet))
                        {
                            graphics.Clear(Color.FromArgb(20,20,25));var names=AppearancePresets.Themes.Select(p=>p.Name).Append("Original").ToArray();
                            for(var i=0;i<names.Length;i++)AppBrand.DrawQualityBread(graphics,new(i%7*100,i/7*200,100,100),RecordingQuality.Uhd,names[i]);
                        }
                        sheet.Save(Path.Combine(evidence,"uhd-artwork.png"),ImageFormat.Png);
                        dialog.Hide();context.ShowWindow();
                        var window=Application.OpenForms.OfType<RecorderWindow>().Single();
                        window.ClientSize=new(1560,1000);
                        var display=Screen.AllScreens.FirstOrDefault(screen=>!screen.Primary)??Screen.PrimaryScreen!;
                        window.Location=display.WorkingArea.Location;
                        window.TopMost=true;
                        window.Activate();
                        await window.PrepareLaunchAsync();
                        window.OpenClip(clip);
                        var workspace = Field<TimelineWorkspace>(window,"_editorWorkspace");
                        var motion = Field<UiTransition>(workspace,"_trackTransition");
                        var firstAudioHeights = new HashSet<int>();
                        var revealFrames = new List<Bitmap>();
                        using var sampleAudio = new System.Windows.Forms.Timer { Interval = 15 };
                        sampleAudio.Tick += (_, _) =>
                        {
                            if (motion.ToolBounds is { } rows)
                                foreach (var row in rows.Where(pair => pair.Key.StartsWith("audio-",StringComparison.Ordinal)))
                                    if (firstAudioHeights.Add(row.Value.Height) && firstAudioHeights.Count is 2 or 5 or 8 && revealFrames.Count < 3)
                                    {
                                        var deck = workspace.Deck;
                                        var frame = new Bitmap(deck.Width, deck.Height);
                                        using var graphics = Graphics.FromImage(frame);
                                        graphics.CopyFromScreen(deck.PointToScreen(Point.Empty), Point.Empty, frame.Size);
                                        revealFrames.Add(frame);
                                    }
                        };
                        sampleAudio.Start();
                        await window.PreviewLoad;
                        await window.TimelineTransition;
                        sampleAudio.Stop();
                        for (var i=0;i<revealFrames.Count;i++)
                        {
                            using var frame = revealFrames[i];
                            frame.Save(Path.Combine(evidence,$"audio-reveal-{i+1}.png"),ImageFormat.Png);
                        }
                        if (UiMotion.Enabled && window.Editor.Timeline.TrackCount > 0)
                            Require(firstAudioHeights.Count > 2,"Initial audio rows never painted intermediate reveal heights.");
                        Console.WriteLine($"Initial audio reveal: {firstAudioHeights.Count} distinct row heights.");
                        var header = window.Controls.Find("EditorHeaderVideoDetails",true).Single();
                        Require(header.Visible&&header.Text.Contains("MB"),"Collapsed editor did not show file size.");
                        var trimEnd = Field<NumericUpDown>(window.Editor,"_end");
                        var originalDetails = header.Text;
                        trimEnd.Value /= 2;
                        Require(header.Text != originalDetails && header.Text.Contains("≈"),"Trim did not update the header estimate.");
                        trimEnd.Value = trimEnd.Maximum;
                        if(!window.InspectorExpanded){window.ToggleInspector();await window.Controls.OfType<UiTransition>().Single().Completion;}
                        await Task.Delay(500);
                        var details=window.Controls.Find("EditorVideoDetails",true).Single();
                        var size=window.Controls.Find("ShareOutputSummary",true).Single();
                        Require(details.Visible&&Math.Abs(details.Width-size.Width)<=2,"Video details does not share the file size footer equally.");
                        Require(window.Controls.Find("EditorVideoDetailsValue",true).Single().Text.Contains(sourceMetadata.Height.ToString()),"Footer omitted source video details.");
                        Require(Math.Abs(window.Preview.PreviewFrameRate-sourceMetadata.FrameRate)<.01,"Video details uses a fallback FPS instead of source metadata.");
                        Capture(window,Path.Combine(evidence,"editor.png"));
                        Field<RoundedButton>(window,"_customisationNav").PerformClick();
                        await window.Controls.OfType<UiTransition>().Single().Completion;
                        await Task.Delay(900);
                        var appearance = (PreferenceViewport)window.Controls.Find("CustomisationPage0",true).Single();
                        var offsets = new List<(int Offset,long At)>();
                        appearance.FramePainted += offset =>
                        {
                            if (offsets.Count == 0 || offsets[^1].Offset != offset)
                                offsets.Add((offset,System.Diagnostics.Stopwatch.GetTimestamp()));
                        };
                        for (var i=0;i<5;i++){appearance.ScrollWheel(-120);await Task.Delay(50);}
                        await Task.Delay(600);
                        if (UiMotion.Enabled)
                            Require(offsets.Count >= 15 && offsets.Zip(offsets.Skip(1)).All(pair=>pair.First.Offset<=pair.Second.Offset)
                                && appearance.WheelOffset == -appearance.AutoScrollPosition.Y,"Appearance scrolling skipped intermediate frames or snapped at handoff.");
                        Console.WriteLine($"Appearance scroll: {offsets.Count} distinct frames, {appearance.WheelOffset}px, p95 interval {offsets.Zip(offsets.Skip(1),(a,b)=>System.Diagnostics.Stopwatch.GetElapsedTime(a.At,b.At).TotalMilliseconds).Order().Skip((int)Math.Max(0,(offsets.Count-2)*.95)).FirstOrDefault():0.0} ms.");
                        Capture(window,Path.Combine(evidence,"appearance.png"));
                        context.SetAppearance(AppearancePresets.Themes.Single(p=>p.Name=="Blurple Night").Apply(context.Appearance));
                        Field<RoundedButton>(window,"_clipsNav").PerformClick();
                        await window.Controls.OfType<UiTransition>().Single().Completion;
                        await Task.Delay(350);
                        var search = Field<SearchField>(window,"_search");
                        using var searchFrame = new Bitmap(search.Width,search.Height);
                        using (var graphics = Graphics.FromImage(searchFrame))
                            graphics.CopyFromScreen(search.PointToScreen(Point.Empty),Point.Empty,searchFrame.Size);
                        searchFrame.Save(Path.Combine(evidence,"blurple-search.png"),ImageFormat.Png);
                        Require(searchFrame.GetPixel(searchFrame.Width/2,searchFrame.Height/2)==
                            searchFrame.GetPixel(searchFrame.Width/2,6),"Blurple search editor and outer field have different backgrounds.");
                        Console.WriteLine($"PASS original defaults/locked controls, preset resets, resolution/FPS estimates, persistent bars, {output.Width}x{output.Height} at {output.FrameRate:0.##} FPS, {result.Bytes} bytes, all UHD theme artwork.");
                    }
                    catch(Exception error){failure=error;}
                    finally{await dialog.CancelAndWaitAsync();await context.ExitAsync();}
                };
                dialog.Show();Application.Run(context);
            }
            catch(Exception error){failure=error;}
            finally{System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown();}
            if(failure is null)done.TrySetResult();else done.TrySetException(failure);
        }){IsBackground=true};
        thread.SetApartmentState(ApartmentState.STA);thread.Start();return done.Task.WaitAsync(TimeSpan.FromMinutes(2));
    }
    private static T Field<T>(object target,string name)=>(T)target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(target)!;
    private static async Task Ready(CompressionDialog dialog)=>Require(await Field<Task<bool>>(dialog,"_optionsReady"),"Clip metadata could not be read.");
    private static CompressionChoices Choice(Control root,string name)=>root.Controls.Find(name,true).OfType<CompressionChoices>().Single();
    private static IEnumerable<Control> All(Control root)=>root.Controls.Cast<Control>().SelectMany(c=>new[]{c}.Concat(All(c)));
    private static void Require(bool condition,string message){if(!condition)throw new InvalidDataException(message);}
    private static void Capture(Form dialog,string path){using var image=new Bitmap(dialog.Width,dialog.Height);dialog.DrawToBitmap(image,dialog.ClientRectangle);image.Save(path,ImageFormat.Png);}
}
