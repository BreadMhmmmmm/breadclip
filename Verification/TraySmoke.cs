using System.Windows.Forms;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Tray;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using Vortice.MediaFoundation;

internal static class TraySmoke
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(nint window, int command);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);
    public static Task RunAsync() => RunCoreAsync([30]);
    public static Task FrameRatesAsync() => RunCoreAsync([30, 144, 240]);
    public static Task WindowAsync() => RunCoreAsync([30, 144, 240, 144], showWindow: true);

    private static async Task RunCoreAsync(int[] frameRates, bool showWindow = false)
    {
        using var fixture = new Fixture();
        var preferencesPath = Path.Combine(fixture.Root, "settings.json");
        RecorderPreferences.Save(preferencesPath, frameRates[0]);
        var logPath = Path.Combine(fixture.Root, "recorder.jsonl");
        var bufferRoot = Path.Combine(Path.GetTempPath(), "InstantReplay.Poc");
        var buffersBefore = Directory.Exists(bufferRoot)
            ? Directory.EnumerateDirectories(bufferRoot).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var finished = new TaskCompletionSource<IReadOnlyList<(string Path, int Rate, int BoundarySamples)>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                // Leave enough completed history for fullscreen/inspector checks
                // to finish before playback naturally reaches the clip's end.
                using var timer = new System.Windows.Forms.Timer { Interval = showWindow ? 10000 : 5000 };
                using var context = new TrayApplicationContext(fixture.Root, enableEdgeTab: false);
                var notify=(NotifyIcon)typeof(TrayApplicationContext).GetField("_icon",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(context)!;
                using(var expected=AppBrand.CreateWindowIcon())
                {
                    using var actualImage=notify.Icon!.ToBitmap();using var expectedImage=expected.ToBitmap();
                    if(actualImage.Size!=expectedImage.Size)throw new InvalidDataException("Tray icon does not use application branding.");
                    for(var y=0;y<actualImage.Height;y++)for(var x=0;x<actualImage.Width;x++)
                        if(actualImage.GetPixel(x,y)!=expectedImage.GetPixel(x,y))throw new InvalidDataException("Tray icon differs from application branding.");
                }
                Console.WriteLine("Window smoke: tray host created");
                if (showWindow) context.ShowWindow();
                if (showWindow) TimelineChecks.Run();
                if (showWindow && !Application.OpenForms.OfType<RecorderWindow>().Single().DashboardVisible)
                    throw new InvalidOperationException("The app did not open on its dashboard.");
                if (showWindow)
                {
                    var initial = Application.OpenForms.OfType<RecorderWindow>().Single();
                    ShowWindow(initial.Handle, 0); context.ShowWindow();
                    if (!IsWindowVisible(initial.Handle)) throw new InvalidOperationException("A hidden native startup window could not be reopened.");
                    Console.WriteLine("PASS hidden native startup window reopens without restarting capture");
                }
                Console.WriteLine("Window smoke: window shown");
                var clips = new List<(string Path, int Rate, int BoundarySamples)>();
                var rateIndex = 0;
                Exception? failure = null;
                timer.Tick += async (_, _) =>
                {
                    timer.Stop();
                    try
                    {
                        if (context.FrameRate != frameRates[rateIndex])
                            throw new InvalidOperationException("The tray did not apply the selected frame rate.");
                        var captureDisplay = context.ActiveDisplay;
                        if (rateIndex == 0)
                        {
                            var session = context.RecordingSessions.Single();
                            var replaySeconds = context.ReplaySeconds;
                            var quality = context.Quality;
                            var fps = context.FrameRate;
                            var prompts = 0;
                            bool? KeepCurrentSettings() { prompts++; return null; }
                            var alternate = quality == RecordingQuality.High ? RecordingQuality.Balanced : RecordingQuality.High;
                            if (await context.ApplySettingsAsync(session.Display, fps, quality: alternate, confirmReplayReset: KeepCurrentSettings) ||
                                await context.SetFrameRateAsync(fps == 30 ? 60 : 30, KeepCurrentSettings) ||
                                prompts != 2 || context.Quality != quality || context.FrameRate != fps ||
                                context.ReplaySeconds != replaySeconds || !ReferenceEquals(context.RecordingSessions.Single(), session))
                                throw new InvalidOperationException("Canceling a quality or FPS restart changed the active replay session.");
                            Console.WriteLine("PASS canceled quality and FPS changes keep the replay session and configured length.");
                            if (!showWindow && frameRates.Length == 1 && session.CapturesMicrophone)
                            {
                                const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                                var recorder = session.GetType().GetField("_recorder", fields)!.GetValue(session)!;
                                var microphone = recorder.GetType().GetField("_microphone", fields)!.GetValue(recorder)!;
                                var failureSignal = (TaskCompletionSource)microphone.GetType().GetField("_failure", fields)!.GetValue(microphone)!;
                                failureSignal.SetException(new IOException("Injected microphone disconnect"));
                                var deadline = DateTime.UtcNow.AddSeconds(3);
                                bool ReportedDisconnect()
                                {
                                    using var stream = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                                    using var reader = new StreamReader(stream);
                                    return reader.ReadToEnd().Contains("tray_microphone_interrupted", StringComparison.Ordinal);
                                }
                                while (!ReportedDisconnect() && DateTime.UtcNow < deadline) await Task.Delay(20);
                                if (!ReportedDisconnect() || !context.MicrophoneStatus.Contains("Injected microphone disconnect", StringComparison.Ordinal))
                                    throw new InvalidOperationException("The tray did not surface the microphone failure.");
                                if (session.CapturesMicrophone || session.Failure.IsCompleted || !ReferenceEquals(context.RecordingSessions.Single(), session))
                                    throw new InvalidOperationException("Microphone failure interrupted video capture.");
                                Console.WriteLine("PASS microphone disconnect keeps the video session active; saving its replay next.");
                            }

                        }
                        var saveTask = context.SaveAsync(30);
                        var last = rateIndex == frameRates.Length - 1;
                        Task? exitTask = null;
                        if (last)
                        {
                            exitTask = context.ExitAsync();
                            if (!ReferenceEquals(exitTask, context.ExitAsync()))
                                throw new InvalidOperationException("Repeated tray exit did not await the same cleanup.");
                        }
                        var saved = await saveTask;
                        if (saved is null)
                        {
                            using var logReader = new StreamReader(new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
                            throw new InvalidOperationException("The tray did not save a replay. Recorder log:\n" + await logReader.ReadToEndAsync());
                        }
                        clips.Add((saved.Path, frameRates[rateIndex], saved.Result.Segments - 1));
                        if (showWindow)
                        {
                            using var runtime = new MediaFoundationRuntime();
                            using var reader = MediaFactory.MFCreateSourceReaderFromURL(saved.Path, null);
                            using var type = reader.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0);
                            var size = type.GetUInt64(MediaTypeAttributeKeys.FrameSize);
                            if (rateIndex == 1 && ((size >> 32) > 1280 || (uint)size > 720))
                                throw new InvalidDataException("Compact quality did not reach the encoder.");
                            if (last && captureDisplay is { Width: >= 2560, Height: >= 1440 } &&
                                ((size >> 32) != 2560 || (uint)size != 1440))
                                throw new InvalidDataException("1440p quality did not reach the native encoder.");
                        }
                        if (showWindow && !last)
                        {
                            var window = Application.OpenForms.OfType<RecorderWindow>().Single();
                            await window.RefreshClipsAsync();
                            if (rateIndex == 0)
                            {
                                await AudioDeviceChecks.RunAsync(context, window, preferencesPath);
                                await RecordingSwitchChecks.RunAsync(context, window, saved.Path);
                                await UiPolishChecks.RunAsync(window);
                            }
                            var list = window.Gallery;
                            if (rateIndex == 0)
                            {
                                await DashboardInteractionChecks.RunAsync(context, window);
                                foreach (var route in new[] { ("DashboardStorage", "StorageDetails") })
                                {
                                    window.Controls.Find(route.Item1, true).OfType<Button>().Single().PerformClick();
                                    if (!window.Controls.Find(route.Item2, true).Single().Visible) throw new InvalidOperationException("Dashboard detail route failed.");
                                    window.Controls.Find("BackToLibrary", true).OfType<Button>().Single().PerformClick();
                                    if (!window.DashboardVisible) throw new InvalidOperationException("Detail Back did not return to dashboard.");
                                }
                                window.Controls.Find("ShowAllSavedClips", true).OfType<Button>().Single().PerformClick();
                                if (!list.Visible) throw new InvalidOperationException("Clips widget did not open the library.");
                                Console.WriteLine("PASS dashboard startup, clickable performance/storage details, Back and library route");
                            }
                            var savedItem = list.Clips.SingleOrDefault(clip => clip.Path == saved.Path)
                                ?? throw new InvalidOperationException("The library did not show the saved clip.");
                            if (!context.CaptureMicrophone || !window.Controls.Find("MicrophoneEnabled", true).OfType<CheckBox>().Single().Checked)
                                throw new InvalidOperationException("The microphone preference did not reach the settings window.");
                            if (!context.MicrophoneStatus.StartsWith("Mic:", StringComparison.Ordinal))
                                throw new InvalidOperationException($"The opt-in window test requires microphone capture: {context.MicrophoneStatus}");
                            list.SelectPath(savedItem.Path, open: true);
                            if (rateIndex == 0 && UiMotion.Enabled)
                            {
                                var transition = window.Controls.OfType<UiTransition>().Single();
                                if (!transition.CoversNativeVideo || transition.Kind != NavigationMotion.OpenClip)
                                    throw new InvalidOperationException("Clip loading did not preserve its outgoing page under a depth transition.");
                            }
                            await window.PreviewLoad.WaitAsync(TimeSpan.FromSeconds(15));
                            var sourceLayout = InstantReplay.Poc.Audio.ClipAudioLayout.Read(saved.Path)
                                ?? throw new InvalidDataException("New replay did not preserve its source tracks.");
                            if (!sourceLayout.Tracks.Any(track => track.Name == "Microphone")) throw new InvalidDataException("Microphone source track is missing.");
                            if (window.Preview.LoadedPath != saved.Path || window.Preview.Duration <= TimeSpan.Zero || window.Preview.IsPlaying || !window.EditorVisible ||
                                window.Editor.Timeline.TrackCount != sourceLayout.Tracks.Count || window.Preview.AudioTrackCount != sourceLayout.Tracks.Count)
                                throw new InvalidOperationException("Selecting a clip did not load its preview automatically in the paused state.");
                            var back = window.Controls.Find("BackToLibrary", true).OfType<Button>().Single();
                            if (rateIndex == 0) await UiPolishChecks.CheckEditorButtonsAsync(window);
                            var originalWidth = window.Preview.Width;
                            var loadedPath = window.Preview.LoadedPath;
                            var resizes = 0;
                            void Resized(object? sender, EventArgs args) => resizes++;
                            window.Preview.SizeChanged += Resized;
                            window.ToggleInspector(); await Task.Delay(320);
                            if (resizes > 3) throw new InvalidOperationException("The inspector animation repeatedly resized the live video host.");
                            window.Preview.SizeChanged -= Resized;
                            if (window.InspectorExpanded || window.Editor.Visible || window.Preview.Width < originalWidth + 200)
                                throw new InvalidOperationException("Collapsing the inspector did not enlarge the video.");
                            window.ToggleInspector(); await Task.Delay(320);
                            if (!window.InspectorExpanded || !window.Editor.Visible || Math.Abs(window.Preview.Width - originalWidth) > 3)
                                throw new InvalidOperationException("Expanding the inspector did not restore its layout.");
                            window.Preview.Play(); await Task.Delay(180);
                            window.ToggleVideoFullscreen(); await Task.Delay(220);
                            if (!window.VideoIsFullscreen || window.Preview.FindForm() is not VideoFullscreen || window.Preview.LoadedPath != loadedPath || !window.Preview.IsPlaying)
                                throw new InvalidOperationException("Fullscreen did not preserve video playback.");
                            window.ToggleVideoFullscreen(); await Task.Delay(220);
                            if (window.VideoIsFullscreen || window.Preview.FindForm() != window || window.Preview.LoadedPath != loadedPath || !window.Preview.IsPlaying)
                                throw new InvalidOperationException($"Fullscreen exit did not restore the live player: fullscreen={window.VideoIsFullscreen}, owner={window.Preview.FindForm()?.Name}, samePath={window.Preview.LoadedPath == loadedPath}, playing={window.Preview.IsPlaying}, position={window.Preview.Position}, duration={window.Preview.Duration}.");
                            window.Preview.Pause();
                            if (rateIndex == 0) Console.WriteLine("PASS animated inspector layout and fullscreen preserve the loaded, playing video");
                            if (!window.ControlBox || !window.MinimizeBox || !window.MaximizeBox || !back.Visible)
                                throw new InvalidOperationException("The editor must retain Back and native window controls.");
                            var recorderBeforeBack = context.ActiveDisplay;
                            back.PerformClick();
                            if (window.EditorVisible || window.Preview.LoadedPath is not null || !window.Visible || context.ActiveDisplay != recorderBeforeBack)
                                throw new InvalidOperationException("Back did not release the editor and return to the library while recording continued.");
                            using (File.Open(saved.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                            list.SelectPath(savedItem.Path, open: true);
                            await window.PreviewLoad.WaitAsync(TimeSpan.FromSeconds(15));
                            if (window.Controls.Find("QuickQuality", true).OfType<ComboBox>().Single().SelectedItem is not RecordingQuality visibleQuality ||
                                visibleQuality != context.Quality || window.Controls.Find("QuickFrameRate", true).OfType<ComboBox>().Single().SelectedItem is not int visibleFps || visibleFps != frameRates[rateIndex])
                                throw new InvalidOperationException("The visible quality/FPS controls do not match recording.");
                            if (rateIndex == 0)
                            {
                                window.Controls.Find("Trim start in seconds", true).OfType<NumericUpDown>().Single().Value = 1;
                                window.Controls.Find("Trim end in seconds", true).OfType<NumericUpDown>().Single().Value = 3;
                                window.Preview.SetCrop(new VideoCrop(.25, .25, .75, .75));
                                var beforeEdits = Directory.GetFiles(context.ClipsDirectory, "Edit-*.mp4").Length;
                                await window.Editor.SaveAsync().WaitAsync(TimeSpan.FromSeconds(15));
                                if (window.Editor.Busy || Directory.GetFiles(context.ClipsDirectory, "Edit-*.mp4").Length != beforeEdits + 1)
                                    throw new InvalidDataException("The preview editor did not save an edited copy.");
                                if (!File.Exists(saved.Path)) throw new InvalidDataException("The preview editor removed its source.");
                                var edited = Directory.GetFiles(context.ClipsDirectory, "Edit-*.mp4").Single();
                                Mp4Inspector.Inspect(edited, expectAudio: true);
                                await window.RefreshClipsAsync();
                                var sort = window.Controls.Find("ClipSort", true).OfType<ComboBox>().Single();
                                sort.SelectedIndex = 2;
                                if (!list.Clips[0].IsEdited) throw new InvalidOperationException("Edited first did not group the edited copy before replays.");
                                sort.SelectedIndex = 0;
                                savedItem = list.Clips.Single(entry => entry.Path == saved.Path);
                            }
                            var sameSession = context.ActiveDisplay;
                            var sessionField = typeof(TrayApplicationContext).GetField("_session", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                            var sessionBeforeLevels = sessionField.GetValue(context);
                            var levels = new InstantReplay.Poc.Audio.AudioMixSettings(.7, 1.1, .6);
                            if (!await context.ApplySettingsAsync(sameSession!, frameRates[rateIndex], context.CaptureMicrophone, levels) ||
                                context.AudioMix != levels || !ReferenceEquals(sessionField.GetValue(context), sessionBeforeLevels))
                                throw new InvalidOperationException("Volume-only settings did not apply to the active recorder.");
                            if (list.Clips.Count > 1)
                            {
                                var another = list.Clips.First(item => item.Path != savedItem.Path);
                                list.SelectPath(another.Path, open: true); list.SelectPath(savedItem.Path, open: true);
                                await window.PreviewLoad.WaitAsync(TimeSpan.FromSeconds(15));
                                if (window.Preview.LoadedPath != saved.Path) throw new InvalidOperationException("Fast clip selection loaded a stale preview.");
                            }
                            await window.PreviewSelectedAsync();
                            if (window.Preview.LoadedPath != saved.Path || window.Preview.Duration <= TimeSpan.Zero)
                                throw new InvalidOperationException("The embedded player did not open the saved video.");
                            await Task.Delay(800);
                            if (!window.Preview.IsPlaying || window.Preview.Position < TimeSpan.FromMilliseconds(150))
                                throw new InvalidOperationException("Embedded video playback did not advance.");
                            window.Preview.Pause();
                            if (window.Preview.IsPlaying) throw new InvalidOperationException("Preview did not pause.");
                            window.Controls.Find("Trim start in seconds", true).OfType<NumericUpDown>().Single().Value = .2m;
                            window.Controls.Find("Trim end in seconds", true).OfType<NumericUpDown>().Single().Value = .7m;
                            window.Preview.Seek(TimeSpan.FromSeconds(.2)); window.Preview.Play();
                            await Task.Delay(1100);
                            if (window.Preview.IsPlaying || Math.Abs(window.Preview.Position.TotalSeconds - .7) > .15)
                                throw new InvalidOperationException("Normal Play did not stop at the selected trim end.");
                            window.Preview.Play(); await Task.Delay(150);
                            if (!window.Preview.IsPlaying || window.Preview.Position.TotalSeconds < .2 || window.Preview.Position.TotalSeconds >= .7)
                                throw new InvalidOperationException("Play after trim end did not restart within the selected range.");
                            window.Preview.Pause();
                            window.Preview.SetTrimRange(TimeSpan.FromSeconds(.5), TimeSpan.FromSeconds(.4)); window.Preview.Play();
                            if (window.Preview.IsPlaying) throw new InvalidOperationException("An invalid trim range still played.");
                            window.Preview.SetTrimRange(TimeSpan.FromSeconds(.2), TimeSpan.FromSeconds(.7));
                            var seek = window.Preview.Duration / 2;
                            window.Preview.Seek(seek);
                            await Task.Delay(250);
                            if (Math.Abs((window.Preview.Position - seek).TotalSeconds) > .3)
                                throw new InvalidOperationException("Preview did not seek within the saved clip.");
                            await window.RefreshClipsAsync();
                            if (window.Preview.LoadedPath != saved.Path)
                                throw new InvalidOperationException("Refreshing the library interrupted the current preview.");
                            window.Close();
                            if (window.IsDisposed || window.Visible || context.ActiveDisplay is null)
                                throw new InvalidOperationException("Closing the window stopped or disposed the recorder.");
                            if (window.Preview.LoadedPath is not null || window.Preview.IsPlaying)
                                throw new InvalidOperationException("Hiding the window kept the preview loaded.");
                            using (File.Open(saved.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                            context.ShowWindow();
                            if (!window.Visible) throw new InvalidOperationException("The library did not reopen from the tray host.");
                            if (rateIndex == 0)
                            {
                                var corrupt = Path.Combine(fixture.Root, "invalid.mp4");
                                await File.WriteAllTextAsync(corrupt, "not a video");
                                var rejected = false;
                                try { await window.Preview.OpenAsync(corrupt).WaitAsync(TimeSpan.FromSeconds(8)); }
                                catch (Exception error) when (error is not TimeoutException) { rejected = true; }
                                if (!rejected || window.Preview.LoadedPath is not null || window.Preview.IsPlaying)
                                    throw new InvalidOperationException("Invalid media did not fail cleanly and release playback.");
                            }
                        }
                        if (exitTask is not null) await exitTask;
                        else
                        {
                            if (!showWindow && rateIndex == 0)
                            {
                                var interrupted = context.RecordingSessions.Single();
                                const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                                var recorder = interrupted.GetType().GetField("_recorder", fields)!.GetValue(interrupted)!;
                                recorder.GetType().GetMethod("Fault", fields)!.Invoke(recorder, [new IOException("Injected capture interruption")]);
                                for (var attempt = 0; attempt < 120 && (!context.IsRecording || ReferenceEquals(context.RecordingSessions.FirstOrDefault(), interrupted)); attempt++)
                                    await Task.Delay(100);
                                if (!context.RecordingRequested || !context.IsRecording || ReferenceEquals(context.RecordingSessions.Single(), interrupted))
                                    throw new InvalidOperationException("The tray did not recover from a capture interruption.");
                                Console.WriteLine("PASS capture interruption automatically restarts recording.");
                            }
                            var nextRate = frameRates[++rateIndex];
                            var changed = showWindow
                                ? await context.ApplySettingsAsync(context.ActiveDisplay!, nextRate, captureMicrophone: rateIndex != frameRates.Length - 1,
                                    quality: rateIndex == 1 ? RecordingQuality.Compact : rateIndex == frameRates.Length - 1 ? RecordingQuality.Qhd : RecordingQuality.High)
                                : await context.SetFrameRateAsync(nextRate);
                            if (!changed)
                                throw new InvalidOperationException("The tray rejected a valid frame rate change.");
                            if (showWindow && rateIndex == frameRates.Length - 1 &&
                                (context.CaptureMicrophone || context.MicrophoneStatus != "Microphone off"))
                                throw new InvalidOperationException("Turning off microphone did not stop its source.");
                            if (showWindow && !Equals(Application.OpenForms.OfType<RecorderWindow>().Single()
                                .Controls.Find("FrameRateCap", true).OfType<ComboBox>().Single().SelectedItem, frameRates[rateIndex]))
                                throw new InvalidOperationException("The settings window did not follow the recorder's FPS cap.");
                            timer.Start();
                        }
                    }
                    catch (Exception error)
                    {
                        failure = error;
                        try { await context.ExitAsync(); }
                        catch (Exception cleanup) { failure = new AggregateException(error, cleanup); }
                    }
                };
                timer.Start();
                Application.Run(context);
                if (failure is not null) finished.TrySetException(failure);
                else if (clips.Count == frameRates.Length) finished.TrySetResult(clips);
                else finished.TrySetException(new InvalidOperationException("The tray exited without saving every rate."));
            }
            catch (Exception error) { finished.TrySetException(error); }
        }) { IsBackground = true, Name = "InstantReplay tray smoke" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        var clips = await finished.Task.WaitAsync(TimeSpan.FromSeconds(90));
        if (!thread.Join(TimeSpan.FromSeconds(10))) throw new TimeoutException("The tray did not exit after saving.");
        if (Directory.Exists(bufferRoot) && Directory.EnumerateDirectories(bufferRoot).Any(path => !buffersBefore.Contains(path)))
            throw new InvalidOperationException("The tray left its temporary rolling buffer behind.");
        var events = await File.ReadAllTextAsync(logPath);
        if (!events.Contains("\"name\":\"tray_recording_started\"", StringComparison.Ordinal) ||
            !events.Contains("\"name\":\"tray_replay_saved\"", StringComparison.Ordinal) ||
            !events.Contains("\"name\":\"capture_stopped\"", StringComparison.Ordinal))
            throw new InvalidOperationException("The tray did not record, save, and stop cleanly.");
        if (RecorderPreferences.LoadFrameRate(preferencesPath, new JsonLog(TextWriter.Null)) != frameRates[^1])
            throw new InvalidOperationException("The tray did not persist the selected frame rate.");
        if (showWindow && RecorderPreferences.LoadMicrophone(preferencesPath, new JsonLog(TextWriter.Null)))
            throw new InvalidOperationException("The tray did not persist the microphone-off setting.");
        foreach (var clip in clips) Mp4Inspector.Inspect(clip.Path, expectAudio: true, maximumFrameRate: clip.Rate,
            segmentBoundarySamples: clip.BoundarySamples);
        if (showWindow) Console.WriteLine("PASS embedded playback advances, pauses, seeks, survives refresh, rejects invalid media, and releases files on hide");
        Console.WriteLine($"PASS tray startup, save, and clean exit; frame rates: {string.Join(", ", frameRates)} FPS; preferences and test clips isolated from user data");
    }
}

