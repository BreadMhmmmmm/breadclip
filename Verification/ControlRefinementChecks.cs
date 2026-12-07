using System.Reflection;
using InstantReplay.Tray;
using InstantReplay.Poc.Encoding;
internal static class ControlRefinementChecks
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static T Field<T>(object value,string name)=>(T)value.GetType().GetField(name,Flags)!.GetValue(value)!;
    private static void Check(bool value,string message){if(!value)throw new InvalidDataException(message);}
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        var context=Field<TrayApplicationContext>(window,"_context");
        context.SetAppearance(AppearancePresets.Themes.Single(theme=>theme.Name=="Breadify").Apply(context.Appearance));
        window.ClientSize=new(1480,1000);await window.PrepareLaunchAsync();
        void Capture(Control control,string name){using var shot=UiTransition.Snapshot(control,includeVideo:false);shot?.Image.Save(Path.Combine(evidence,name+".png"));}
        var running=ForegroundGameTracker.FindRunning();
        File.WriteAllText(Path.Combine(evidence,"detected-games.json"),System.Text.Json.JsonSerializer.Serialize(running.Select(game=>new{game.Title,game.ExecutablePath})));
        using(var game=System.Diagnostics.Process.GetProcessesByName("forhonor").FirstOrDefault())
            if(game is not null&&game.MainWindowHandle!=0)Check(running.Any(target=>target.Id==game.Id&&target.Title=="For Honor"),"Live For Honor process was not recognized.");
        if(running.Length>0)
        {
            var until=System.Diagnostics.Stopwatch.StartNew();
            while(context.DetectedGame.Length==0&&until.ElapsedMilliseconds<4500)await Task.Delay(50);
            Check(running.Any(target=>target.Title==context.DetectedGame),"Dashboard did not detect a running game while Bread Clip had focus.");
            File.WriteAllText(Path.Combine(evidence,"dashboard-detected-game.txt"),context.DetectedGame);
        }
        var focus=window.Controls.Find("GameFocusToggle",true).OfType<CheckBox>().Single();
        Check(!focus.Checked,"Game focus should start off.");
        focus.Checked=true;
        Check(Field<RoundedButton>(window,"_quickApply").Enabled,"Game focus did not stage a capture-source change.");
        focus.Checked=false;
        if(running.Length>0)
        {
            var display=context.SelectedDisplays.First();
            Check(await context.ApplySettingsAsync(display,context.FrameRate,gameFocus:true)&&context.GameFocus,"Game focus did not select the detected window.");
            Check(await context.ApplySettingsAsync(display,context.FrameRate,gameFocus:false)&&!context.GameFocus,"Game focus did not return to display capture.");
        }

        var quality=window.Controls.Find("QuickQuality",true).OfType<ComboBox>().Single();
        var rail=window.Controls.Find("RecordingPresetChoices",true).OfType<NavigationSidebar>().Single();
        Check(rail.Segmented&&rail.Controls.Count==4,"Preset choices do not share a segmented rail.");
        var apply=Field<RoundedButton>(window,"_quickApply");
        Check(apply.Visible&&!apply.Enabled&&!apply.Emphasized,"Idle Apply must remain visible and neutral.");
        Check(rail.Width<=320*rail.DeviceDpi/96,"Quality rail did not condense.");
        var high=window.Controls.Find("RecordingPresetHigh",true).OfType<RoundedButton>().Single();high.PerformClick();await Task.Delay(320);
        Check(quality.SelectedItem is RecordingQuality.High&&apply.Visible&&apply.Enabled&&apply.Emphasized,"Changed preset did not light the persistent Apply button green.");
        var fps=Field<ComboBox>(window,"_quickFps");var originalFps=context.FrameRate;
        fps.SelectedItem=30;
        var duration=Field<ComboBox>(window,"_duration");duration.SelectedIndex=0;
        Check(quality.SelectedItem is RecordingQuality.High&&fps.SelectedItem is 30&&apply.Enabled,"Changing duration discarded pending quality/FPS.");
        window.ReloadSettings();
        Check(quality.SelectedItem is RecordingQuality.High&&fps.SelectedItem is 30,"Unrelated settings refresh discarded pending recording choices.");
        await context.SetFrameRateAsync(30);window.ReloadSettings();
        Check(fps.SelectedItem is 30&&quality.SelectedItem is RecordingQuality.High,"Applied FPS update discarded independent pending quality.");
        await context.SetFrameRateAsync(originalFps);
        window.Controls.Find("RecordingPresetBalanced",true).OfType<RoundedButton>().Single().PerformClick();await Task.Delay(320);Capture(quality.Parent!,"quality-sliding-rail");
        var shortcut=window.Controls.Find("ChangeReplayShortcut",true).OfType<Button>().Single();var original=context.Shortcut;
        shortcut.PerformClick();await Task.Delay(220);var popup=Field<CaptureOptionsDropdown>(window,"_captureDropdown");
        Check(popup.Visible&&popup.Controls.Find("ReplayShortcutPicker",true).Any(),"Shortcut opened a dialog instead of the shared dropdown.");Capture(popup,"shortcut-dropdown");
        shortcut.PerformClick();Check(!popup.Visible&&context.Shortcut==original,"Shortcut anchor did not toggle closed or changed the binding.");
        var refresh=window.Controls.Find("RefreshAudioDevices",true).OfType<RoundedButton>().Single();refresh.Enabled=true;refresh.PerformClick();
        Check(refresh.IconSpinning,"Audio refresh did not start its turn.");await Task.Delay(180);Capture(refresh,"refresh-turn");await Task.Delay(600);
        Check(!refresh.IconSpinning&&Math.Abs(Field<double>(refresh,"_iconAngle"))<.001,"Refresh did not return to its starting orientation.");
        var cpu=window.Controls.Find("DashboardPerformance",true).OfType<Button>().Single();cpu.PerformClick();
        Check(Field<Form?>(window,"_statsWindow") is null,"Clicking the storage card opened a stats window.");
        var pop=window.Controls.Find("PopOutPerformance",true).OfType<RoundedButton>().Single();pop.PerformClick();await Task.Delay(180);
        var stats=Field<Form?>(window,"_statsWindow");Check(stats is{Visible:true},"Explicit stats popout did not open.");stats!.Close();
        var saved=window.Controls.Find("DashboardSavedClips",true).OfType<ClipGallery>().Single();await saved.PrepareVisibleThumbnailsAsync(true);
        var mark=window.Controls.Find("MarkAllClipsSeen",true).OfType<Button>().Single();Check(mark.Enabled,"Unread fixture has no Mark as seen action.");Capture(saved,"new-before");mark.PerformClick();
        Check(saved.Clips.All(clip=>saved.IsUnread?.Invoke(clip)==false),"Mark all as seen did not commit immediately.");
        Check(Field<Dictionary<string,double>>(saved,"_unreadDismissals").Count>0,"New badges snapped away without an outgoing animation.");await Task.Delay(100);Capture(saved,"new-shrinking");await Task.Delay(300);
        Check(Field<Dictionary<string,double>>(saved,"_unreadDismissals").Count==0,"New badges did not finish shrinking.");Capture(saved,"new-after");
        var motion=window.Controls.OfType<UiTransition>().Single();var toggle=window.Controls.Find("ToggleSidebar",true).OfType<Button>().Single();
        var deck=window.Controls.Find("CaptureToolbar",true).OfType<RecordingToolbar>().Single();var specs=window.Controls.Find("DashboardSpecifications",true).Single();var audio=window.Controls.Find("DashboardAudioDevices",true).Single();
        var heights=new[]{deck.SettingsBounds.Height,cpu.Height,specs.Height,audio.Height};var cardHeight=Field<Rectangle[]>(saved,"_cardLayout").First().Height;
        var sidebar=window.Controls.Find("Sidebar",true).Single();
        async Task WaitForSidebar()
        {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            while((motion.CoversNativeVideo)&&watch.ElapsedMilliseconds<1500)await Task.Delay(12);
        }
        await context.SetRecordingAsync(true);
        await Task.Delay(1100);
        Check(context.IsRecording,"Recording must be active to check the moving dock borders.");
        for(var run=0;run<2;run++)
        {
            var folder=Path.Combine(evidence,"screen-"+run);
            Directory.CreateDirectory(folder);
            var position=window.PointToScreen(Point.Empty);
            var size=window.ClientSize;
            using var frame=new Bitmap(size.Width,size.Height);
            using var graphics=Graphics.FromImage(frame);
            var frames=new List<Bitmap>();
            void Sample()
            {
                graphics.CopyFromScreen(position,Point.Empty,size);
                frames.Add(new Bitmap(frame));
            }
            Sample();
            toggle.PerformClick();
            for(var index=0;index<24;index++){await Task.Delay(20);Sample();}
            await WaitForSidebar();
            Sample();
            for(var index=0;index<frames.Count;index++)
            {using var image=frames[index];image.Save(Path.Combine(folder,$"{index:00}.png"));}
            Check(heights.SequenceEqual(new[]{deck.SettingsBounds.Height,cpu.Height,specs.Height,audio.Height}),"Sidebar changed control height.");
            Check(cardHeight==Field<Rectangle[]>(saved,"_cardLayout").First().Height,"Sidebar changed clip row height.");
        }
        Check(context.IsRecording,"Dock animation interrupted recording.");
        await context.SetRecordingAsync(false);
        Capture(window,"home-refined");window.ClientSize=new(1094,943);await Task.Delay(160);
        foreach(var button in rail.Controls.OfType<RoundedButton>())Check(TextRenderer.MeasureText(button.Text,button.Font,Size.Empty,TextFormatFlags.NoPadding).Width<=button.Width,"Small-window preset label truncates.");
        Capture(window,"home-refined-small");
        var compactDockHeight=deck.Height;
        toggle.PerformClick();
        await WaitForSidebar();
        Check(deck.Height==compactDockHeight,"Sidebar crossing the dock breakpoint changed its height.");
        toggle.PerformClick();
        await WaitForSidebar();
        window.ClientSize=new(1480,1000);await Task.Delay(100);
        window.OpenClip(window.Gallery.Clips.First());await window.PreviewLoad;await motion.Completion;window.Preview.Pause();
        for(var run=0;run<2;run++)
        {
            if(window.InspectorExpanded){window.ToggleInspector();await window.InspectorMotion;}
            var frames=0;
            void Frame(object? sender,EventArgs args)
            {
                if(motion.Kind!=NavigationMotion.Inspector||frames>=8)return;var cover=Field<object>(motion,"_cover");using var frame=(TransitionSurface)cover.GetType().GetMethod("CaptureSurface",Flags)!.Invoke(cover,[false])!;frame.Image.Save(Path.Combine(evidence,$"pane-opening-{run}-{frames++}.png"));
            }
            motion.FramePresented+=Frame;window.ToggleInspector();await window.InspectorMotion;motion.FramePresented-=Frame;
            Check(window.InspectorExpanded,"Pane opening did not settle expanded.");await Task.Delay(100);Capture(window.Editor,"pane-open-native");
            var closingFrames=0;
            void Closing(object? sender,EventArgs args)
            {
                if(motion.Kind!=NavigationMotion.Inspector)return;
                var cover=Field<object>(motion,"_cover");var progress=Field<double>(cover,"_progress");
                if(progress<.65)return;
                using var frame=(TransitionSurface)cover.GetType().GetMethod("CaptureSurface",Flags)!.Invoke(cover,[false])!;
                frame.Image.Save(Path.Combine(evidence,$"pane-closing-{run}-{closingFrames++}.png"));
            }
            motion.FramePresented+=Closing;window.ToggleInspector();await window.InspectorMotion;motion.FramePresented-=Closing;
            Capture(window.Editor,"pane-collapsed-native");
        }
        await VerifyOccludedCaptureAsync(evidence);
        Console.WriteLine("PASS game interval attribution, sliding dock selection, shortcut dropdown, utility-only popout, refresh turn, shrinking New tags, fixed-height sidebar and pane title backgrounds.");
    }
    private static async Task VerifyOccludedCaptureAsync(string evidence)
    {
        using var game=new Form{Text="Window capture fixture",ClientSize=new(640,360),
            StartPosition=FormStartPosition.CenterScreen,BackColor=Color.MediumSeaGreen,TopMost=true};
        using var cover=new Form{Text="Foreground cover fixture",ClientSize=new(700,440),
            StartPosition=FormStartPosition.CenterScreen,BackColor=Color.DarkRed,TopMost=true};
        using var repaint=new System.Windows.Forms.Timer{Interval=45};
        repaint.Tick+=(_,_)=>game.BackColor=game.BackColor==Color.MediumSeaGreen?Color.MediumAquamarine:Color.MediumSeaGreen;
        game.Show();
        await Task.Delay(180);
        var display=InstantReplay.Poc.RollingSession.AvailableDisplays().First();
        var log=new InstantReplay.Poc.Diagnostics.JsonLog(TextWriter.Null);
        await using var session=await InstantReplay.Poc.RollingSession.StartAsync(display,Path.Combine(evidence,"WindowCapture"),log,
            frameRate:30,gameWindow:game.Handle);
        repaint.Start();
        cover.Show();
        cover.Activate();
        await Task.Delay(2700);
        Check(session.GameWindow==game.Handle&&!session.Failure.IsFaulted,"Window capture failed when covered.");
        var saved=await session.SaveAsync(TimeSpan.FromSeconds(2));
        var metadata=InstantReplay.Poc.Diagnostics.ClipMediaAnalysis.ReadMetadata(saved.Path,CancellationToken.None);
        Check(metadata.Width<display.Width && metadata.Duration.TotalSeconds>1,"Occluded window replay did not contain window-sized video.");
    }

}
