using InstantReplay.Poc;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using InstantReplay.Tray;

internal static class CaptureOptionsChecks
{
    internal static void ScreenChoices()
    {
        // Native controls install a WinForms synchronization context. Isolate
        // this UI-only check so later async core checks retain their MTA context.
        Exception? failure = null;
        var thread = new Thread(() => { try { CheckScreenChoices(); } catch (Exception error) { failure = error; } }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(5))) throw new TimeoutException("Screen choice check did not finish.");
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    private static void CheckScreenChoices()
    {
        Display[] displays = [new(1, "DISPLAY1", 1080, 1920), new(2, "DISPLAY2", 2560, 1440, true)];
        using var selector = new ComboBox();
        RecorderWindow.ReloadScreenChoices(selector, displays, displays);
        Require(selector.Items.OfType<Display>().SequenceEqual(displays), "A multi-screen summary replaced an individual display option.");
        Require(selector.SelectedItem is RecordingScreenChoice selected && selected.Screens.SequenceEqual(displays), "Reload lost the current multi-screen selection.");
        var all = selector.Items.OfType<RecordingScreenChoice>().Single(choice => choice.Label == "All screens");
        Require(RecorderWindow.ScreenTargets(all).SequenceEqual(displays), "All screens omits a connected screen.");
        Require(RecorderWindow.ScreenTargets(displays[0]).SequenceEqual(displays.Take(1)), "Selecting one screen retains the other screens.");
        Require(selector.Items.Cast<object>().Last() is string text && text == "Custom screens…" && RecorderWindow.ScreenTargets(text).Length == 0,
            "Custom screen action was treated as an applyable recording target.");
        RecorderWindow.ReloadScreenChoices(selector, displays, [displays[1]]);
        Require(ReferenceEquals(selector.SelectedItem, displays[1]) && selector.Items.OfType<Display>().Count() == 2, "Single-screen reload lost its identity.");
        RecorderWindow.ReloadScreenChoices(selector, [displays[1]], displays);
        Require(RecorderWindow.ScreenTargets(selector.SelectedItem).SequenceEqual(displays.Skip(1)), "Disconnected displays remain in the selected group.");
        RecorderWindow.ReloadScreenChoices(selector, [], displays);
        Require(selector.SelectedIndex == -1 && selector.Items.Count == 1, "Empty display list creates an invalid target.");
    }
    internal static void RetentionAndPreferences()
    {
        using var fixture=new Fixture(); var log=new JsonLog(TextWriter.Null); var prefs=Path.Combine(fixture.Root,"settings.json");
        RecorderPreferences.Save(prefs,30,displayNames:["DISPLAY1","DISPLAY2"],displayName:"DISPLAY1",replaySeconds:660);
        RecorderPreferences.Save(prefs,60,captureMicrophone:false);
        Require(RecorderPreferences.LoadReplaySeconds(prefs,log)==660 && RecorderPreferences.LoadDisplayNames(prefs,log).SequenceEqual(new[]{"DISPLAY1","DISPLAY2"}),"FPS change lost multi-screen or duration settings.");
        var before=File.ReadAllText(prefs);
        foreach(var duration in new[]{0,-1,ReplayDuration.MaximumSeconds+1})
        { try { RecorderPreferences.Save(prefs,60,replaySeconds:duration); throw new InvalidDataException("Invalid duration accepted."); } catch(ArgumentException) { } Require(File.ReadAllText(prefs)==before,"Rejected duration changed preferences."); }
        using(var video=new SegmentBuffer(fixture.Root))
        {
            video.SetRetention(ReplayDuration.Retention(660));
            foreach(var second in new[]{0,603}) { var path=Path.Combine(fixture.Root,$"segment-{second}.mp4"); File.WriteAllBytes(path,[1]); video.Add(new(path,TimeSpan.FromSeconds(second),TimeSpan.FromSeconds(second+3))); }
            using var lease=video.Snapshot(TimeSpan.FromSeconds(606),TimeSpan.FromSeconds(660)); Require(lease.Segments.Count==2,"Video history still expires at five minutes.");
        }
        var audioRoot=Path.Combine(fixture.Root,"audio"); Directory.CreateDirectory(audioRoot);
        using(var audio=new AudioSegmentBuffer(audioRoot,new(48000,2),log))
        {
            audio.SetRetention(ReplayDuration.Retention(660));
            audio.Append(new(TimeSpan.Zero,new byte[1920])); audio.Append(new(TimeSpan.FromSeconds(603),new byte[1920])); audio.Flush();
            using var lease=audio.Snapshot(TimeSpan.FromSeconds(606),TimeSpan.FromSeconds(660)); Require(lease.Segments.Count==2,"Audio history still expires at five minutes.");
        }
        foreach(var palette in IndicatorColourPreset.All)
        { var current=new AppearancePreferences { IndicatorX=.1,IndicatorY=.8,IndicatorRotation=90 }; var changed=palette.Apply(current).Validate(); Require(changed.IndicatorX==.1 && changed.IndicatorY==.8 && changed.IndicatorRotation==90,"Indicator colours changed placement."); }
    }
    internal static Task MultiScreenAsync(string evidence)
    {
        evidence=Path.GetFullPath(evidence); if(Directory.Exists(evidence))throw new IOException("Choose a fresh evidence directory."); Directory.CreateDirectory(evidence);
        var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>
        {
            Exception? failure=null;
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                using var context=new TrayApplicationContext(evidence,enableEdgeTab:false,startRecording:false); context.ShowWindow();
                var window=Application.OpenForms.OfType<RecorderWindow>().Single();
                window.BeginInvoke(async()=>
                {
                    try
                    {
                        await Task.Delay(700); await ((TaskCompletionSource)typeof(TrayApplicationContext).GetField("_startupReady",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(context)!).Task.WaitAsync(TimeSpan.FromSeconds(20)); var displays=context.AvailableDisplays().Take(2).ToArray(); Require(displays.Length==2,"Two connected displays are needed for this proof.");
                        Require(await context.ApplySettingsAsync(displays[0],30,false,quality:RecordingQuality.Compact),"Could not set test profile.");
                        Require(await context.SelectDisplaysAsync(displays),"Could not select both displays."); context.SetReplaySeconds(660);
                        var started=await context.SetRecordingAsync(true); Require(started && context.RecordingSessions.Count==2,$"Both capture sessions did not start: {started}, {context.RecordingSessions.Count} sessions, {context.LastErrorDetails}.");
                        var sessions=context.RecordingSessions.ToArray(); context.SetReplaySeconds(720);
                        Require(sessions.SequenceEqual(context.RecordingSessions),"Duration adjustment restarted capture.");
                        await Task.Delay(9500); Require(await context.SaveAsync(720) is not null,"Multi-screen save failed.");
                        Require(context.LastSavedReplays.Count==2 && context.LastSavedReplays.Select(clip=>clip.Path).Distinct().Count()==2,"Save did not produce one file per screen.");
                        foreach(var clip in context.LastSavedReplays)
                        { var thumbnail=await Task.Run(()=>ClipMediaAnalysis.Thumbnail(clip.Path,CancellationToken.None)); Require(thumbnail.Metadata.Duration.TotalSeconds>3 && thumbnail.Metadata.Width>0 && new FileInfo(clip.Path).Length>1000,"A screen produced an empty/invalid video."); }
                        Require(context.LastSavedReplays.Zip(displays).All(pair=>pair.First.Path.Contains(new string(pair.Second.Name.Where(char.IsLetterOrDigit).ToArray()))),"Multi-screen clips lack their screen identifiers.");
                        Require(await context.SetRecordingAsync(false) && context.RecordingSessions.Count==0,"Multi-screen stop left a session active.");
                        Console.WriteLine("PASS two real displays recorded and saved as separate labelled playable MP4s; custom 12-minute duration persists and changes without restarting capture; both sessions stopped cleanly.");
                    }
                    catch(Exception error) { failure=error; }
                    finally { await context.ExitAsync(); }
                });
                Application.Run(context);
            }
            catch(Exception error) { failure=error; }
            finally { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
            if(failure is null)done.TrySetResult();else done.TrySetException(failure);
        }) { IsBackground=true };
        thread.SetApartmentState(ApartmentState.STA);thread.Start(); return done.Task.WaitAsync(TimeSpan.FromMinutes(2));
    }
    private static void Require(bool value,string message) { if(!value)throw new InvalidDataException(message); }
}
