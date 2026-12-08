using System.Reflection;
using System.Threading.Channels;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Buffer;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;

if (args.SequenceEqual(new[] { "desktop-companion" })) return DesktopCompanionChecks.Run();

if (args.SequenceEqual(new[] { "audio-studio-discovery" }))
{
    try { await AudioStudioDiscoveryChecks.RunAsync(); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}
if (args.Length > 0 && args[0] == "audio-studio-cable")
{
    try
    {
        if (args.Length == 1) AudioStudioCableChecks.SelfTest();
        else if (args.Length == 2 && args[1] == "list") AudioStudioCableChecks.ListEndpoints();
        else if (args.Length == 2 && args[1] == "defaults") AudioStudioCableChecks.ListDefaults();
        else if (args.Length == 3 && args[1] == "probe") AudioStudioCableChecks.ProbeRender(args[2]);
        else if (args.Length == 4 && args[1] == "sustain") await AudioStudioCableChecks.RunAsync(args[2], args[3], sustained: true);
        else if (args.Length == 3) await AudioStudioCableChecks.RunAsync(args[1], args[2]);
        else throw new ArgumentException("Usage: audio-studio-cable [list | defaults | probe <render ID> | [sustain] <render ID> <capture ID>]");
        return 0;
    }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "gaming-mode-core" }))
{
    try { GamingModeChecks.State(); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "gaming-mode-foreground-fixture" }))
{
    var thread = new Thread(GamingModeChecks.ForegroundFixture);
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join();
    return 0;
}

