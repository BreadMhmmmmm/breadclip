using System.Reflection;
using InstantReplay.Tray;
using InstantReplay.Poc.Encoding;
internal static class RecordingDockRedesignChecks
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static T Field<T>(object value,string name)=>(T)value.GetType().GetField(name,Flags)!.GetValue(value)!;
    private static void Check(bool condition,string message){if(!condition)throw new InvalidDataException(message);}
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        var context=Field<TrayApplicationContext>(window,"_context");
        context.SetAppearance(AppearancePresets.Themes.Single(theme=>theme.Name=="Breadify").Apply(context.Appearance));
        window.ClientSize=new(1690,883);await window.PrepareLaunchAsync();
        await context.ApplySettingsAsync(context.AvailableDisplays().First(),60,quality:RecordingQuality.Balanced);
        context.SetReplaySeconds(120);await Task.Delay(350);
        var deck=Field<RecordingToolbar>(window,"_recordingToolbar");
        var dial=window.Controls.Find("ReplayDurationDial",true).OfType<RecordingDurationDial>().Single();
        var minus=window.Controls.Find("ReplayLengthDecrease",true).OfType<RoundedButton>().Single();
        var plus=window.Controls.Find("ReplayLengthIncrease",true).OfType<RoundedButton>().Single();
        var value=window.Controls.Find("ReplayLengthValue",true).OfType<SlidingValueLabel>().Single();
        Check(TextRenderer.MeasureText("1:00",value.Font,Size.Empty,TextFormatFlags.NoPadding).Width==TextRenderer.MeasureText("8:00",value.Font,Size.Empty,TextFormatFlags.NoPadding).Width,"Dial numerals are not tabular.");
        var quality=window.Controls.Find("QuickQuality",true).OfType<ComboBox>().Single();
        var fps=Field<ComboBox>(window,"_quickFps");
        void Capture(Control control,string name){using var shot=UiTransition.Snapshot(control,includeVideo:false);shot?.Image.Save(Path.Combine(evidence,name+".png"));}
        var originalAppearance = context.Appearance;
        context.SetAppearance(AppearancePresets.Themes.Single(theme => theme.Name == "Daylight").Apply(originalAppearance));
        await Task.Delay(220);
        Capture(deck,"dock-light-refined");
        context.SetAppearance(originalAppearance);
        await Task.Delay(220);
        minus.PerformClick();Check(context.ReplaySeconds==60,"Minus did not update the backend duration.");
        minus.PerformClick();Check(context.ReplaySeconds==30&&minus.Enabled,"Minimum duration boundary is not disabled.");
        foreach(var seconds in new[]{60,120,180,240,300}){plus.PerformClick();Check(context.ReplaySeconds==seconds,"Plus skipped a supported duration.");}
        plus.PerformClick();await Task.Delay(520);
        var popup=Field<CaptureOptionsDropdown>(window,"_captureDropdown");
        Check(popup.Visible&&popup.AnchorControl==dial,"Custom duration did not open from the dial.");Capture(popup,"custom-duration");
        dial.Step(-1);
        Check(!popup.Visible&&context.ReplaySeconds==300,"Stepping back from Custom must select five minutes and dismiss the popup.");
        dial.Step(1);await Task.Delay(540);
        popup=Field<CaptureOptionsDropdown>(window,"_captureDropdown");
        var custom=popup.Controls.Find("CustomReplayDuration",true).OfType<ReplayDurationPanel>().Single();
        var minuteWheel=Field<DurationWheel>(custom,"_minutes");
        var wheelInitial=minuteWheel.Value;
        typeof(DurationWheel).GetMethod("OnMouseWheel",Flags)!.Invoke(minuteWheel,[new MouseEventArgs(MouseButtons.None,0,0,0,120)]);
        Check(minuteWheel.Value==wheelInitial-1,"Mouse wheel did not advance one minute stop.");
        minuteWheel.Value=1;Field<DurationWheel>(custom,"_seconds").Value=35;
        Check(value.Text=="Custom"&&context.ReplaySeconds==300,"Custom wheel must keep the dial label and preserve the saved duration until applied.");
        var buttons=new List<Button>();void FindButtons(Control root){foreach(Control child in root.Controls){if(child is Button button)buttons.Add(button);FindButtons(child);}}FindButtons(custom);
        buttons.Single(button=>button.Text=="Set duration").PerformClick();await Task.Delay(300);
        Check(context.ReplaySeconds==95&&!popup.Visible,"Custom dialog did not commit duration to the recorder.");
        context.SetReplaySeconds(95);await Task.Delay(300);Check(value.Text=="Custom","The saved custom stop should show Custom.");
        foreach(var seconds in new[]{1,3600,86400})
        {context.SetReplaySeconds(seconds);await Task.Delay(300);Check(value.Text=="Custom","Custom duration bounds/time formatting failed.");}
        context.SetReplaySeconds(120);quality.SelectedItem=RecordingQuality.High;fps.SelectedItem=120;
        plus.PerformClick();Check(context.ReplaySeconds==180&&quality.SelectedItem is RecordingQuality.High&&fps.SelectedItem is 120,"Dial discarded pending recording choices.");
        var previousEstimate=Field<Label>(window,"_saveEstimate").Text;fps.SelectedItem=240;
        Check(Field<Label>(window,"_saveEstimate").Text!=previousEstimate,"FPS size estimate did not update.");
        quality.SelectedItem=RecordingQuality.Balanced;fps.SelectedItem=60;context.SetReplaySeconds(120);
        for(var i=0;i<8;i++){plus.PerformClick();await Task.Delay(22);minus.PerformClick();await Task.Delay(22);}
        await Task.Delay(340);Check(value.Text=="2:00"&&context.ReplaySeconds==120,"Rapid dial inputs did not settle to the latest selection.");
        // Actual pointer dragging must commit a supported duration, not an arbitrary angle.
        var ring=dial.RingBounds;var down=new MouseEventArgs(MouseButtons.Left,1,(int)ring.Right,(int)(ring.Top+ring.Height/2),0);
        typeof(RecordingDurationDial).GetMethod("OnMouseDown",Flags)!.Invoke(dial,[down]);
        typeof(RecordingDurationDial).GetMethod("OnMouseUp",Flags)!.Invoke(dial,[down]);
        Check(new[]{30,60,120,180,240,300}.Contains(context.ReplaySeconds),"Dial dragging selected an unsupported duration.");
        typeof(RecordingDurationDial).GetMethod("OnKeyDown",Flags)!.Invoke(dial,[new KeyEventArgs(Keys.Home)]);
        Check(context.ReplaySeconds==30,"Dial Home key did not reach the minimum.");
        context.SetReplaySeconds(120);await Task.Delay(350);Capture(window,"home-off");
        // Exercise the real recorder in this isolated fixture; never touch the user's recorder.
        await context.SetRecordingAsync(true);await Task.Delay(3200);
        Check(context.IsRecording,"Isolated recording did not start.");fps.SelectedItem=240;await Task.Delay(350);
        plus.PerformClick();minus.PerformClick();await Task.Delay(350);
        Check(context.IsRecording&&context.ReplaySeconds==120,"Dial changes interrupted recording.");
        Capture(window,"home-reference");Capture(deck,"dock-reference");
        var sidebarToggle=window.Controls.Find("ToggleSidebar",true).OfType<Button>().Single();
        var beforeResize=deck.Width;
        sidebarToggle.PerformClick();
        await Task.Delay(450);
        Check(context.IsRecording&&deck.Width!=beforeResize,"Live Home resize interrupted recording or failed to settle.");
        sidebarToggle.PerformClick();
        await Task.Delay(450);
        Check(deck.Width==beforeResize&&context.IsRecording,"Live Home resize failed to reverse while recording.");
        plus.PerformClick();Check(value.SlideDirection==1,"Increasing duration did not slide forward.");
        var start=dial.DisplayPosition;var previous=start;
        for(var frame=0;frame<12;frame++)
        {
            await Task.Delay(20);var position=dial.DisplayPosition;
            Check(position>=previous-.0001&&position<=1,"Dial sweep overshot or ran backwards.");
            Capture(dial,"dial-motion-"+frame.ToString("00"));previous=position;
        }
        Check(!UiMotion.Enabled||previous>start,"Dial arc did not animate.");
        minus.PerformClick();Check(value.SlideDirection==-1,"Decreasing duration did not reverse text motion.");await Task.Delay(320);
        foreach(var size in new[]{new System.Drawing.Size(1094,943),new System.Drawing.Size(900,850),new System.Drawing.Size(1690,883),new System.Drawing.Size(1960,900)})
        {
            window.ClientSize=size;await Task.Delay(200);
            foreach(var button in new[]{plus,minus})Check(button.Left>=0&&button.Right<=dial.Width&&button.Top>=0&&button.Bottom<=dial.Height,"Dial controls clipped at "+size+" with dial "+dial.Size+" and button "+button.Bounds);
            var tiles=deck.Controls.OfType<RecordingField>().Where(field=>field.TileStyle).ToArray();
            Check(tiles.Select(tile=>tile.Height).Distinct().Count()==1||deck.SettingsBounds.Height>RecordingToolbar.DeckHeight,"Primary control heights differ.");
            var save = Field<Button>(window,"_save");
            var action = deck.RectangleToClient(save.RectangleToScreen(save.ClientRectangle));
            Check(!deck.SettingsBounds.IntersectsWith(action)&&deck.ClientRectangle.Contains(action),"Save Clip overlaps or escapes the dock layout.");
            Capture(deck,"dock-"+size.Width);
        }
        Check(WindowTheme.Accent.G>WindowTheme.Accent.R,"Midnight lost its green accent.");
        context.SetAppearance(AppearancePresets.Themes.Single(theme=>theme.Name=="Night toast").Apply(context.Appearance));
        Check(WindowTheme.Accent.R>WindowTheme.Accent.G,"Night toast lost its warm accent.");
        Capture(deck,"dock-night-toast");
        context.SetAppearance(AppearancePresets.Themes.Single(theme=>theme.Name=="Blurple").Apply(context.Appearance));
        Check(WindowTheme.Accent==DiscordBrand.Blurple,"Blurple did not use Discord's accent.");
        Capture(deck,"dock-blurple");
        context.SetAppearance(AppearancePresets.Themes.Single(theme=>theme.Name=="Daylight").Apply(context.Appearance));await Task.Delay(250);Capture(deck,"dock-light");
        await context.SetRecordingAsync(false);
        window.ShowCaptureControls();
        await Task.Delay(420);
        var popout=Application.OpenForms.OfType<CaptureControlsWindow>().Single();
        Check(plus.Width==22&&minus.Width==22&&dial.RingBounds.Width>80,"Pop-out dial or button sizing regressed.");
        var cards=deck.Controls.OfType<RecordingField>().Where(field=>field.TileStyle).OrderBy(field=>field.Top).ToArray();
        Check(cards[1].Top-cards[0].Bottom>=16,"Pop-out quality card touches the lower controls.");
        var saveButton=Field<Button>(window,"_save");
        Check(popout.ClientRectangle.Contains(popout.RectangleToClient(saveButton.RectangleToScreen(saveButton.ClientRectangle))),"Pop-out clips Save Clip.");
        Capture(popout,"capture-popout");
        popout.Close();
        await Task.Delay(420);
        window.WindowState=FormWindowState.Maximized;
        await Task.Delay(350);
        var widgets=window.Controls.Find("DashboardWidgetColumn",true).OfType<DashboardWidgetColumn>().Single();
        Check(widgets.HasOverflow,"Maximized Specs must be reachable by scrolling.");
        var library=new ClipLibrary(context.ClipsDirectory);
        var clips=library.Read().Take(2).ToArray();
        new ClipNotes("Bread Clip").Write(clips[0].Path);
        new ClipNotes("For Honor").Write(clips[1].Path);
        using var bread=ClipApplicationIcon.Load(clips[0] with {Game="Bread Clip"});
        Check(bread is not null,"Bread Clip attribution did not resolve the embedded icon.");
        using var honor=ClipApplicationIcon.Load(clips[1] with {Game="For Honor"});
        if(Directory.Exists(@"A:\ForHonor"))Check(honor is not null,"Installed For Honor icon could not be loaded.");
        await window.RefreshClipsAsync();
        var gallery=window.Controls.Find("DashboardSavedClips",true).OfType<ClipGallery>().Single();
        await gallery.PrepareVisibleThumbnailsAsync(true);
        Capture(window,"maximized-home-icons");
        await CompressionDragChecks.DropGalleryClipAsync(gallery,gallery.Clips.First(),Path.Combine(evidence,"gallery-file-drop"));
        Console.WriteLine("PASS recording dock: duration boundaries, custom dropdown, keyboard, pointer, rapid retargeting, pending settings, estimates, active recording and responsive/light layouts.");
    }
}
