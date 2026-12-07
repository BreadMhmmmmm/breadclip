using System.Reflection;
using InstantReplay.Tray;
using InstantReplay.Poc.Encoding;

internal static class DarkStudioChecks
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static void Require(bool value,string message){if(!value)throw new InvalidDataException(message);}
    internal static async Task RunAsync(RecorderWindow window,string evidence,bool responsiveOnly=false)
    {
        var context=(TrayApplicationContext)typeof(RecorderWindow).GetField("_context",Flags)!.GetValue(window)!;
        context.SetAppearance(AppearancePresets.Themes.Single(theme=>theme.Name=="Breadify").Apply(context.Appearance));
        window.ClientSize=new(1560,1000);await window.PrepareLaunchAsync();
        Require(WindowTheme.NeutralDark&&!WindowTheme.Light,"Midnight was not applied.");
        foreach(var surface in new[]{WindowTheme.Background,WindowTheme.Shell,WindowTheme.Surface,WindowTheme.Raised,WindowTheme.Input})
        {
            Require(Math.Max(surface.R,Math.Max(surface.G,surface.B))-Math.Min(surface.R,Math.Min(surface.G,surface.B))<16,"Dark surface has a strong color cast.");
            Require(WindowTheme.Contrast(WindowTheme.Text,surface)>=4.5,"Dark text contrast is insufficient.");
        }
        Require(ModernSlider.MicrophoneGainColor(70)!=ModernSlider.MicrophoneGainColor(71)&&ModernSlider.MicrophoneGainColor(100)!=ModernSlider.MicrophoneGainColor(101)&&ModernSlider.MicrophoneGainColor(150)!=ModernSlider.MicrophoneGainColor(151),"Microphone gradient is not continuous.");
        var badge=ClipGallery.UnreadBounds(new Rectangle(20,20,160,90));Require(badge.Right-180==badge.Width-badge.Width*3/4,"New pill does not overhang one quarter.");
        Require(RecordingQuality.Balanced.BitrateFor(30)*2==RecordingQuality.Balanced.BitrateFor(60),"FPS bitrate is not scaled.");
        var saved=window.Controls.Find("DashboardSavedClips",true).OfType<ClipGallery>().Single();await saved.PrepareVisibleThumbnailsAsync(true);
        void Capture(string name)
        {
            using var image=new Bitmap(window.ClientSize.Width,window.ClientSize.Height);
            using(var graphics=Graphics.FromImage(image))graphics.CopyFromScreen(window.PointToScreen(Point.Empty),Point.Empty,window.ClientSize);
            image.Save(Path.Combine(evidence,name+".png"));
        }
        Capture("home-new");
        var dock=window.Controls.Find("CaptureToolbar",true).OfType<RecordingToolbar>().Single();
        var previewSwitch=window.Controls.Find("RecordingSwitch",true).OfType<RecordingSwitch>().Single();
        var previewSave=dock.Controls.OfType<Control>().SelectMany(control=>control.Controls.OfType<RoundedButton>()).Single(button=>button.Text=="Save Clip");
        var previewFps=window.Controls.Find("QuickFrameRate",true).OfType<ComboBox>().Single();
        var previewQuality=window.Controls.Find("QuickQuality",true).OfType<ComboBox>().Single();
        var oldSeconds=context.ReplaySeconds;context.SetReplaySeconds(180);previewFps.SelectedItem=60;previewQuality.SelectedItem=RecordingQuality.Balanced;
        previewSwitch.Checked=true;dock.SetRecording(true);previewSave.Enabled=true;previewSave.ActionShortcut="Alt + S";previewSave.ActionDetail="Last 3 minutes";
        foreach(var slider in dock.Controls.OfType<RecordingField>().SelectMany(field=>field.Controls.OfType<RecordingChoiceSlider>()))
        {slider.Controls.OfType<ModernSlider>().Single().Enabled=true;var value=slider.Controls.OfType<SlidingValueLabel>().Single();Require(value.Centered&&value.Font.Size>=18&&value.Font.Bold,"Dock value is not large, centered and bold.");}
        await Task.Delay(230);window.Refresh();
        var shortcutPreview=window.Controls.Find("ChangeReplayShortcut",true).OfType<Button>().Single();var shortcutText=shortcutPreview.Text;shortcutPreview.Text="Alt + S";
        var applyPreview=(Button)typeof(RecorderWindow).GetField("_quickApply",Flags)!.GetValue(window)!;applyPreview.Visible=false;

        previewQuality.Enabled=true;previewQuality.SelectedItem=RecordingQuality.Balanced;previewFps.Enabled=true;previewFps.SelectedItem=60;
        previewSwitch.Checked=true;typeof(RecordingSwitch).GetField("_position",Flags)!.SetValue(previewSwitch,1d);dock.SetRecording(true);
        previewSave.Enabled=true;previewSave.ActionShortcut="Alt + S";previewSave.ActionDetail="Last 3 minutes";shortcutPreview.Text="Alt + S";applyPreview.Visible=false;
        foreach(var field in dock.Controls.OfType<RecordingField>())foreach(var slider in field.Controls.OfType<RecordingChoiceSlider>())
        {
            var input=slider.Controls.OfType<ModernSlider>().Single();input.Enabled=true;typeof(ModernSlider).GetField("_displayValue",Flags)!.SetValue(input,(double)input.Value);
            var value=slider.Controls.OfType<SlidingValueLabel>().Single();typeof(SlidingValueLabel).GetMethod("Settle",Flags)!.Invoke(value,null);
        }
        using(var shot=new Bitmap(dock.Width,dock.Height)){dock.DrawToBitmap(shot,new Rectangle(Point.Empty,shot.Size));shot.Save(Path.Combine(evidence,"actual-dock.png"));}
        using(var source=Image.FromFile(@"C:\Users\ashas\.codex\generated_images\01a0fa08-3217-7153-bd78-e99400d23386\exec-039b86ca-653c-461c-a556-26ac41b38b22.png"))
        using(var actual=Image.FromFile(Path.Combine(evidence,"actual-dock.png")))
        using(var proof=new Bitmap(1832,860))
        {
            using var g=Graphics.FromImage(proof);g.Clear(Color.FromArgb(11,13,16));g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            using var labelFont=new Font(UiFonts.Family,16,FontStyle.Bold);g.DrawString("REFERENCE — approved concept 2",labelFont,Brushes.White,20,4);
            g.DrawImage(source,new Rectangle(0,36,1832,390),new Rectangle(0,0,source.Width,426),GraphicsUnit.Pixel);
            g.DrawString("ACTUAL — functional Bread Clip controls",labelFont,Brushes.White,20,443);
            var height=(int)Math.Round(actual.Height*1832d/actual.Width);g.DrawImage(actual,new Rectangle(0,480,1832,height));
            proof.Save(Path.Combine(evidence,"reference-comparison.png"));
        }
        shortcutPreview.Text=shortcutText;
        previewSwitch.Checked=false;dock.SetRecording(false);previewSave.Enabled=false;context.SetReplaySeconds(oldSeconds);previewFps.SelectedItem=30;

        window.ClientSize=new(2560,1368);await Task.Delay(180);window.Refresh();
        var widgets=window.Controls.Find("DashboardWidgetColumn",true).OfType<DashboardWidgetColumn>().Single();
        Require(widgets.HasOverflow,"Full-screen Specs must be reachable by scrolling.");Capture("home-fullscreen");
        window.ClientSize=new(1094,943);await Task.Delay(180);window.Refresh();
        Require(dock.SettingsBounds.Height<RecordingToolbar.DeckHeight,"Dock did not shrink with the window.");
        Require(window.Controls.Find("DashboardPerformance",true).OfType<DashboardTile>().Single().Height<DashboardTile.SummaryHeight,"System card did not shrink.");
        Require(window.Controls.Find("DashboardAudioDevices",true).OfType<AudioDevicesCard>().Single().Height<AudioDevicesCard.HomeHeight,"Audio card did not shrink.");
        var compactQuality=previewQuality.Parent!;
        foreach(var button in compactQuality.Controls.Find("RecordingPresetChoices",true).Single().Controls.OfType<RoundedButton>())
        {
            Require(button.Bottom<=compactQuality.Height,"Compact quality option is clipped.");
            Require(TextRenderer.MeasureText(button.Text,button.Font,Size.Empty,TextFormatFlags.NoPadding).Width+4<=button.Width,"Compact quality option truncates.");
        }
        Capture("home-1094-responsive");widgets.ScrollTo(10000);await Task.Delay(120);Capture("home-1094-audio");widgets.ScrollTo(0);
        window.ClientSize=new(1060,820);await Task.Delay(150);window.Refresh();Capture("home-minimum-responsive");
        window.ClientSize=new(1560,1000);
        previewSave.Enabled=false;await Task.Delay(400);previewSave.Enabled=true;
        var lastEmission=0d;
        for(var frame=0;frame<7;frame++)
        {
            await Task.Delay(55);
            var amount=(double)typeof(RoundedButton).GetField("_enabledAmount",Flags)!.GetValue(previewSave)!;
            Require(amount>=lastEmission,"Save emission reversed or restarted.");lastEmission=amount;
            using var glow=new Bitmap(previewSave.Width,previewSave.Height);previewSave.DrawToBitmap(glow,new Rectangle(Point.Empty,glow.Size));glow.Save(Path.Combine(evidence,$"save-emission-{frame}.png"));
        }


        async Task CheckBackgroundAsync()
        {
        var homeButton=window.Controls.Find("Sidebar",true).Single().Controls.OfType<Button>().Single(button=>button.Text=="Home");homeButton.PerformClick();await Task.Delay(600);
        await Task.Delay(120);dock.SetRecording(true);
        using var backgroundMotion=new UiMotion();var backgroundTicks=0;backgroundMotion.Start(900,_=>backgroundTicks++);
        window.WindowState=FormWindowState.Minimized;var ticksBefore=backgroundTicks;await Task.Delay(240);
        Require(backgroundTicks-ticksBefore<=5,"Background motion kept the foreground frame rate.");
        Require(!(bool)typeof(UiFrameClock).GetField("_precision",Flags)!.GetValue(UiFrameClock.Current)!,"Background motion retained high-resolution wakeups.");
        backgroundMotion.Stop();
        Require(!((System.Windows.Forms.Timer)typeof(RecordingToolbar).GetField("_borderClock",Flags)!.GetValue(dock)!).Enabled,"Recording border keeps ticking while minimized.");
        window.WindowState=FormWindowState.Normal;window.Activate();dock.SetRecording(false);await Task.Delay(120);
        }
        var quality=window.Controls.Find("QuickQuality",true).OfType<ComboBox>().Single();
        var qualityTile=quality.Parent!;
        qualityTile.Controls.Find("RecordingPresetChoices",true).Single().Controls.OfType<RoundedButton>().Single(button=>button.Text=="High").PerformClick();
        Require(quality.SelectedItem is RecordingQuality.High,"High quality shortcut did not select its validated preset.");
        qualityTile.Controls.Find("RecordingPresetChoices",true).Single().Controls.OfType<RoundedButton>().Single(button=>button.Text=="Balanced").PerformClick();
        Require(quality.SelectedItem is RecordingQuality.Balanced,"Balanced shortcut did not restore selection.");
        qualityTile.Controls.Find("RecordingPresetChoices",true).Single().Controls.OfType<RoundedButton>().Single(button=>button.Text=="Custom").PerformClick();await Task.Delay(520);
        var qualityPopup=(ToolStripDropDown?)typeof(RecordingQualityTile).GetField("_picker",Flags)!.GetValue(qualityTile);
        Require(qualityPopup is{Visible:true},"Custom quality did not open its picker.");
        using(var shot=new Bitmap(qualityPopup!.Width,qualityPopup.Height)){qualityPopup.DrawToBitmap(shot,new Rectangle(Point.Empty,shot.Size));shot.Save(Path.Combine(evidence,"custom-quality.png"));}
        var qhd=qualityPopup.Controls.Find("RecordingQualityQhd",true).OfType<Button>().Single();Require(qhd.Width>=280&&qhd.Height>=50,"Quality option collapsed into an icon-only button.");qhd.PerformClick();
        Require(quality.SelectedItem is RecordingQuality.Qhd,"Custom picker did not select the extra quality.");
        qualityTile.Controls.Find("RecordingPresetChoices",true).Single().Controls.OfType<RoundedButton>().Single(button=>button.Text=="Balanced").PerformClick();
        window.Controls.Find("RecordingResolutionValue",true).OfType<Button>().Single().PerformClick();await Task.Delay(180);
        qualityPopup=(ToolStripDropDown?)typeof(RecordingQualityTile).GetField("_picker",Flags)!.GetValue(qualityTile);
        using(var shot=new Bitmap(qualityPopup!.Width,qualityPopup.Height)){qualityPopup.DrawToBitmap(shot,new Rectangle(Point.Empty,shot.Size));shot.Save(Path.Combine(evidence,"resolution-picker.png"));}
        window.Controls.Find("RecordingResolutionValue",true).OfType<Button>().Single().PerformClick();
        Require(!qualityPopup.Visible,"Clicking the resolution anchor twice reopened the picker.");
        Require(qualityTile.Controls.Find("RecordingPresetChoices",true).Single().Controls.OfType<RoundedButton>().Where(button=>button.Text=="Balanced").All(button=>button.Emphasized&&button.AccentTint is{} tint&&tint.G>tint.R*2),"Quality selection is not green.");
        applyPreview.Visible=true;dock.PerformLayout();
        Require(applyPreview.Height==shortcutPreview.Parent!.Height&&applyPreview.Left>=shortcutPreview.Parent.Right,"Apply does not fit beside shortcut.");
        Require(dock.SettingsBounds.Bottom-dock.Controls.OfType<RecordingEstimate>().Single().Bottom>=16,$"Dock footer is cramped: deck {dock.SettingsBounds}, footer {dock.Controls.OfType<RecordingEstimate>().Single().Bounds}, width {dock.Width}, dpi {dock.DeviceDpi}.");
        Require(RecorderPreferences.LoadFrameRate(Path.Combine(evidence,"missing.json"),new InstantReplay.Poc.Diagnostics.JsonLog(TextWriter.Null))==60&&RecorderPreferences.LoadReplaySeconds(Path.Combine(evidence,"missing.json"),new InstantReplay.Poc.Diagnostics.JsonLog(TextWriter.Null))==180,"New recording defaults regressed.");
        await Task.Delay(240);qualityTile.Controls.Find("RecordingPresetChoices",true).Single().Controls.OfType<RoundedButton>().Single(button=>button.Text=="High").PerformClick();await Task.Delay(220);
        Capture("dock-confirmation");qualityTile.Controls.Find("RecordingPresetChoices",true).Single().Controls.OfType<RoundedButton>().Single(button=>button.Text=="Balanced").PerformClick();applyPreview.Visible=false;
        var display=window.Controls.Find("QuickTarget",true).OfType<ModernComboBox>().Single();display.FinishSelectionTransition();
        context.SetReplaySeconds(120);Require((double)typeof(ModernComboBox).GetField("_selectionProgress",Flags)!.GetValue(display)! ==1,"Unchanged display flashed when duration changed.");context.SetReplaySeconds(oldSeconds);
        Require(previewSwitch.Parent!.Left<=20&&WindowTheme.RecordingBorder.G>WindowTheme.RecordingBorder.R*2&&!previewSave.CaptureAction,"Recording switch, green border or plain Save button regressed.");
        window.ShowCaptureControls();await Task.Delay(400);
        var capture=(Form)typeof(RecorderWindow).GetField("_captureWindow",Flags)!.GetValue(window)!;
        var popped=capture.Controls.Find("CaptureToolbar",true).OfType<RecordingToolbar>().Single();
        Require(popped.Compact&&popped.Height<=capture.ClientSize.Height-30,"Compact control tiles exceed the pop-out.");
        using(var shot=new Bitmap(capture.Width,capture.Height)){capture.DrawToBitmap(shot,new Rectangle(Point.Empty,shot.Size));shot.Save(Path.Combine(evidence,"control-popout.png"));}
        capture.Close();await Task.Delay(400);
        var fpsChoice=window.Controls.Find("QuickFrameRate",true).OfType<ComboBox>().Single();
        var fpsSlider=window.Controls.Find("QuickFrameRateSlider",true).Single().Controls.OfType<ModernSlider>().Single();
        fpsChoice.SelectedItem=60;var highEstimate=window.Controls.Find("ReplaySizeEstimate",true).Single().Text;
        fpsSlider.Value=0;Require(fpsChoice.SelectedItem is int rate&&rate==30,"FPS slider did not apply its choice.");
        Require(window.Controls.Find("ReplaySizeEstimate",true).Single().Text!=highEstimate,"Estimate did not respond to FPS slider.");
        using(var animated=new ModernSlider{SmoothSteps=true,Minimum=0,Maximum=2})
        {animated.Value=2;await Task.Delay(300);animated.Value=0;Require(animated.DisplayValue>0,"Slider thumb jumped instead of gliding.");await Task.Delay(300);Require(Math.Abs(animated.DisplayValue)<.01,"Slider did not settle after background motion.");}
        Require(fpsSlider.ShowNotches,"FPS slider has no notches.");
        var duration=(ComboBox)typeof(RecorderWindow).GetField("_duration",Flags)!.GetValue(window)!;
        var durationSlider=duration.Parent!.Controls.OfType<ModernSlider>().Single();
        Require(durationSlider.ShowNotches&&durationSlider.Maximum==duration.Items.Count-1,"Custom duration is not the final notch.");
        typeof(ModernSlider).GetMethod("SetAt",Flags)!.Invoke(durationSlider,[durationSlider.Width-12]);
        Require(durationSlider.Value<durationSlider.Maximum,"Custom triggered before reaching its endpoint.");
        typeof(ModernSlider).GetMethod("SetAt",Flags)!.Invoke(durationSlider,[durationSlider.Width-8]);await Task.Delay(380);
        Require(Math.Abs(durationSlider.DisplayValue-durationSlider.Maximum)<.01,"Custom thumb failed to reach the endpoint.");
        var popup=(ToolStripDropDown?)typeof(RecorderWindow).GetField("_captureDropdown",Flags)!.GetValue(window);
        Require(popup is{Visible:true},"Custom duration notch did not open its mini window.");
        Capture("custom-duration");popup!.Close();
        window.ClientSize=new(1060,820);await Task.Delay(150);Capture("home-compact");window.ClientSize=new(1560,1000);

        if(responsiveOnly)
        {
            await CheckBackgroundAsync();
            Console.WriteLine("PASS responsive dock/widgets at full, medium and minimum sizes; complete preset labels; soft center emission; dropdowns; background throttling and timer precision release.");return;
        }
        var mark=window.Controls.Find("MarkAllClipsSeen",true).OfType<Button>().Single();Require(mark.Enabled,"Mark as seen is unavailable for unread clips.");
        mark.PerformClick();
        Require(!mark.Enabled&&window.Gallery.Clips.All(clip=>window.Gallery.IsUnread?.Invoke(clip)==false),"Mark as seen left unread clips.");
        using(var restored=new RecorderWindow(context))
            Require(window.Gallery.Clips.All(clip=>restored.Gallery.IsUnread?.Invoke(clip)==false),"Seen state did not persist.");
        Capture("home-seen");
        var toolbar=window.Controls.Find("CaptureToolbar",true).OfType<RecordingToolbar>().Single();
        foreach(var recording in new[]{false,true})
        {
            toolbar.SetRecording(recording);
            using var image=new Bitmap(toolbar.Width,toolbar.Height);
            toolbar.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(Path.Combine(evidence,recording?"dock-recording.png":"dock-off.png"));
        }
        toolbar.SetRecording(false);
        var recordSwitch=window.Controls.Find("RecordingSwitch",true).OfType<RecordingSwitch>().Single();
        recordSwitch.Checked=true;await Task.Delay(250);
        using(var image=new Bitmap(recordSwitch.Width,recordSwitch.Height)){recordSwitch.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(Path.Combine(evidence,"switch-on.png"));}
        recordSwitch.Checked=false;
        var gain=window.Controls.Find("QuickMicrophoneVolume",true).OfType<ModernSlider>().Single();
        foreach(var value in new[]{50,100,190}){gain.Value=value;await Task.Delay(220);using var image=new Bitmap(gain.Width,gain.Height);gain.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(Path.Combine(evidence,"gain-"+value+".png"));}
        gain.Value=100;
        foreach(var preset in AppearancePresets.Themes){context.SetAppearance(preset.Apply(context.Appearance));await Task.Delay(180);window.Refresh();Capture("theme-"+preset.Name.Replace(" ","-"));}
        context.SetAppearance(AppearancePresets.Themes[0].Apply(context.Appearance));
        var motion=window.Controls.OfType<UiTransition>().Single();
        window.OpenClip(window.Gallery.Clips.First());await window.PreviewLoad;await motion.Completion;window.Preview.Pause();
        Capture("editor-collapsed");
        if(!window.InspectorExpanded){window.ToggleInspector();await window.InspectorMotion;}
        Require(window.Editor.ShareAction.Text=="Compress Clip"&&window.Editor.ShareAction.AccentTint==null&&window.Editor.ShareAction.Glyph==AppIcons.ShareBox,"Compress action lacks its label, icon or green accent.");
        foreach(var section in new[]{0,1,2,3}){await window.Editor.ShowSectionAsync(section);Capture("editor-"+section);}
        foreach(var light in AppearancePresets.Themes.Where(preset=>preset.Theme==AppTheme.Light))
        {
            context.SetAppearance(light.Apply(context.Appearance));await Task.Delay(200);window.Refresh();
            Require(WindowTheme.Contrast(WindowTheme.Text,WindowTheme.Surface)>=4.5,"Light text contrast failed.");
            foreach(var section in new[]{0,1,2,3}){await window.Editor.ShowSectionAsync(section);await Task.Delay(100);Capture("light-"+light.Name+"-"+section);}
        }

        context.SetAppearance(AppearancePresets.Themes.Single(theme=>theme.Name=="Night toast").Apply(context.Appearance));
        Require(!WindowTheme.NeutralDark,"Warm theme did not restore its own palette.");
        context.SetAppearance(AppearancePresets.Themes.Single(theme=>theme.Name=="Breadify").Apply(context.Appearance));
        Require(WindowTheme.NeutralDark,"Live theme switching did not restore Midnight.");
        await window.Editor.ShowSectionAsync(0);Capture("editor-restored");
        float mic=.75f,discord=0;
        using(var indicator=new RecordingEdgeTab(()=>mic,()=>discord))
        {
            indicator.Configure(new AppearancePreferences());
            var sample=typeof(RecordingEdgeTab).GetMethod("SampleAudio",Flags)!;
            async Task Fill(){for(var tick=0;tick<12;tick++){sample.Invoke(indicator,null);await Task.Delay(30);}}
            await Fill();
            var micWave=(float[])typeof(RecordingEdgeTab).GetField("_wave",Flags)!.GetValue(indicator)!;
            var discordWave=(float[])typeof(RecordingEdgeTab).GetField("_discordWave",Flags)!.GetValue(indicator)!;
            Require(micWave.Max()>.7&&discordWave.All(level=>level==0),"Mic signal leaked into Discord meter.");
            using(var image=indicator.RenderFrame())image.Save(Path.Combine(evidence,"meter-mic.png"));
            mic=0;discord=.85f;await Fill();
            Require(discordWave.Max()>.8&&micWave[^1]<micWave[0],"Discord meter did not react independently.");
            using(var image=indicator.RenderFrame())image.Save(Path.Combine(evidence,"meter-discord.png"));
            mic=float.NaN;discord=float.PositiveInfinity;await Fill();
            Require(micWave.Concat(discordWave).All(float.IsFinite),"Invalid levels reached the indicator.");
        }
        await CheckBackgroundAsync();
        Console.WriteLine("PASS neutral dark palette/contrast, persisted mark-all-seen, recording border states, green Compress action, live theme switching and isolated mic/Discord meters.");
    }
}
