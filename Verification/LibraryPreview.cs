using InstantReplay.Tray;

// Isolated, time-bounded native window for visual and keyboard verification.
internal static class LibraryPreview
{
    internal static Task RunAsync(string sourceDirectory, string evidence, string page = "home")
    {
        var compressionEdit = page == "compression-edit";
        if (compressionEdit) page = "editor-tools";
        var activationCheck = page == "window-activation";
        if (activationCheck) page = "gaming-mode";
        if (page != "gaming-mode" && page is not ("sidebar-badge" or "editor-rail" or "editor-on-video" or "editor-gestures" or "share-sheet" or "pane-motion" or "menu-motion" or "track-motion" or "text-blur" or "settings-board" or "customisation-board" or "monitor-move" or "dock-layout" or "window-resize" or "window-drag" or "resilience" or "theme-matrix" or "compression-drag-recording" or "compression-drag" or "copy-dock" or "trim-duration" or "saved-proportions" or "compression-close" or "splash-redesign" or "storage-dashboard" or "widget-scroll-edge" or "home-customisation" or "home-customisation-active" or "unified-capture" or "motion-interactions" or "motion-refinement" or "update-popup" or "exit-motion" or "recording-dock" or "control-refinement" or "dark-studio" or "responsive-dock" or "polish-visual" or "pane-visual" or "editor-cards" or "selection-resize" or "navigation-routes" or "navigation-polish" or "trim-polish" or "editor-polish" or "microphone-meter" or "dock-recording" or "microphone-pane" or "editor-controls" or "editor-hierarchy" or "surface-refresh" or "scroll-splash" or "pixel-welcome" or "customisation-polish" or "home-studio" or "drag-pointer" or "motion-share" or "editor-refinement-layout" or "editor-refinement" or "mixer-polish" or "interaction-display" or "interaction-polish" or "interaction-baseline" or "guided-editor" or "library-motion" or "library-polish" or "scrub-cycle" or "visual-cleanup" or "editor-usability" or "resize-polish" or "workspace" or "share-form" or "dropdowns" or "focus-design" or "timeline-tools" or "creator-tools" or "home" or "compact" or "clips" or "editor" or "editor-tools" or "motion" or "motion-compact" or "motion-wide-load" or "motion-wide" or "motion-load" or "paint" or "polish" or "library" or "sidebar" or "sidebar-load" or "home-sidebar-responsive" or "home-sidebar-motion" or "sidebar-card-motion" or "cold-sidebar" or "cold-pages" or "customisation" or "arrangement")) throw new ArgumentException("Choose a supported library preview/check mode.", nameof(page));
        if (Directory.Exists(evidence)) throw new IOException("Choose a new evidence directory.");
        var clips = Path.Combine(evidence, "Clips"); Directory.CreateDirectory(clips);
        foreach (var source in Directory.EnumerateFiles(sourceDirectory, "*.mp4").OrderByDescending(File.GetLastWriteTime).Take(page is "library" or "library-motion" ? 96 : page=="navigation-polish"?12:8))
        {
            var target=Path.Combine(clips,Path.GetFileName(source));File.Copy(source,target);
            var notes=ClipNotes.Read(source);if(notes.Game.Length>0||notes.Markers?.Count>0)notes.Write(target);
        }
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Exception? failure = null;
            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                // Isolated UI checks must not intercept the running recorder's Alt+S.
                var qhdDisplay = page == "home-sidebar-responsive"
                    ? InstantReplay.Poc.Platform.Displays.Enumerate().FirstOrDefault(display => display.Width >= 2560 && display.Height >= 1440)
                    : null;
                RecorderPreferences.Save(Path.Combine(evidence,"settings.json"), qhdDisplay is null ? 30 : 120,
                    quality: qhdDisplay is null ? null : InstantReplay.Poc.Encoding.RecordingQuality.Qhd,
                    displayName: qhdDisplay?.Name, shortcut:new InstantReplay.Poc.Platform.ReplayShortcut(0x87,7));
                if (page is "copy-dock" or "compression-close" or "trim-polish") File.WriteAllText(Path.Combine(evidence, "updates-disabled"), "");
                using var context = new TrayApplicationContext(Path.GetFullPath(evidence), enableEdgeTab: false, startRecording: page != "gaming-mode" && page is not ("sidebar-badge" or "editor-rail" or "editor-on-video" or "editor-gestures" or "share-sheet" or "pane-motion" or "menu-motion" or "track-motion" or "text-blur" or "settings-board" or "customisation-board" or "monitor-move" or "dock-layout" or "window-resize" or "window-drag" or "resilience" or "theme-matrix" or "compression-drag-recording" or "compression-drag" or "copy-dock" or "trim-duration" or "saved-proportions" or "compression-close" or "splash-redesign" or "storage-dashboard" or "widget-scroll-edge" or "home-customisation" or "home-customisation-active" or "unified-capture" or "motion-interactions" or "motion-refinement" or "update-popup" or "exit-motion" or "recording-dock" or "control-refinement" or "dark-studio" or "responsive-dock" or "polish-visual" or "pane-visual" or "editor-cards" or "selection-resize" or "navigation-routes" or "navigation-polish" or "trim-polish" or "editor-polish" or "microphone-meter" or "dock-recording" or "microphone-pane" or "editor-controls" or "editor-hierarchy" or "surface-refresh" or "scroll-splash" or "pixel-welcome" or "customisation-polish" or "settings-game" or "home-studio" or "drag-pointer" or "motion-share" or "editor-refinement-layout" or "editor-refinement" or "mixer-polish" or "customisation" or "arrangement" or "interaction-polish" or "interaction-baseline" or "guided-editor" or "library-motion" or "library-polish" or "scrub-cycle" or "visual-cleanup" or "editor-usability" or "resize-polish" or "workspace" or "share-form" or "dropdowns" or "focus-design" or "timeline-tools" or "creator-tools" or "editor-tools" or "sidebar" or "sidebar-load" or "home-sidebar-responsive" or "home-sidebar-motion" or "sidebar-card-motion" or "motion-load" or "motion-wide-load"));
                context.ShowWindow();
                var window = Application.OpenForms.OfType<RecorderWindow>().Single();
                window.Text = "Bread Clip — design check";
                // Timing an occluded WPF cover measures Windows' background
                // throttling. Keep this owned fixture visible, as the cold proof does.
                if(page.StartsWith("motion",StringComparison.Ordinal) || page is "editor-rail" or "editor-on-video" or "editor-gestures" or "share-sheet" or "pane-motion" or "menu-motion" or "track-motion" or "text-blur" or "settings-board" or "customisation-board" or "monitor-move" or "dock-layout" or "window-resize" or "window-drag" or "resilience" or "theme-matrix" or "compression-drag-recording" or "compression-drag" or "copy-dock" or "trim-duration" or "saved-proportions" or "compression-close" or "splash-redesign" or "storage-dashboard" or "widget-scroll-edge" or "home-customisation" or "home-customisation-active" or "unified-capture" or "motion-interactions" or "motion-refinement" or "update-popup" or "exit-motion" or "recording-dock" or "control-refinement" or "dark-studio" or "responsive-dock" or "polish-visual" or "pane-visual" or "editor-cards" or "selection-resize" or "navigation-routes" or "navigation-polish" or "trim-polish" or "editor-polish" or "microphone-meter" or "dock-recording" or "microphone-pane" or "editor-controls" or "editor-hierarchy" or "surface-refresh" or "scroll-splash" or "pixel-welcome" or "customisation-polish" or "settings-game" or "home-studio" or "drag-pointer" or "motion-share" or "editor-refinement-layout" or "editor-refinement" or "mixer-polish" or "interaction-display" or "interaction-polish" or "interaction-baseline" or "guided-editor" or "library-motion" or "library-polish" or "scrub-cycle" or "visual-cleanup" or "editor-usability" or "resize-polish" or "workspace" or "share-form" or "dropdowns" or "focus-design" or "timeline-tools" or "creator-tools" or "library" or "editor-tools" or "sidebar" or "sidebar-load" or "home-sidebar-responsive" or "home-sidebar-motion" or "cold-sidebar" or "cold-pages")window.TopMost=true;
                var area = Screen.PrimaryScreen!.WorkingArea;
                // Apply the requested fixture bounds only after clearing a
                // restored maximized state; otherwise ClientSize-based DPI and
                // sidebar checks exercise the maximized shell instead.
                window.WindowState = FormWindowState.Normal;
                var compact = page is "compact" or "motion-compact" or "paint";
                window.Bounds = new Rectangle(area.Left + 30, area.Top + 30, Math.Min(compact ? 1060 : 1560, area.Width - 60), Math.Min(compact ? 1000 : 900, area.Height - 60));
                if (page is "motion-wide" or "motion-wide-load") window.WindowState = FormWindowState.Maximized;
                window.BeginInvoke(async () =>
                {
                    try
                    {
                        window.Hide(); window.Show(); window.Activate();
                        await window.RefreshClipsAsync();
                        if (activationCheck) { await WindowActivationChecks.RunAsync(context, window); await context.ExitAsync(); return; }
                        if(page=="compression-drag-recording"){await CompressionDragChecks.RunAsync(window,evidence,recording:true);await context.ExitAsync();return;}
                        if(page=="compression-drag"){await CompressionDragChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="editor-on-video"){await EditorOnVideoChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="editor-gestures"){await EditorGestureChecks.RunAsync(window,evidence);await context.ExitAsync();return;}if(page=="text-blur"){await EditorGestureChecks.AwakeAsync(window,()=>TextBlurChecks.RunAsync(window,evidence));await context.ExitAsync();return;}if(page=="track-motion"){await EditorGestureChecks.AwakeAsync(window,()=>TrackMotionChecks.RunAsync(window,evidence));await context.ExitAsync();return;}if(page=="menu-motion"){await EditorGestureChecks.AwakeAsync(window,()=>MenuMotionChecks.RunAsync(window,evidence));await context.ExitAsync();return;}if(page=="pane-motion"){await EditorGestureChecks.AwakeAsync(window,()=>PaneMotionChecks.RunAsync(window,evidence));await context.ExitAsync();return;}if(page=="share-sheet"){await EditorGestureChecks.AwakeAsync(window,()=>ShareSheetChecks.RunAsync(window,evidence));await context.ExitAsync();return;}
                        if(page=="editor-rail"){await EditorRailChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="settings-board"){await SettingsBoardChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="theme-matrix"){await ThemeMatrixChecks.RunAsync(context,window,evidence);await context.ExitAsync();return;}
                        if(page=="dock-layout"){await DockLayoutChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="window-drag"){await EditorGestureChecks.AwakeAsync(window,()=>WindowDragChecks.RunAsync(window,evidence));await context.ExitAsync();return;}if(page=="window-resize"){await WindowResizeChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="resilience"){await ResilienceChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="monitor-move"){await MonitorMoveChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="customisation-board"){await CustomisationBoardChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="copy-dock"){await CopyDockChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="trim-duration"){await TrimDurationChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="saved-proportions"){await SavedPreviewProportionChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="compression-close"){await CompressionCloseChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="splash-redesign"){await SplashRedesignChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="storage-dashboard"){await StorageDashboardChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="gaming-mode"){await GamingModeChecks.RunAsync(context,window,evidence);await context.ExitAsync();return;}
                        if(page=="home-customisation-active"){await HomeCustomisationChecks.RecordingAsync(context,window,evidence);await context.ExitAsync();return;}
                        if(page=="home-customisation"){await HomeCustomisationChecks.RunAsync(context,window,evidence);await context.ExitAsync();return;}
                        if(page=="widget-scroll-edge"){await StorageDashboardChecks.RunScrollEdgeAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="unified-capture"){await UnifiedCaptureChecks.RunAsync(context,window,evidence);await context.ExitAsync();return;}
                        if(page=="dock-recording"){await DockRecordingChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="motion-interactions"){await MotionRefinementChecks.RunAsync(window,evidence,verifyHandoff:false);await context.ExitAsync();return;}
                        if(page=="motion-refinement"){await MotionRefinementChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="update-popup"){await UpdatePopupChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="recording-dock"){await RecordingDockRedesignChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="control-refinement"){await ControlRefinementChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="exit-motion"){await ExitMotionChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="responsive-dock"){await DarkStudioChecks.RunAsync(window,evidence,responsiveOnly:true);await context.ExitAsync();return;}
                        if(page=="dark-studio"){await DarkStudioChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="polish-visual"){await NavigationVisualChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="pane-visual")
                        {
                            window.OpenClip(window.Gallery.Clips.First());await window.PreviewLoad;
                            await window.Controls.OfType<UiTransition>().Single().Completion;
                            await PaneVisualChecks.RunAsync(window,evidence);await context.ExitAsync();return;
                        }
                        if(page=="editor-cards")
                        {
                            window.OpenClip(window.Gallery.Clips.First());await window.PreviewLoad;
                            await window.Controls.OfType<UiTransition>().Single().Completion;
                            await EditorCardMotionChecks.RunAsync(window,evidence);await context.ExitAsync();return;
                        }
                        if(page=="selection-resize"){await SelectionResizeChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="navigation-polish"){await NavigationPolishChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="navigation-routes"){await NavigationMotionChecks.RunPageRoutesAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="trim-polish"){await TrimPolishChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="editor-polish"){await EditorPolishChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="microphone-meter"){await MicrophonePaneChecks.RunAsync(window,evidence,meterOnly:true);await context.ExitAsync();return;}
                        if(page=="microphone-pane"){await MicrophonePaneChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="editor-controls"){await EditorControlsChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="editor-hierarchy"){await EditorHierarchyChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="surface-refresh"){await SurfaceRefreshChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="scroll-splash"){await ScrollSplashChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="pixel-welcome"){await PixelWelcomeChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="customisation-polish"){await CustomisationPolishChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="settings-game"){await SettingsGameChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="home-studio"){await HomeStudioChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="drag-pointer"){await EditorRefinementChecks.RunAsync(context,window,evidence,transferOnly:true);await context.ExitAsync();return;}
                        if(page=="motion-share"){await MotionShareChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page is "editor-refinement" or "editor-refinement-layout")
                        {await EditorRefinementChecks.RunAsync(context,window,evidence,pointerInput:page!="editor-refinement-layout");await context.ExitAsync();return;}
                        if(page=="mixer-polish")
                        {await MixerTimelineChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="interaction-display")
                        {await NavigationProof.RunAsync(context,window,evidence);await context.ExitAsync();return;}
                        if(page is "interaction-polish" or "interaction-baseline")
                        {await InteractionPolishChecks.RunAsync(window,evidence,page=="interaction-baseline");await context.ExitAsync();return;}
                        if(page=="guided-editor")
                        {await GuidedEditorChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="library-motion")
                        {await LibraryMotionChecks.RunAsync(context,window,evidence);await context.ExitAsync();return;}
                        if(page=="library-polish")
                        {await LibraryPolishChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="scrub-cycle")
                        {await EditorScrubRangeChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="visual-cleanup")
                        {await VisualCleanupChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="editor-usability")
                        {await EditorUsabilityChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="resize-polish")
                        {await EditorResizeChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="workspace")
                        {await EditorWorkspaceChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="share-form")
                        {await ShareFormChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="dropdowns")
                        {await DropdownChecks.RunAsync(window,evidence);await context.ExitAsync();return;}
                        if(page=="focus-design")
                        {await FocusStudioVisual.CaptureAsync(window,evidence);await context.ExitAsync();return;}
                        if (page == "timeline-tools")
                        { await EditorTimelineChecks.RunAsync(window,evidence); await context.ExitAsync(); return; }
                        if (page == "creator-tools")
                        { await CreatorEditorChecks.RunAsync(window, evidence); await context.ExitAsync(); return; }
                        if (page == "editor-tools")
                        {
                            if (compressionEdit) await EditorRecoveryChecks.CompressionAfterEditAsync(window, window.Gallery.Clips.First(), evidence);
                            else await EditorToolsChecks.RunAsync(window, evidence);
                            await context.ExitAsync(); return;
                        }
                        if (page.StartsWith("cold-", StringComparison.Ordinal))
                        {
                            await ColdTransitionProof.RunAsync(context, window, evidence, page == "cold-sidebar");
                            await context.ExitAsync(); return;
                        }
                        if (page is "sidebar" or "sidebar-load")
                        {
                            await SidebarMotionChecks.RunAsync(context, window, evidence, strictPacing: page != "sidebar-load");
                            await context.ExitAsync(); return;
                        }
                        if (page == "sidebar-badge") { await SidebarMotionChecks.RunBadgeAsync(window, evidence); await context.ExitAsync(); return; }
                        if (page == "sidebar-card-motion")
                        { await SidebarMotionChecks.RunClipMotionAsync(window, evidence); await context.ExitAsync(); return; }
                        if(page is "home-sidebar-responsive" or "home-sidebar-motion")
                        { await SidebarMotionChecks.RunHomeResponsiveAsync(window,evidence,motionOnly:page=="home-sidebar-motion"); await context.ExitAsync(); return; }
                        if (page == "library")
                        {
                            await LibrarySelectionChecks.RunAsync(window, evidence);
                            await context.ExitAsync(); return;
                        }
                        if (page == "paint")
                        {
                            await Task.Delay(400);
                            ControlPaintChecks.Run(window);
                            var toolbar = (RecordingToolbar)window.Controls.Find("CaptureToolbar", true).Single();
                            using (var bitmap = new Bitmap(toolbar.Width, toolbar.Height))
                            { toolbar.DrawToBitmap(bitmap, toolbar.ClientRectangle); bitmap.Save(Path.Combine(evidence, "toolbar.png")); }
                            foreach (var scale in new[] { 1f, 1.25f, 1.5f, 2f })
                            {
                                using var image = new Bitmap((int)Math.Ceiling(toolbar.Width * scale), (int)Math.Ceiling(toolbar.Height * scale));
                                using var graphics = Graphics.FromImage(image);
                                graphics.Clear(WindowTheme.Background); graphics.ScaleTransform(scale, scale); toolbar.PaintSurface(graphics);
                                image.Save(Path.Combine(evidence, $"surface-{scale:0.##}.png"));
                            }
                            Console.WriteLine("PASS native toolbar painting checks and surface captures at 1x/1.25x/1.5x/2x render scale.");
                            await context.ExitAsync(); return;
                        }
                        if (page.StartsWith("motion", StringComparison.Ordinal) || page == "polish")
                        {
                            if(page == "polish") { await DashboardInteractionChecks.CheckSlidingSwitchAsync(window); await UiPolishChecks.RunAsync(window); await DashboardInteractionChecks.RunAsync(context, window); } else await NavigationMotionChecks.RunAsync(window, evidence, strictPacing: !page.EndsWith("-load", StringComparison.Ordinal));
                            if (page == "motion") await NavigationProof.RunAsync(context, window, evidence);
                            await context.ExitAsync(); return;
                        }
                        if (page == "customisation")
                            window.Controls.Find("Sidebar", true).Single().Controls.OfType<Button>().Single(button => button.Text == "Customisation").PerformClick();
                        else if (page == "arrangement") window.Controls.Find("ArrangeHomeLayout", true).OfType<Button>().Single().PerformClick();
                        else if (page == "clips")
                            window.Controls.Find("Sidebar", true).Single().Controls.OfType<Button>().Single(button => button.Text == "Clips").PerformClick();
                        else if (page == "editor")
                        {
                            window.OpenClip(window.Gallery.Clips.FirstOrDefault(clip => clip.Name == "separate-sources.mp4") ?? window.Gallery.Clips.First());
                            await window.PreviewLoad;
                        }
                        await Task.Delay(400); Console.WriteLine($"Native preview ready: {page}");
                    }
                    catch (Exception error)
                    {
                        failure = error;
                        if (page == "copy-dock") Console.Error.WriteLine(error);

                        try { await context.ExitAsync(); }
                        catch (Exception cleanup) { failure = new AggregateException(error, cleanup); }
                    }
                });
                using var timer = new System.Windows.Forms.Timer { Interval = 1000 };
                var until = DateTime.UtcNow.AddMinutes(10);
                timer.Tick += async (_, _) =>
                {
                    if (DateTime.UtcNow < until && !File.Exists(Path.Combine(evidence, "stop"))) return;
                    timer.Stop(); await context.ExitAsync();
                };
                timer.Start(); Application.Run(context);
            }
            catch (Exception error) { failure = error; }
            finally
            {
                // Dispose the context/timer and WPF thread-owned windows before
                // waking Main; otherwise process-exit hooks can race stale HWNDs.
                try { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
                catch (Exception cleanup) { failure = failure is null ? cleanup : new AggregateException(failure, cleanup); }
            }
            if (failure is null) done.TrySetResult(); else done.TrySetException(failure);
        }) { IsBackground = true, Name = "Library visual check" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return done.Task;
    }
}