if (args.Length >= 2 && args[0] == "scaling-visual-proof")
{
    var sample = args.Length >= 3 ? args[2] : Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "sample.mp4");
    try { await ScalingRegressionChecks.VisualProofAsync(Path.GetFullPath(sample), Path.GetFullPath(args[1])); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.SequenceEqual(new[] { "home-customisation-core" }))
{
    try { HomeCustomisationChecks.Core(); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}
if (args.SequenceEqual(new[] { "scaling-core" }))
{
    try { ScalingRegressionChecks.Core(); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}
if (args.Length == 2 && args[0] == "home-customisation-restart")
{
    try { await HomeCustomisationChecks.RestartAsync(args[1]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if(args.Length==3&&args[0]=="compression-refinement-checks")
{
    try{await CompressionRefinementChecks.RunAsync(args[1],args[2]);return 0;}
    catch(Exception error){Console.Error.WriteLine(error);return 1;}
}

if(args.Length==3&&args[0]=="sound-effects-checks")
{
    try{await SoundEffectsChecks.RunAsync(args[1],args[2]);return 0;}
    catch(Exception error){Console.WriteLine("FAIL sound effects: "+error);return 1;}
}

if(args.SequenceEqual(new[]{"taskbar-identity"})){TaskbarIdentityChecks.Run();return 0;}

if(args.Length==3&&args[0]=="splash-cold")
{
    try{await SplashRedesignChecks.ColdAsync(args[1],args[2]);return 0;}catch(Exception error){Console.Error.WriteLine(error);return 1;}
}

if(args.Length==2&&args[0]=="update-live")
{
    try{await AppUpdateChecks.LiveAsync(args[1]);return 0;}catch(Exception error){Console.Error.WriteLine(error);return 1;}
}

if(args.Length==3&&args[0]=="update-package")
{
    try{await AppUpdateChecks.PackageAsync(args[1],args[2]);return 0;}catch(Exception error){Console.Error.WriteLine(error);return 1;}
}

if(args.Length==3&&args[0]=="impact-observer")
{
    try{await GameImpactChecks.ObserverAsync(int.Parse(args[1]),args[2]);return 0;}catch(Exception error){Console.Error.WriteLine(error);return 1;}
}

if(args.Length==2&&args[0]=="file-drop-target")
{
    try{await FileDropTargetFixture.RunAsync(args[1]);return 0;}catch(Exception error){Console.Error.WriteLine(error);return 1;}
}

if(args.Length==3&&args[0]=="guided-design-proof")
{
    try{await GuidedEditorChecks.PrepareAsync(args[1],args[2]);return 0;}catch(Exception error){Console.Error.WriteLine(error);return 1;}
}

if(args.SequenceEqual(new[]{"scrub-range"}))
{
    try{await FullRangeScrubChecks.RunAsync();return 0;}catch(Exception error){Console.Error.WriteLine(error);return 1;}
}

if(args.Length==3&&args[0]=="native-share-smoke")
{
    try{await NativeShareChecks.RunAsync(args[1],args[2]);return 0;}catch(Exception error){Console.Error.WriteLine(error);return 1;}
}

if(args.Length==3&&args[0]=="focus-design-proof")
{
    try{await FocusStudioVisual.PrepareAsync(args[1],args[2]);return 0;}catch(Exception error){Console.Error.WriteLine(error);return 1;}
}

if(args.Length==3&&args[0]=="tiny-effects-smoke")
{
    try{await VideoEffectsChecks.TinyAsync(args[1],args[2]);return 0;}catch(Exception error){Console.Error.WriteLine(error);return 1;}
}
if(args.Length==2&&args[0]=="video-effects-smoke")
{
    try{await VideoEffectsChecks.RunAsync(args[1]);return 0;}catch(Exception error){Console.Error.WriteLine(error);return 1;}
}

if (args.Length == 2 && args[0] == "startup-targets-smoke")
{
    try { await StartupTargetChecks.RunAsync(Path.GetFullPath(args[1])); return 0; }
    catch(Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 1 && args[0] == "creator-hotkey-smoke")
{
    try { await CreatorHotkeyChecks.RunAsync(); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 2 && args[0] == "creator-media-smoke")
{
    try { await CreatorMediaChecks.RunAsync(Path.GetFullPath(args[1])); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 3 && args[0] == "caption-editor-smoke")
{
    try { await CaptionEditorChecks.RunAsync(args[1], args[2]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 4 && args[0] == "caption-smoke")
{
    try { await CaptionChecks.RunAsync(args[1], args[2], args[3]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.SequenceEqual(new[] { "first-window-profile" })) { FirstWindowProfile.Run(); return 0; }
if (args.SequenceEqual(new[] { "editor-prewarm" })) { EditorPrewarmChecks.Run(); return 0; }
if (args.Length == 3 && args[0] == "recording-soak")
{
    try { await RecordingSoak.RunAsync(Path.GetFullPath(args[1]), int.Parse(args[2])); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}
if (args.Length == 2 && args[0] == "capture-high-refresh-profile")
{
    try { await CaptureCadenceChecks.RunAsync(args[1], highRefresh: true); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}
if (args.Length == 2 && args[0] == "capture-cadence-60-smoke")
{
    try { await CaptureCadenceChecks.RunAsync(args[1]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 3 && args[0] == "recording-cadence-probe")
{
    try { RecordingCadenceProbe.Run(args[1], args[2]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 3 && args[0] == "ui-responsiveness-profile")
{
    try { await UiResponsivenessProfile.RunAsync(args[1], args[2]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 2 && args[0] == "nvenc-live-reuse-smoke")
{
    try { await NvencReuseChecks.LiveAsync(args[1]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 2 && args[0] == "nvenc-reuse-smoke")
{
    try { await NvencReuseChecks.RunAsync(args[1]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.SequenceEqual(new[] { "audit-settings-recovery" }))
{
    FrameRateChecks.CorruptSettings();
    Console.WriteLine("PASS invalid and oversized recording settings use existing defaults.");
    return 0;
}
if (args.SequenceEqual(new[] { "audit-replay-save-profile" }))
{
    await AuditPerformanceChecks.ReplaySaveAsync();
    return 0;
}
if (args.SequenceEqual(new[] { "audit-tray-idle-profile" }))
{
    await AuditPerformanceChecks.IdleTrayAsync();
    return 0;
}
if (args.SequenceEqual(new[] { "audit-library-buffer-profile" }))
{
    AuditPerformanceChecks.Run();
    return 0;
}
if(args.Length==2 && args[0]=="recording-performance-profile")
{
    try { RecordingPerformanceProfile.Run(args[1]); return 0; }
    catch(Exception error) { Console.Error.WriteLine(error);return 1; }
}
if (args.Length == 2 && args[0] == "capture-options-smoke")
{
    try { CaptureOptionsChecks.RetentionAndPreferences(); await CaptureOptionsChecks.MultiScreenAsync(args[1]); return 0; }
    catch(Exception error) { Console.Error.WriteLine(error); return 1; }
}
if (args.Length == 3 && args[0] == "customisation-smoke")
{
    try { CustomisationChecks.Preferences(); await CustomisationChecks.RunAsync(Path.GetFullPath(args[1]), Path.GetFullPath(args[2])); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

// Owned worker for exercising the setup timeout/cancellation boundary.
if (args.SequenceEqual(new[] { "--check-system" })) { await Task.Delay(TimeSpan.FromMinutes(1)); return 1; }

if (args.Length == 1 && args[0] == "duration-paint-smoke")
{
    try
    {
        using var choices = new ComboBox();
        (string Name, int Seconds)[] stops = [("30 seconds", 30), ("1 min", 60), ("2 min", 120), ("3 min", 180), ("4 min", 240), ("5 min", 300)];
        choices.Items.AddRange(stops.Select(stop => stop.Name).Append("Custom").ToArray());
        choices.SelectedIndex = 4;
        using var dial = new InstantReplay.Tray.RecordingDurationDial(choices, stops, () => 240) { Size = new Size(590, 148) };
        var position = typeof(InstantReplay.Tray.RecordingDurationDial).GetField("_position", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        using var frame = new Bitmap(dial.Width, dial.Height);
        using var painter = Graphics.FromImage(frame);
        for (var cycle = 0; cycle < 4; cycle++)
            for (var degrees = 6f; degrees <= 360; degrees += 6)
                foreach (var sweep in new[] { float.BitDecrement(degrees), degrees, float.BitIncrement(degrees) })
                {
                    position.SetValue(dial, (double)sweep / 360);
                    dial.PaintSurface(painter);
                }
        Console.WriteLine("PASS 720 duration dial paints at and around arc boundaries.");
        return 0;
    }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 2 && args[0] == "onboarding-smoke")
{
    try { DistributionChecks.State(); await DistributionChecks.WelcomeAsync(args[1]); Console.WriteLine("PASS setup and contextual tour."); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 3 && args[0] == "distribution-smoke")
{
    try { DistributionChecks.State(); await DistributionChecks.ProbeAsync(args[1]); await DistributionChecks.WelcomeAsync(args[2]); Console.WriteLine("PASS first-run setup, cancellation, library-only startup and read-only tour."); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 3 && args[0] == "inspect-cold")
{
    try { Console.WriteLine(ColdTransitionProof.Inspect(args[1], args[2])); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 3 && args[0] == "thumbnail-cache-smoke")
{
    try { await LibrarySelectionChecks.CacheAsync(args[1], args[2]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 2 && args[0] == "4k-smoke")
{
    try { await UhdSmoke.RunAsync(args[1]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 3 && args[0] == "hover-preview-smoke")
{
    try { await HoverPreviewSmoke.RunAsync(args[1], args[2]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 3 && args[0] == "magnify-smoke")
{
    try { MagnifyChecks.Geometry(); await MagnifyChecks.RunAsync(args[1], args[2]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 1 && args[0] == "borderless-access-check")
{
    return await InstantReplay.Tray.CaptureBorderAccess.RequestAsync(new JsonLog(Console.Out)) ? 0 : 2;
}

if (args.Length == 2 && args[0] == "edge-tab-smoke")
{
    try { await EdgeTabSmoke.RunAsync(args[1]); return 0; }
    catch (Exception error) { Console.Error.WriteLine($"FAIL Edge Tab: {error}"); return 1; }
}

if (args.Length == 2 && args[0] == "welcome-startup-smoke")
{
    try { await EdgeTabSmoke.RunAsync(args[1],welcome:true); return 0; }
    catch(Exception error) { Console.Error.WriteLine($"FAIL welcome startup: {error}"); return 1; }
}

if (args.Length == 2 && args[0] == "storage-location-smoke")
{
    try { StorageLocationChecks.Preferences(); await StorageLocationSmoke.RunAsync(args[1]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 1 && args[0] == "audio-level-checks")
{
    try { AudioMixChecks.Levels(); Console.WriteLine("PASS PCM audio levels: silence, both channels, full-scale limits, truncated input and unchanged samples"); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 2 && args[0] == "microphone-packet-check")
{
    try { MicrophonePacketProbe.Check(args[1]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 2 && args[0] == "microphone-packet-probe")
{
    try { MicrophonePacketProbe.Run(args[1]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 2 && args[0] == "nvenc-smoke")
{
    try { NvencSmoke.Run(args[1]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if(args.Length==3&&args[0]=="shared-audio-check")
{
    try{await SharedAudioChecks.RunAsync(args[1],args[2]);return 0;}
    catch(Exception error){Console.Error.WriteLine(error);return 1;}
}

if(args.Length==3&&args[0]=="imported-audio-check")
{
    try{await ImportedAudioChecks.RunAsync(args[1],args[2]);return 0;}
    catch(Exception error){Console.Error.WriteLine(error);return 1;}
}

if(args.Length==2&&args[0]=="mf-recording-smoke")
{
    try{await MfRecordingSmoke.RunAsync(args[1]);return 0;}
    catch(Exception error){Console.Error.WriteLine(error);return 1;}
}

if (args.Length == 2 && args[0] == "encoder-shutdown-probe")
{
    try { EncoderShutdownProbe.Run(args[1]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 3 && args[0] == "compression-dialog-smoke")
{
    try { await CompressionDialogSmoke.RunAsync(args[1], args[2]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 3 && args[0] == "voice-export-smoke")
{
    try { await VoiceExportSmoke.RunAsync(args[1], args[2]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}
if (args.Length == 2 && args[0] == "audio-tracks-inspect")
{
    AudioTracksProbe.Inspect(args[1]); return 0;
}

if (args.Length == 3 && args[0] == "audio-tracks-smoke")
{
    try { await AudioTracksSmoke.RunAsync(args[1], args[2]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length == 2 && args[0] == "audio-tracks-probe")
{
    try { AudioTracksProbe.Run(args[1]); return 0; }
    catch (Exception error) { Console.Error.WriteLine(error); return 1; }
}

if (args.Length is 3 or 4 && args[0] == "library-preview")
{
    try { await LibraryPreview.RunAsync(args[1], args[2], args.Length == 4 ? args[3] : "home"); return 0; }
    catch (Exception error) { Console.Error.WriteLine($"FAIL library preview: {error}"); return 1; }
}

if (args.Length == 3 && args[0] == "clip-media-smoke")
{
    try { ClipMediaSmoke.Run(args[1], args[2]); return 0; }
    catch (Exception error) { Console.Error.WriteLine($"FAIL clip media smoke: {error}"); return 1; }
}

if (args.Length == 3 && args[0] == "editor-smoke")
{
    try { await EditorSmoke.RunAsync(args[1], args[2]); return 0; }
    catch (Exception error) { Console.Error.WriteLine($"FAIL editor smoke: {error}"); return 1; }
}

if (args.Length == 3 && args[0] == "trim-export-quality-smoke")
{
    try { await TrimExportQualitySmoke.RunAsync(args[1], args[2]); return 0; }
    catch (Exception error) { Console.Error.WriteLine($"FAIL trim/export/quality smoke: {error}"); return 1; }
}

if (args.Length == 1 && args[0].Equals("frame-rate-checks", StringComparison.OrdinalIgnoreCase))
{
    try
    {
        FrameRateChecks.Bounds(); FrameRateChecks.Arguments(); FrameRateChecks.Preferences(); FrameRateChecks.AudioInputPreferences(); FrameRateChecks.FailedPreferenceSave();
        Console.WriteLine("PASS FPS bounds, console arguments, persistent preferences, and failed settings publication");
        return 0;
    }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL frame rate checks: {ex}"); return 1; }
}

if (args.Length == 1 && args[0].Equals("tray-smoke", StringComparison.OrdinalIgnoreCase))
{
    try { await TraySmoke.RunAsync(); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL tray smoke: {ex}"); return 1; }
}

if (args.Length == 1 && args[0].Equals("window-smoke", StringComparison.OrdinalIgnoreCase))
{
    try { await TraySmoke.WindowAsync(); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL window smoke: {ex}"); return 1; }
}

if (args.Length == 1 && args[0].Equals("frame-rate-tray-smoke", StringComparison.OrdinalIgnoreCase))
{
    try { await TraySmoke.FrameRatesAsync(); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL frame rate tray smoke: {ex}"); return 1; }
}

if (args.Length == 1 && args[0].Equals("encoder-failure-smoke", StringComparison.OrdinalIgnoreCase))
{
    try { await EncoderFailureSmoke.RunAsync(); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL encoder failure smoke: {ex}"); return 1; }
}

if (args.Length == 2 && args[0].Equals("rolling-timing-smoke", StringComparison.OrdinalIgnoreCase))
{
    try { await RollingTimingSmoke.RunAsync(args[1]); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL rolling timing smoke: {ex}"); return 1; }
}

if (args.Length == 2 && args[0].Equals("encoder-cadence-smoke", StringComparison.OrdinalIgnoreCase))
{
    try { await EncoderCadenceSmoke.RunAsync(args[1]); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL encoder cadence smoke: {ex}"); return 1; }
}

if (args.Length == 2 && args[0].Equals("encoder-setup-profile", StringComparison.OrdinalIgnoreCase))
{
    try { await EncoderSetupProfile.RunAsync(args[1]); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL encoder setup profile: {ex}"); return 1; }
}

if (args.Length >= 1 && args[0].Equals("reordered-video-smoke", StringComparison.OrdinalIgnoreCase))
{
    try
    {
        if (args.Length is < 2 or > 3 || args.Length == 3 && args[2] != "--software-fixture")
            throw new ArgumentException("Use reordered-video-smoke <new-directory> [--software-fixture].");
        await ReorderedVideoSmoke.RunAsync(args[1], softwareFixture: args.Length == 3);
        return 0;
    }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL reordered video fixture: {ex}"); return 1; }
}

if (args.Length >= 2 && args[0].Equals("high-refresh-probe", StringComparison.OrdinalIgnoreCase))
{
    try { await HighRefreshProbe.RunAsync(args[1], args.Length > 2 ? int.Parse(args[2]) : 240, args.Length > 3 ? double.Parse(args[3]) : 5); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL high-refresh probe: {ex}"); return 1; }
}

if (args.Length == 2 && args[0].Equals("capture-cadence-smoke", StringComparison.OrdinalIgnoreCase))
{
    try { await CaptureCadenceSmoke.RunAsync(args[1]); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL capture cadence smoke: {ex}"); return 1; }
}

if (args.Length == 1 && args[0].Equals("storage-failure-smoke", StringComparison.OrdinalIgnoreCase))
{
    try { await StorageFailureSmoke.RunAsync(); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL storage failure smoke: {ex}"); return 1; }
}

if (args.Length == 1 && args[0].Equals("export-failure-smoke", StringComparison.OrdinalIgnoreCase))
{
    try { await ExportFailureSmoke.RunAsync(); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL export failure smoke: {ex}"); return 1; }
}

if (args.Length == 5 && args[0].Equals("native-disk-full-worker", StringComparison.OrdinalIgnoreCase))
{
    try { await NativeDiskFullSmoke.RunAsync(args[1], args[2], args[3], int.Parse(args[4])); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL native disk-full worker: {ex}"); return 1; }
}

if (args.Length == 2 && args[0].Equals("physical-capture-smoke", StringComparison.OrdinalIgnoreCase))
{
    try { return await CaptureFailureSmoke.PhysicalAsync(args[1]); }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL physical capture smoke: {ex}"); return 1; }
}

if (args.Length == 2 && args[0].Equals("device-loss-smoke", StringComparison.OrdinalIgnoreCase))
{
    try { return await DeviceLossSmoke.RunAsync(args[1]); }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL device-loss smoke: {ex}"); return 1; }
}

if (args.Length == 1 && args[0].Equals("device-loss-interactive", StringComparison.OrdinalIgnoreCase))
{
    try
    {
        var directory = Path.GetFullPath(Path.Combine("gameplay-validation", $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-device-loss-interactive"));
        Console.WriteLine($"Evidence: {directory}");
        return await DeviceLossSmoke.RunAsync(directory, interactive: true);
    }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL interactive device-loss check: {ex}"); return 1; }
}

if (args.Length == 1 && args[0].Equals("capture-failure-smoke", StringComparison.OrdinalIgnoreCase))
{
    try { await CaptureFailureSmoke.RunAsync(); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL capture failure smoke: {ex}"); return 1; }
}

if (args.Length == 2 && args[0].Equals("capture-resume-smoke", StringComparison.OrdinalIgnoreCase))
{
    try { await CaptureResumeSmoke.RunAsync(args[1]); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL capture resume smoke: {ex}"); return 1; }
}

if (args.Length == 1 && args[0].Equals("hotkey-lifecycle-smoke", StringComparison.OrdinalIgnoreCase))
{
    try { HotkeyChecks.Run(); ShortcutChecks.Preferences(); await ShortcutChecks.RebindAsync(); Console.WriteLine("PASS immediate, concurrent, and repeated hotkey shutdown across ten startups"); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL hotkey lifecycle smoke: {ex}"); return 1; }
}

if (args.Length is 2 or 3 && args[0].Equals("remux-checks", StringComparison.OrdinalIgnoreCase))
{
    try { await RemuxChecks.RunAsync(args[1], args.Length == 3 ? args[2] : null); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL remux checks: {ex}"); return 1; }
}

if (args.Length == 3 && args[0].Equals("remux-duration-rejection-check", StringComparison.OrdinalIgnoreCase))
{
    try { await RemuxChecks.CheckDurationRejectionAsync(args[1], args[2]); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL remux duration rejection: {ex}"); return 1; }
}

if (args.Length == 1 && args[0].Equals("av-marker-checks", StringComparison.OrdinalIgnoreCase))
{
    try
    {
        AvMarkerChecks.Metadata(); AvMarkerChecks.Video(); AvMarkerChecks.Audio(); AvMarkerChecks.Layout();
        Console.WriteLine("PASS marker evidence validation and video/audio onset detection; no capture, window, or sound.");
        return 0;
    }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL A/V marker checks: {ex}"); return 1; }
}

if (args.Length == 2 && args[0].Equals("inspect-av-markers", StringComparison.OrdinalIgnoreCase))
{
    try { AvMarkerInspector.Inspect(Path.GetFullPath(args[1])); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL A/V marker inspection: {ex}"); return 1; }
}

if (args.Length >= 1 && args[0].Equals("av-marker-smoke", StringComparison.OrdinalIgnoreCase))
{
    try
    {
        var frameRate = FrameRateArgument.Parse(ref args);
        if (args.Length != 2) throw new ArgumentException("Use av-marker-smoke <new-evidence-directory> [--fps 1..240].");
        await AvMarkerSmoke.RunAsync(args[1], frameRate);
        return 0;
    }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL A/V marker smoke: {ex}"); return 1; }
}

if (args.Length is 3 or 4 && args[0].Equals("compression-smoke", StringComparison.OrdinalIgnoreCase))
{
    try { await CompressionSmoke.RunAsync(args[1], args[2], args.Length == 4 ? long.Parse(args[3]) : 1_000_000); return 0; }
    catch (Exception error) { Console.Error.WriteLine($"FAIL compression smoke: {error}"); return 1; }
}

if (args.Length == 1 && args[0].Equals("process-audio-smoke", StringComparison.OrdinalIgnoreCase))
{
    try { await ProcessAudioSmoke.RunAsync(); return 0; }
    catch (Exception error) { Console.Error.WriteLine($"FAIL process audio smoke: {error}"); return 1; }
}

if (args.Length == 1 && args[0] == "playback-reconnect-smoke")
{
    try { await AuditReliabilityChecks.PlaybackReconnectAsync(); return 0; }
    catch (Exception error) { Console.Error.WriteLine($"FAIL playback reconnect: {error}"); return 1; }
}

if (args is ["microphone-missing-smoke" or "playback-missing-smoke"])
{
    try { await AuditReliabilityChecks.MissingAtStartAsync(args[0][0] == 'm'); return 0; }
    catch (Exception error) { Console.Error.WriteLine($"FAIL {args[0]}: {error}"); return 1; }
}

if (args.Length == 1 && args[0] == "microphone-reconnect-smoke")
{
    try { await AuditReliabilityChecks.MicrophoneReconnectAsync(); return 0; }
    catch (Exception error) { Console.Error.WriteLine($"FAIL microphone reconnect: {error}"); return 1; }
}

if (args.Length == 2 && args[0].Equals("microphone-smoke", StringComparison.OrdinalIgnoreCase))
{
    try { await MicrophoneSmoke.RunAsync(args[1]); return 0; }
    catch (Exception error) { Console.Error.WriteLine($"FAIL microphone smoke: {error}"); return 1; }
}

if (args.Length == 1 && args[0].Equals("audio-loopback-smoke", StringComparison.OrdinalIgnoreCase))
{
    try { await AudioLoopbackSmoke.RunAsync(); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL audio loopback smoke: {ex}"); return 1; }
}

if (args.Length == 2 && args[0].Equals("inspect-video-timing", StringComparison.OrdinalIgnoreCase))
{
    try { Mp4Inspector.InspectVideoTiming(args[1]); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL video timing inspection: {ex}"); return 1; }
}

if (args.Length == 2 && args[0].Equals("inspect-audio", StringComparison.OrdinalIgnoreCase))
{
    try { Mp4Inspector.InspectAudio(args[1]); return 0; }
    catch (Exception ex) { Console.Error.WriteLine($"FAIL audio inspection: {ex}"); return 1; }
}

if (args.Length >= 2 && args[0].Equals("inspect", StringComparison.OrdinalIgnoreCase))
{
    try
    {
        int? frameRate = args.Any(argument => argument.Equals("--fps", StringComparison.OrdinalIgnoreCase))
            ? FrameRateArgument.Parse(ref args) : null;
        if (args.Length is not (2 or 3) || args.Length == 3 && !args[2].Equals("--audio", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Use inspect <mp4> [--audio] [--fps 1..240].");
        Mp4Inspector.Inspect(args[1], args.Length == 3, frameRate);
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"FAIL MP4 inspection: {ex.Message}");
        return 1;
    }
}
if (args.Length != 0)
{
    Console.Error.WriteLine("For a coordinated console test: device-loss-interactive (waits for keyboard confirmation).");
    Console.Error.WriteLine("For manual GPU-loss observation: device-loss-smoke <new-directory> (never resets the GPU).");
    Console.Error.WriteLine("For a manual disconnect test: physical-capture-smoke <new-directory>.");
    Console.Error.WriteLine("Use inspect <mp4> [--audio] [--fps 1..240], inspect-audio <mp4>, inspect-video-timing <mp4>, remux-checks <segment-directory>, inspect-av-markers <directory>, av-marker-checks, av-marker-smoke <new-directory> [--fps 1..240], audio-loopback-smoke, frame-rate-checks, frame-rate-tray-smoke, tray-smoke, encoder-failure-smoke, encoder-cadence-smoke <new-directory>, rolling-timing-smoke <new-directory>, capture-cadence-smoke <new-directory>, storage-failure-smoke, export-failure-smoke, capture-failure-smoke, capture-resume-smoke <new-directory>, hotkey-lifecycle-smoke, or omit arguments to run regression checks.");
    return 1;
}

var checks = new (string Name, Action Run)[]
{
    ("Gaming Mode policy and preference persistence", GamingModeChecks.State),
    ("Home layout transactions, widget registry and responsive geometry", HomeCustomisationChecks.Core),
    ("sidebar spring settles without jumps and compression hover moves only the arrow",ControlMotionChecks.Run),
    ("replay game attribution follows the captured interval, desktop transitions, monitor and save timestamp",GameAttributionChecks.Run),
    ("updates discover previews, reject unsafe origins/hashes/archive paths and preserve installed files on failure", AppUpdateChecks.Core),
    ("resolution-independent UI scaling preserves 1440p proportions across 1080p, 4K, ultrawide and mixed Windows DPI", ScalingRegressionChecks.Core),
    ("recording quality follows the selected displays", QualityDisplayChecks.Run),
    ("quality mascot painting tolerates empty bounds, all theme assets and GDI+ paint errors", ArtworkChecks.Run),
    ("microphone meter isolates the recording input, follows gain/device swaps and rejects stale samples", MicrophonePaneChecks.Core),
    ("indicator style migration, volume boost/limiter and launch preferences", CustomisationPolishChecks.PreferencesAndSound),
    ("toaster slot occlusion, lever stroke and welcome reading hold", PixelWelcomeChecks.Timing),
    ("original Codex pet source/proportions and transparent reference toaster", PixelWelcomeChecks.PetArtwork),
    ("Windows startup uses a quoted tray-only command and recording edge crops cleanly", SettingsGameChecks.StartupAndEdge),
    ("game FPS samples reject mixed processes, short windows and drifting baselines", GameImpactChecks.Statistics),
    ("timed zoom stays inside base crop and speed mapping is continuous and reversible", CreatorChecks.Timing),
    ("voice ducking preserves speech, releases, and linked limiter avoids clipping", CreatorChecks.Audio),
    ("game notes and sharing presets survive rename and reject stale/corrupt data", CreatorChecks.NotesAndPresets),
    ("screen choices retain singles, selected group, all and custom actions", CaptureOptionsChecks.ScreenChoices),
    ("multi-screen preferences and audio/video retention beyond five minutes", CaptureOptionsChecks.RetentionAndPreferences),
    ("studio presets, rotation, safe sound preferences and shared Home layout bounds", CustomisationStudioChecks.PreferencesAndLayout),
    ("appearance settings validate, publish atomically, preserve failed saves and keep readable theme text", CustomisationChecks.Preferences),
    ("first-run privacy, existing-user migration, corrupt/failed saves and selected display persistence", DistributionChecks.State),
    ("bulk clip deletion validates the entire batch before changing files", LibrarySelectionChecks.BatchValidation),
    ("clip storage selection persists, validates paths and preserves failed publications", StorageLocationChecks.Preferences),
    ("audio activity preserves PCM, reads every channel and handles silence/full scale", AudioMixChecks.Levels),
    ("video edits reject invalid times, crops and gains and align chroma edges", EditorChecks.Validation),
    ("magnify and pan share export framing across letterboxed viewports", MagnifyChecks.Geometry),
    ("save notices fall back to Windows when no recording indicator handles them", () =>
    {
        var enabled = new InstantReplay.Tray.AppearancePreferences { SaveNotice = true, IndicatorVisible = true };
        bool Fallback(InstantReplay.Tray.AppearancePreferences settings, bool primary = false, int additional = 0) =>
            InstantReplay.Tray.TrayApplicationContext.UsesSaveBalloon(settings, primary, additional);
        Require(Fallback(enabled) && !Fallback(enabled, primary: true) && !Fallback(enabled, additional: 1) &&
            !Fallback(enabled with { SaveNotice = false }) && !Fallback(enabled with { IndicatorVisible = false }),
            "Save notice fallback duplicated an indicator or ignored notification preferences.");
    }),
    ("high-DPI window minimums fit the real monitor work area", () =>
    {
        var minimum = InstantReplay.Tray.RecorderWindow.MinimumWindowSize;
        Require(minimum == new Size(1094, 939), "Responsive minimum window size drifted from the user-selected compact window.");
        var workArea = new Size(1920, 1080);
        Require(InstantReplay.Tray.WindowDpiLayout.MinimumForArea(minimum, 96, workArea) == minimum,
            "100% window minimum changed.");
        Require(InstantReplay.Tray.WindowDpiLayout.MinimumForArea(minimum, 120, new Size(1920, 920)) == new Size(1368, 920),
            "125% window minimum extends below the usable desktop.");
        Require(InstantReplay.Tray.WindowDpiLayout.MinimumForArea(minimum, 120, new Size(1280, 720)) == new Size(1280, 720),
            "Small 125% work areas cannot constrain the height independently.");
    }),
    ("synthetic hardware profiles enforce hardware-only Media Foundation encoding", HardwareCompatibilityChecks.MediaFoundationProfiles),
    ("invalid and oversized recording settings recover without rewriting user data", FrameRateChecks.CorruptSettings),
    ("recording quality persists across FPS changes and preserves old settings", EditorChecks.Quality),
    ("independent gameplay, microphone and Discord gains preserve duration and validate bounds", AudioMixChecks.Gains),
    ("recording volume preferences survive FPS changes and invalid input cannot overwrite them", AudioMixChecks.GainPreferences),
    ("compression budgets reserve audio and container space and reject impossible targets", CompressionChecks.Budget),
    ("microphone mono mixing preserves stereo channels and saturates instead of overflowing", AudioMixChecks.MixAndLimit),
    ("microphone QPC jitter preserves every sample while device gaps and resets retain their timing", AudioPacketClockChecks.Continuity),
    ("microphone sample rates resample to 48 kHz without losing signal or duration", AudioMixChecks.Resampling),
    ("microphone preferences persist with FPS and corrupt settings do not enable capture", AudioMixChecks.Preferences),
    ("shell/media directory paths resolve existing contents and preserve missing-folder errors", ClipLibraryChecks.PhysicalPaths),
    ("clip library excludes incomplete files and sorts saved metadata newest first", ClipLibraryChecks.Listing),
    ("clip rename preserves content and never overwrites an existing clip", ClipLibraryChecks.Renaming),
    ("clip operations reject paths outside the library and invalid names", ClipLibraryChecks.Bounds),
    ("recorder log stays bounded, keeps entry order and survives a locked file", AuditReliabilityChecks.LogRotation),
    ("clip library follows changed notes", AuditReliabilityChecks.LibraryNotes),
    ("only genuine audio device loss triggers reconnection", AuditReliabilityChecks.DeviceLoss),
    ("surround and high-rate outputs are mixed down instead of recorded silent", AuditReliabilityChecks.SurroundFormat),
    ("error logs preserve wrapped native HRESULTs, cause stacks and aggregate failures", JsonLogChecks.ErrorCauses),
    ("recording keeps MF work queues alive through stop and releases its reference exactly once", MediaFoundationLifetimeChecks.RecordingScope),
    ("GPU reset classification requires native device loss and recorder failure", DeviceLossSmoke.ClassificationChecks),
    ("native disk-full classification preserves wrapped causes and rejects other failures", NativeDiskFullSmoke.ErrorChecks),
    ("display notifications handle sent/posted messages, callback errors and concurrent disposal", DisplayChangeChecks.Run),
    ("marker evidence requires six finite ordered paint/playback requests", AvMarkerChecks.Metadata),
    ("repeated video frames do not duplicate marker onsets", AvMarkerChecks.Video),
    ("audio onsets survive packet boundaries and stereo channel changes", AvMarkerChecks.Audio),
    ("audio buffer preserves every PCM sample across packets and segment boundaries", AudioBufferChecks.PacketBoundaries),
    ("audio buffer trims negative, overlapping and late packets while preserving gaps", AudioBufferChecks.Discontinuities),
    ("audio retention protects save prefixes and rejects expired late packets", AudioBufferChecks.Retention),
    ("RGB32 marker inspection respects padded rows and signed pitch", AvMarkerChecks.Layout),
    ("recording frame rate is limited to 1 through 240 FPS", FrameRateChecks.Bounds),
("WGC frame pool retains headroom above three pinned pipeline frames", FrameRateChecks.FramePoolHeadroom),
("jitter-tolerant frame-rate gate preserves near-cadence FPS without exceeding cap", FrameRateChecks.JitterTolerantPacing),
("custom durations over 5 minutes retain and snapshot full history", FrameRateChecks.LongCustomDurationRetention),
    ("frame rate arguments preserve console paths and reject invalid caps", FrameRateChecks.Arguments),
    ("frame rate preferences persist and reject corrupt settings", FrameRateChecks.Preferences),
    ("shortcut preferences preserve bindings and clip capacity excludes unrelated disk usage", ShortcutChecks.Preferences),
    ("failed settings publication cleans up its temporary file", FrameRateChecks.FailedPreferenceSave),
    ("snapshot selects only overlapping segments", CheckOverlap),
    ("retention preserves pinned segments until the last release", CheckRetention),
    ("pending save pins requested video/audio before encoder admission", SaveRetentionChecks.PendingSave),
    ("audio retention deadlines and released pins prune immediately", AudioMaintenanceChecks.Expiration),
    ("pending save preserves encoder and both lease cleanup failures", SaveRetentionChecks.PendingSaveCleanupFailure),
    ("shutdown preserves an in-flight save lease", CheckShutdownLease),
    ("abandoned cleanup preserves active and fresh buffers", CheckAbandoned),
    ("normal shutdown removes the buffer directory", CheckNormalShutdown),
    ("failed buffer deletion releases the stopped recorder marker", CheckDeletionFailure),
    ("failed buffer deletion protects a pending save lease", CheckPinnedDeletionFailure),
    ("audio failure releases a waiting save flush", CheckAudioFailure),
    ("audio disk-full failure reaches saves and recorder shutdown", AudioFailureChecks.WriteFailure),
    ("audio flush and close failures detach the stream and release its handle", AudioFailureChecks.CloseFailure),
    ("repeated recorder shutdown waits for the same cleanup", CheckRecorderShutdown),
    ("shutdown drains an accepted save even when it fails", CheckRecorderSaveDrain),
    ("recording failure rejects new and queued saves with the original error", CheckSavesAfterFailure),
    ("shutdown preserves the first recording failure", CheckFirstFailure),
    ("audio device invalidation preserves its cause and restart guidance", CheckAudioDeviceInvalidation),
    ("disposal preserves recording and buffer cleanup errors", CheckCleanupFailure),
    ("session disposal preserves the original recorder failure stack", CheckSessionFailureStack),
    ("empty hardware encoding removes its incomplete MP4", CheckEmptyEncoding),
    ("capture failure reports and releases recorder resources", CheckCaptureFailure),
    ("capture start failure releases recorder resources", CheckCaptureStartFailure),
    ("encoder surface survives source reuse and wrapper disposal", GpuCopyCheck.Run),
    ("GPU sample pool caps allocations and recycles released samples", GpuCopyCheck.CheckPoolCapacity),
    ("rolling recorder rejects a third unfinished segment encoder", CheckEncoderLimit),
    ("busy timer rotation keeps forwarding open with two encoders", EncoderRotationChecks.TimerDeferral),
    ("prolonged timer rotation stall stops recording and cleans up", EncoderRotationChecks.TimerStallLimit),
    ("waiting save preserves a newer source after a competing rotation", EncoderRotationChecks.RotationWhileWaiting),
    ("rotation leaves forwarding open while waiting and stops on timeout", EncoderRotationChecks.Timeout),
    ("rotation preserves a closed encoder failure while waiting", EncoderRotationChecks.ClosedEncoderFailure),
    ("rotation rechecks encoder completion after a delayed timeout", EncoderRotationChecks.CompletedAtTimeout),
    ("rotation preserves recording failure after a slot frees at timeout", EncoderRotationChecks.RecordingFailureAtTimeout)
};
var failures = 0;
foreach (var check in checks)
{
    try { check.Run(); Console.WriteLine($"PASS {check.Name}"); }
    catch (Exception ex) { failures++; Console.Error.WriteLine($"FAIL {check.Name}: {ex.Message}"); }
}
Console.WriteLine($"{checks.Length - failures}/{checks.Length} checks passed.");
return failures == 0 ? 0 : 1;

static void CheckOverlap()
{
    using var fixture = new Fixture();
    using var buffer = new SegmentBuffer(fixture.Root);
    Add(buffer, "a", 0, 3);
    var expected = Add(buffer, "b", 3, 6);
    Add(buffer, "c", 6, 9);
    using var lease = buffer.Snapshot(TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(3));
    Require(lease.Segments.Count == 1 && lease.Segments[0] == expected, "Snapshot included a segment outside the requested interval.");
}

static void CheckRetention()
{
    using var fixture = new Fixture();
    using var buffer = new SegmentBuffer(fixture.Root);
    var old = Add(buffer, "old", 0, 3);
    using var first = buffer.Snapshot(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3));
    using var second = buffer.Snapshot(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3));
    var latest = Add(buffer, "latest", 300, 303);
    Require(File.Exists(old.Path), "Retention deleted a pinned segment.");
    using var current = buffer.Snapshot(TimeSpan.FromSeconds(303), TimeSpan.FromSeconds(300));
    Require(current.Segments.Count == 1 && current.Segments[0] == latest, "An expired segment was offered to a new save.");
    first.Dispose();
    Require(File.Exists(old.Path), "Releasing one lease deleted a segment used by another lease.");
    second.Dispose();
    Require(!File.Exists(old.Path), "The expired segment survived its last lease.");
    var lateCompletion = Add(buffer, "late-completion", 0, 3);
    Require(!File.Exists(lateCompletion.Path), "Out-of-order completion bypassed retention.");
}

static void CheckShutdownLease()
{
    using var fixture = new Fixture();
    using var buffer = new SegmentBuffer(fixture.Root);
    var segment = Add(buffer, "save", 0, 3);
    using var lease = buffer.Snapshot(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3));
    buffer.Dispose();
    Require(File.Exists(segment.Path), "Shutdown deleted footage while a save was still using it.");
    Require(File.ReadAllText(segment.Path) == "encoded fixture", "A save could not read its leased footage after shutdown.");
    Require(Directory.Exists(fixture.Root), "Shutdown removed the leased buffer directory.");
    RequireThrows<IOException>(() =>
    {
        using var marker = new FileStream(Path.Combine(fixture.Root, ".active"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    });
    RequireThrows<ObjectDisposedException>(() => buffer.Snapshot(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3)));
    RequireThrows<ObjectDisposedException>(() => buffer.Add(segment));
    lease.Dispose();
    Require(!Directory.Exists(fixture.Root), "The buffer directory survived its last save lease.");
    buffer.Dispose();
}

static void CheckAbandoned()
{
    using var fixture = new Fixture();
    var orphan = fixture.Child(Guid.NewGuid().ToString("N"));
    var inactive = fixture.Child(Guid.NewGuid().ToString("N"));
    var active = fixture.Child(Guid.NewGuid().ToString("N"));
    var fresh = fixture.Child(Guid.NewGuid().ToString("N"));
    var unrelated = fixture.Child("unrelated");
    File.WriteAllText(Path.Combine(inactive, ".active"), "");
    using var activeMarker = new FileStream(Path.Combine(active, ".active"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
    foreach (var path in new[] { orphan, inactive, active, unrelated })
        Directory.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-2));
    var removed = SegmentBuffer.CleanupAbandoned(fixture.Root, TimeSpan.FromHours(1));
    Require(removed == 2 && !Directory.Exists(orphan) && !Directory.Exists(inactive), "Old abandoned buffers were not removed.");
    Require(Directory.Exists(active) && Directory.Exists(fresh) && Directory.Exists(unrelated), "Cleanup removed a protected directory.");
    activeMarker.Dispose();
    Directory.SetLastWriteTimeUtc(active, DateTime.UtcNow.AddHours(-2));
    Require(SegmentBuffer.CleanupAbandoned(fixture.Root, TimeSpan.FromHours(1)) == 1, "A released stale buffer was not reclaimed.");
}

static void CheckNormalShutdown()
{
    using var fixture = new Fixture();
    var buffer = new SegmentBuffer(fixture.Root);
    Add(buffer, "video", 0, 3);
    File.WriteAllText(Path.Combine(fixture.Root, "incomplete.partial.mp4"), "partial");
    buffer.Dispose();
    Require(!Directory.Exists(fixture.Root), "Shutdown left temporary files behind.");
    buffer.Dispose();
}

static void CheckDeletionFailure()
{
    using var fixture = new Fixture();
    using var buffer = new SegmentBuffer(fixture.Root);
    var segment = Add(buffer, "locked", 0, 3);
    using var lockedFile = new FileStream(segment.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
    try
    {
        RequireThrows<IOException>(buffer.Dispose);
        Require(File.Exists(segment.Path), "Failed deletion removed the locked segment.");
        using var marker = new FileStream(Path.Combine(fixture.Root, ".active"), FileMode.Open,
            FileAccess.ReadWrite, FileShare.None);
    }
    finally
    {
        lockedFile.Dispose();
        buffer.Dispose();
    }
    Require(!Directory.Exists(fixture.Root), "Retry did not remove the stopped buffer.");
}

static void CheckPinnedDeletionFailure()
{
    using var fixture = new Fixture();
    using var buffer = new SegmentBuffer(fixture.Root);
    var pinned = Add(buffer, "pinned", 0, 3);
    var locked = Add(buffer, "locked", 3, 6);
    using var lease = buffer.Snapshot(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3));
    using var lockedFile = new FileStream(locked.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
    try
    {
        RequireThrows<IOException>(buffer.Dispose);
        Require(File.Exists(pinned.Path), "Failed cleanup deleted a leased segment.");
        RequireThrows<IOException>(() =>
        {
            using var marker = new FileStream(Path.Combine(fixture.Root, ".active"), FileMode.Open,
                FileAccess.ReadWrite, FileShare.None);
        });
        RequireThrows<IOException>(lease.Dispose);
        using var releasedMarker = new FileStream(Path.Combine(fixture.Root, ".active"), FileMode.Open,
            FileAccess.ReadWrite, FileShare.None);
    }
    finally
    {
        lockedFile.Dispose();
        lease.Dispose();
        buffer.Dispose();
    }
    Require(!Directory.Exists(fixture.Root), "Retry after the final lease left temporary files.");
}

static void CheckAudioFailure()
{
    using var fixture = new Fixture();
    var clock = new CaptureClock();
    clock.Start();
    // Initialize the real audio object without starting capture or its writer.
    var audio = new WasapiPcmBuffer(fixture.Root, clock, new JsonLog());
    var expected = new IOException("Injected audio write failure.");
    try
    {
        var snapshot = audio.SnapshotAsync(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3));
        Require(!snapshot.IsCompleted, "The flush was not waiting for the audio writer.");

        // Inject the same failure signal used by the capture and disk-writer error paths.
        // Keeping this in the check avoids adding a production fault-injection API.
        var field = typeof(WasapiPcmBuffer).GetField("_failure", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var failure = (TaskCompletionSource)field.GetValue(audio)!;
        failure.TrySetException(expected);
        try { snapshot.WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult(); }
        catch (IOException ex)
        {
            Require(ReferenceEquals(ex, expected), "The flush lost the original audio failure.");
            return;
        }
        throw new InvalidOperationException("The flush did not propagate the audio write failure.");
    }
    finally
    {
        try { audio.Dispose(); }
        catch (IOException error) when (ReferenceEquals(error, expected)) { }
    }
}

static void CheckRecorderShutdown()
{
    using var device = new CaptureDevice();
    using var capture = new EmptyCapture();
    var recorder = new RollingRecorder(device, capture, new Display(0, "test", 1920, 1080), new JsonLog(), new RecorderStats());
    var drain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    typeof(RollingRecorder).GetField("_forward", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(recorder, drain.Task);
    Task? firstStop = null;
    try
    {
        firstStop = recorder.StopAsync();
        Require(!firstStop.IsCompleted, "Stop did not wait for frame forwarding to drain.");
        var secondStop = recorder.StopAsync();
        Require(ReferenceEquals(firstStop, secondStop) && !secondStop.IsCompleted, "A repeated stop returned before cleanup finished.");
        var firstDispose = recorder.DisposeAsync().AsTask();
        var secondDispose = recorder.DisposeAsync().AsTask();
        Require(ReferenceEquals(firstDispose, secondDispose) && !firstDispose.IsCompleted, "Disposal did not share the pending cleanup.");
        Require(Directory.Exists(recorder.BufferDirectory), "Disposal deleted the buffer before forwarding drained.");
        RequireThrows<InvalidOperationException>(() => recorder.SaveAsync(TimeSpan.FromSeconds(30), "unused.mp4").GetAwaiter().GetResult());
        drain.TrySetResult();
        Task.WhenAll(firstStop, secondStop, firstDispose, secondDispose).WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
        Require(capture.StopCount == 1, "Repeated shutdown stopped capture more than once.");
        Require(!Directory.Exists(recorder.BufferDirectory), "Disposal left the recorder buffer behind.");
    }
    finally
    {
        drain.TrySetResult();
        firstStop?.GetAwaiter().GetResult();
        recorder.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}

static void CheckRecorderSaveDrain()
{
    using var device = new CaptureDevice();
    using var capture = new EmptyCapture();
    var recorder = new RollingRecorder(device, capture, new Display(0, "test", 1920, 1080), new JsonLog(), new RecorderStats());
    var gate = (SemaphoreSlim)typeof(RollingRecorder).GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(recorder)!;
    gate.Wait();
    var gateHeld = true;
    try
    {
        // Pause a real SaveAsync before rotation, without creating capture frames.
        var save = recorder.SaveAsync(TimeSpan.FromSeconds(30), "unused.mp4");
        var stop = recorder.StopAsync();
        var dispose = recorder.DisposeAsync().AsTask();
        Require(!save.IsCompleted && !stop.IsCompleted && !dispose.IsCompleted, "Shutdown bypassed an accepted save.");
        Require(capture.StopCount == 0, "Capture stopped before the accepted save finished.");
        Require(Directory.Exists(recorder.BufferDirectory), "Shutdown released the save's buffer prematurely.");
        RequireThrows<InvalidOperationException>(recorder.Start);
        RequireThrows<InvalidOperationException>(() => recorder.SaveAsync(TimeSpan.FromSeconds(30), "unused.mp4").GetAwaiter().GetResult());
        gate.Release();
        gateHeld = false;
        // No frames were supplied, so the accepted save fails. Cleanup must still finish.
        RequireThrows<InvalidOperationException>(() => save.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult());
        Task.WhenAll(stop, dispose).WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
        Require(capture.StopCount == 1 && !Directory.Exists(recorder.BufferDirectory), "A failed save prevented recorder cleanup.");
    }
    finally
    {
        if (gateHeld) gate.Release();
        recorder.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}

static void CheckSavesAfterFailure()
{
    using var device = new CaptureDevice();
    using var capture = new EmptyCapture();
    using var events = new StringWriter();
    var recorder = new RollingRecorder(device, capture, new Display(0, "test", 1920, 1080),
        new JsonLog(events), new RecorderStats());
    var gate = (SemaphoreSlim)typeof(RollingRecorder).GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic)!
        .GetValue(recorder)!;
    gate.Wait();
    var held = true;
    var injected = new IOException("Injected device loss while a save is queued.");
    try
    {
        var save = recorder.SaveAsync(TimeSpan.FromSeconds(30), "unused.mp4");
        Require(!save.IsCompleted, "The save did not wait for rotation.");
        typeof(RollingRecorder).GetMethod("Fault", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(recorder, [injected]);
        RequireOriginalFailure(() => recorder.SaveAsync(TimeSpan.FromSeconds(30), "unused.mp4")
            .WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(), injected);
        var timer = (CancellationTokenSource)typeof(RollingRecorder).GetField("_stopTimer", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(recorder)!;
        Require(timer.IsCancellationRequested, "Recording failure left segment rotation active.");
        var stop = recorder.StopAsync();
        Require(!stop.IsCompleted, "Shutdown bypassed the queued save.");
        gate.Release();
        held = false;
        RequireOriginalFailure(() => save.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(), injected);
        try
        {
            stop.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
            throw new InvalidOperationException("Shutdown ignored the queued save's recording failure.");
        }
        catch (IOException error) when (ReferenceEquals(error.InnerException, injected)) { }
        Require(typeof(RollingRecorder).GetField("_nextSegment", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(recorder) is 0, "A save opened a segment after recording failed.");
    }
    finally
    {
        if (held) gate.Release();
        try { recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); }
        catch (IOException error) when (ReferenceEquals(error.InnerException, injected)) { }
    }
    Require(!Directory.Exists(recorder.BufferDirectory), "The queued failed save prevented buffer cleanup.");
}

static void CheckFirstFailure()
{
    using var device = new CaptureDevice();
    using var capture = new EmptyCapture();
    using var events = new StringWriter();
    var recorder = new RollingRecorder(device, capture, new Display(0, "test", 1920, 1080),
        new JsonLog(events), new RecorderStats());
    var original = new IOException("Injected initial capture failure.");
    var later = new IOException("Injected later audio failure.");
    var audio = (WasapiPcmBuffer?)typeof(RollingRecorder).GetField("_audio", BindingFlags.Instance | BindingFlags.NonPublic)!
        .GetValue(recorder) ?? throw new InvalidOperationException("The test requires a playback endpoint.");
    try
    {
        typeof(RollingRecorder).GetMethod("Fault", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(recorder, [original]);
        var audioFailure = (TaskCompletionSource)typeof(WasapiPcmBuffer)
            .GetField("_failure", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(audio)!;
        audioFailure.TrySetException(later);
        RequireOriginalFailure(() => recorder.Failure.GetAwaiter().GetResult(), original);
        try
        {
            recorder.StopAsync().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
            throw new InvalidOperationException("Shutdown ignored the initial recording failure.");
        }
        catch (IOException error) when (ReferenceEquals(error.InnerException, original)) { }
    }
    finally
    {
        try { recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); }
        catch (AggregateException error) when (error.InnerExceptions.Count == 2 &&
            ReferenceEquals(error.InnerExceptions[0].InnerException, original) && ReferenceEquals(error.InnerExceptions[1], later)) { }
    }
    Require(!Directory.Exists(recorder.BufferDirectory), "Multiple recording failures prevented cleanup.");
}

static void CheckAudioDeviceInvalidation()
{
    var native = new System.Runtime.InteropServices.COMException("Device invalidated", unchecked((int)0x88890004));
    var expected = (IOException)WasapiPcmBuffer.ExplainDeviceFailure(native, "test playback device");
    Require(expected is IOException && ReferenceEquals(expected.InnerException, native) &&
        expected.Message.Contains("test playback device") && expected.Message.Contains("restart recording"),
        "Device invalidation lost its native cause or recovery guidance.");
    var other = new System.Runtime.InteropServices.COMException("Other native failure", unchecked((int)0x80004005));
    Require(ReferenceEquals(WasapiPcmBuffer.ExplainDeviceFailure(other, "test"), other),
        "An unrelated native failure was reclassified as device invalidation.");
    var disk = new IOException("Injected disk failure");
    Require(ReferenceEquals(WasapiPcmBuffer.ExplainDeviceFailure(disk, "test"), disk),
        "An unrelated storage failure was replaced.");

    using var device = new CaptureDevice();
    using var capture = new EmptyCapture();
    using var events = new StringWriter();
    var recorder = new RollingRecorder(device, capture, new Display(0, "test", 1920, 1080),
        new JsonLog(events), new RecorderStats());
    try
    {
        recorder.Start();
        var audio = (WasapiPcmBuffer?)typeof(RollingRecorder)
            .GetField("_audio", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(recorder)
            ?? throw new InvalidOperationException("The test requires a playback endpoint.");
        var failure = (TaskCompletionSource)typeof(WasapiPcmBuffer)
            .GetField("_failure", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(audio)!;
        failure.TrySetException(expected);
        RequireOriginalFailure(() => recorder.Failure.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(), expected);
        try
        {
            recorder.StopAsync().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
            throw new InvalidOperationException("Device invalidation did not stop recording.");
        }
        catch (IOException error) when (ReferenceEquals(error.InnerException, expected))
        {
            Require(error.Message.Contains("test playback device") && error.Message.Contains("restart recording"),
                "Shutdown hid the device failure guidance.");
        }
    }
    finally
    {
        try { recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); }
        catch (IOException error) when (ReferenceEquals(error.InnerException, expected)) { }
    }
    Require(!Directory.Exists(recorder.BufferDirectory), "Device invalidation left its rolling buffer behind.");
}

static void CheckCleanupFailure()
{
    using var device = new CaptureDevice();
    using var capture = new EmptyCapture();
    using var events = new StringWriter();
    var recorder = new RollingRecorder(device, capture, new Display(0, "test", 1920, 1080),
        new JsonLog(events), new RecorderStats());
    var buffer = (SegmentBuffer)typeof(RollingRecorder).GetField("_buffer", BindingFlags.Instance | BindingFlags.NonPublic)!
        .GetValue(recorder)!;
    var segment = Add(buffer, "locked", 0, 3);
    using var lockedFile = new FileStream(segment.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
    var original = new IOException("Injected recording failure before blocked cleanup.");
    try
    {
        typeof(RollingRecorder).GetMethod("Fault", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(recorder, [original]);
        var disposal = recorder.DisposeAsync().AsTask();
        Require(ReferenceEquals(disposal, recorder.DisposeAsync().AsTask()), "Failed disposal did not share its cleanup task.");
        try
        {
            disposal.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
            throw new InvalidOperationException("Disposal ignored recording or cleanup failure.");
        }
        catch (AggregateException error) when (error.InnerExceptions.Count == 2 &&
            ReferenceEquals(error.InnerExceptions[0].InnerException, original) && error.InnerExceptions[1] is IOException) { }
        using var marker = new FileStream(Path.Combine(recorder.BufferDirectory, ".active"), FileMode.Open,
            FileAccess.ReadWrite, FileShare.None);
    }
    finally
    {
        lockedFile.Dispose();
        // Disposal has already released the recorder. Retry only its failed buffer deletion.
        buffer.Dispose();
    }
    Require(!Directory.Exists(recorder.BufferDirectory), "Cleanup retry after combined errors left the buffer behind.");
}

static void CheckSessionFailureStack()
{
    using var fixture = new Fixture();
    using var device = new CaptureDevice();
    using var capture = new EmptyCapture();
    var display = new Display(0, "test", 1920, 1080);
    var recorder = new RollingRecorder(device, capture, display, new JsonLog(TextWriter.Null), new RecorderStats());
    var session = (InstantReplay.Poc.RollingSession)Activator.CreateInstance(typeof(InstantReplay.Poc.RollingSession),
        BindingFlags.Instance | BindingFlags.NonPublic, null,
        [device, capture, recorder, fixture.Root, display, 30, null], null)!;
    var original = new IOException("Injected recording failure for session cleanup.");
    typeof(RollingRecorder).GetMethod("Fault", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(recorder, [original]);
    IOException? stopFailure = null;
    try { recorder.StopAsync().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); }
    catch (IOException error) when (ReferenceEquals(error.InnerException, original)) { stopFailure = error; }
    try
    {
        Require(stopFailure?.StackTrace?.Contains("RollingRecorder.StopCoreAsync", StringComparison.Ordinal) == true,
            "The test did not establish the original recorder failure stack.");
        var disposal = session.DisposeAsync().AsTask();
        Require(ReferenceEquals(disposal, session.DisposeAsync().AsTask()), "Repeated session disposal did not share cleanup.");
        Exception? observed = null;
        try { disposal.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); }
        catch (IOException error) { observed = error; }
        Require(ReferenceEquals(observed, stopFailure), "Session disposal replaced the original recorder error.");
        Require(observed!.StackTrace?.Contains("RollingRecorder.StopCoreAsync", StringComparison.Ordinal) == true,
            "Session disposal erased the recorder failure stack.");
        Require(!Directory.Exists(recorder.BufferDirectory), "Failed session disposal retained the rolling buffer.");
    }
    finally
    {
        try { session.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); }
        catch (IOException error) when (ReferenceEquals(error.InnerException, original)) { }
    }
}

static void RequireOriginalFailure(Action action, IOException expected)
{
    try { action(); }
    catch (IOException error) when (ReferenceEquals(error, expected)) { return; }
    throw new InvalidOperationException("The operation did not report the original recording failure.");
}

static void CheckEmptyEncoding()
{
    using var fixture = new Fixture();
    using var device = new CaptureDevice();
    using var capture = new EmptyCapture();
    capture.Stop();
    var output = Path.Combine(fixture.Root, "empty.mp4");
    var encoder = VideoEncoders.Create(device, new RecorderStats());
    RequireThrows<IOException>(() => encoder.EncodeAsync(capture,
        new Display(0, "test", 1920, 1080), output).GetAwaiter().GetResult());
    Require(!File.Exists(output) && Directory.GetFiles(fixture.Root, "*.partial.mp4").Length == 0,
        "An unsuccessful encode left an MP4 or partial file behind.");
}

static void CheckCaptureFailure()
{
    using var device = new CaptureDevice();
    using var capture = new EmptyCapture();
    var recorder = new RollingRecorder(device, capture, new Display(0, "test", 1920, 1080), new JsonLog(), new RecorderStats());
    var bufferDirectory = recorder.BufferDirectory;
    var injected = new IOException("Injected capture device failure.");
    try
    {
        recorder.Start();
        capture.Fail(injected);
        try { recorder.Failure.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); }
        catch (IOException ex)
        {
            Require(ReferenceEquals(ex, injected), "The recorder lost the original capture failure.");
            RequireThrows<IOException>(() => recorder.StopAsync().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult());
            return;
        }
        throw new InvalidOperationException("The recorder did not report capture failure.");
    }
    finally
    {
        try { recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); }
        catch (IOException) { /* The expected forwarding failure also faults StopAsync. */ }
        Require(!Directory.Exists(bufferDirectory), "Capture failure left a temporary buffer behind.");
    }
}

static void CheckCaptureStartFailure()
{
    using var device = new CaptureDevice();
    using var capture = new EmptyCapture { StartError = new UnauthorizedAccessException("Injected capture permission failure.") };
    var recorder = new RollingRecorder(device, capture, new Display(0, "test", 1920, 1080), new JsonLog(), new RecorderStats());
    var bufferDirectory = recorder.BufferDirectory;
    try { RequireThrows<UnauthorizedAccessException>(recorder.Start); }
    finally { recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); }
    Require(!Directory.Exists(bufferDirectory), "Capture startup failure left a temporary buffer behind.");
}

static void CheckEncoderLimit()
{
    using var device = new CaptureDevice();
    using var capture = new EmptyCapture();
    var recorder = new RollingRecorder(device, capture, new Display(0, "test", 1920, 1080), new JsonLog(), new RecorderStats());
    var encodes = (List<Task<Segment>>)typeof(RollingRecorder)
        .GetField("_encodes", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(recorder)!;
    var first = new TaskCompletionSource<Segment>(TaskCreationOptions.RunContinuationsAsynchronously);
    var second = new TaskCompletionSource<Segment>(TaskCreationOptions.RunContinuationsAsynchronously);
    encodes.Add(first.Task);
    encodes.Add(second.Task);
    try
    {
        var begin = typeof(RollingRecorder).GetMethod("BeginSegment", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Exception? failure = null;
        try { begin.Invoke(recorder, new object?[] { TimeSpan.Zero, null }); }
        catch (TargetInvocationException error) { failure = error.InnerException; }
        Require(failure is IOException, "A third encoder was accepted while two encoders remained pending.");
        Require(encodes.Count == 2 && ReferenceEquals(encodes[0], first.Task) && ReferenceEquals(encodes[1], second.Task),
            "Encoder rejection changed existing pending work.");
        Require(typeof(RollingRecorder).GetField("_current", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(recorder) is null, "Encoder rejection created a new segment source.");
    }
    finally
    {
        encodes.Clear(); // The injected tasks own no real encoder resources.
        recorder.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
    }
    Require(!Directory.Exists(recorder.BufferDirectory), "Encoder rejection left the temporary buffer behind.");
}

static Segment Add(SegmentBuffer buffer, string name, double start, double end)
{
    var segment = new Segment(Path.Combine(buffer.DirectoryPath, name + ".mp4"), TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end));
    File.WriteAllText(segment.Path, "encoded fixture");
    buffer.Add(segment);
    return segment;
}

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void RequireThrows<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}

sealed class Fixture : IDisposable
{
    private readonly string _parent = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "InstantReplay.Poc.Checks"));
    public string Root { get; }

    public Fixture()
    {
        Root = Path.GetFullPath(Path.Combine(_parent, Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(Root);
    }

    public string Child(string name) => Directory.CreateDirectory(Path.Combine(Root, name)).FullName;

    public void Dispose()
    {
        if (!Root.StartsWith(_parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Fixture cleanup escaped its temporary root.");
        if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
    }
}

sealed class EmptyCapture : ICaptureSource
{
    private readonly Channel<CapturedFrame> _frames = Channel.CreateUnbounded<CapturedFrame>();
    public CaptureClock Clock { get; } = new();
    public ChannelReader<CapturedFrame> Frames => _frames.Reader;
    public TimeSpan StartTimestamp => TimeSpan.Zero;
    public TimeSpan EndTimestamp => TimeSpan.Zero;
    public TimeSpan CurrentTimestamp => Clock.Now;
    public int StopCount { get; private set; }
    public Exception? StartError { get; init; }
    public void Start()
    {
        if (StartError is not null) throw StartError;
        Clock.Start();
    }
    public void Fail(Exception error) => _frames.Writer.TryComplete(error);
    public void Stop() { StopCount++; _frames.Writer.TryComplete(); }
    public void Dispose() => _frames.Writer.TryComplete();
}


