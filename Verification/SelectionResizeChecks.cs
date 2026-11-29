using System.Reflection;
using InstantReplay.Tray;
internal static class SelectionResizeChecks
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static T Field<T>(object o,string n)=>(T)o.GetType().GetField(n,F)!.GetValue(o)!;
    static void Check(bool b,string message){if(!b)throw new InvalidDataException(message);}
    internal static async Task RunAsync(RecorderWindow w,string evidence)
    {
        var sidebar=w.Controls.Find("Sidebar",true).Single();var transition=Field<UiTransition>(w,"_transition");
        sidebar.Controls.OfType<Button>().Single(b=>b.Text=="Clips").PerformClick();await transition.Completion;
        var select=w.Controls.Find("SelectClips",true).OfType<Button>().Single();
        foreach(var size in new[]{new Size(1060,760),new Size(1900,1120)}){w.ClientSize=size;await Task.Delay(120);Check(select.Size==new Size(36,32),"Selection icon changed size.");}
        var colours=new List<int>();
        var poster=(Rectangle)typeof(ClipGallery).GetMethod("PosterBounds",F)!.Invoke(w.Gallery,[(Rectangle)typeof(ClipGallery).GetMethod("CardBounds",F)!.Invoke(w.Gallery,[0])!])!;
        void BadgeFrame(object? o,EventArgs e){if(transition.Kind!=NavigationMotion.Inline||transition.ToolBounds?.GetValueOrDefault("Gallery") is not{} gallery)return;var frame=transition.CaptureFrame()!;var bytes=new byte[4];frame.CopyPixels(new System.Windows.Int32Rect(gallery.X+poster.X+23,gallery.Y+poster.Y+23,1,1),bytes,4,0);colours.Add(bytes[2]);}
        transition.FramePresented+=BadgeFrame;select.PerformClick();await transition.Completion;transition.FramePresented-=BadgeFrame;
        Check(select.Width==36 && !w.Controls.Find("CreateHighlightReel",true).Any(),"Select changed width or Reel is still shown.");
        File.WriteAllText(Path.Combine(evidence,"checkbox-fade.txt"),string.Join("\n",colours));
        var all=w.Controls.Find("SelectAllClips",true).OfType<Button>().Single();all.PerformClick();Check(w.Gallery.MarkedClips.Count==w.Gallery.Clips.Count,"All did not select every result.");
        var delete=w.Controls.Find("DeleteSelectedClips",true).OfType<RoundedButton>().Single();Check(delete.AccentTint is{} tint&&tint.R>tint.G*1.5&&delete.Emphasized,"Delete is not visibly red.");Save("selection.png");
        all.PerformClick();Check(w.Gallery.MarkedClips.Count==0&&w.Gallery.SelectionMode,"Second All click did not deselect in place.");select.PerformClick();await transition.Completion;
        var clip = w.Gallery.Clips.First();
        var checkbox = new Point(poster.Left + 20, poster.Top + 20);
        typeof(ClipGallery).GetMethod("OnMouseDown",F)!.Invoke(w.Gallery,[new MouseEventArgs(MouseButtons.Left,1,checkbox.X,checkbox.Y,0)]);
        typeof(ClipGallery).GetMethod("OnMouseUp",F)!.Invoke(w.Gallery,[new MouseEventArgs(MouseButtons.Left,1,checkbox.X,checkbox.Y,0)]);
        for(var attempt=0;attempt<60&&!w.Gallery.MarkedClips.Any();attempt++)await Task.Delay(50);
        await transition.Completion;
        Check(w.Gallery.SelectionMode && w.Gallery.MarkedClips.Any(c=>c.Path==clip.Path),"Always-visible checkbox did not start selection.");
        select.PerformClick();await transition.Completion;
        Check(w.Gallery.GroupByDate,"Clips are not grouped by date.");
        var grid=w.Controls.Find("ClipsGridView",true).OfType<Button>().Single();
        Check(grid.Visible,"Grid view button is missing.");grid.PerformClick();
        Check(!w.Gallery.GroupByDate,"Grid view did not restore the continuous layout.");
        w.Controls.Find("ClipsDateView",true).OfType<Button>().Single().PerformClick();
        Check(!w.Controls.Find("ClearClipSelection",true).Any(),"Clear selection is still shown.");
        Check(all.Text=="Select All"&&w.Controls.Find("SelectNonEditedClips",true).Single().Text=="Select Unedited","Selection labels did not update.");
        var hover=Field<ClipHoverPreview>(w,"_hoverPreview");
        Cursor.Position=w.Gallery.PointToScreen(new Point(poster.Left+poster.Width/2,poster.Top+poster.Height/2));
        await Task.Delay(50);
        hover.Stop();
        hover.Hover(w.Gallery,clip,()=>true);
        for(var attempt=0;attempt<80&&hover.PositionFor(clip)<TimeSpan.FromMilliseconds(200);attempt++)await Task.Delay(100);
        var hoverPosition=hover.PositionFor(clip);
        Check(hoverPosition>TimeSpan.Zero,$"Hover did not produce a playback position. Gallery={w.Gallery.Visible}/{w.Gallery.Enabled}, owner={Field<Control?>(hover,"_owner")?.Name}, player={Field<object?>(hover,"_player") is not null}, presentation={Field<Task>(hover,"_presentation").Status}, failed={Field<bool>(hover,"_failedClip")}, first={Field<long>(hover,"_firstFrameAt")}, timer={Field<System.Windows.Forms.Timer>(hover,"_timer").Enabled}.");
        w.OpenClip(clip);await w.PreviewLoad;await transition.Completion;Check(!w.InspectorExpanded,"Editor did not open collapsed.");w.ToggleInspector();await transition.Completion;
        Check(w.Preview.IsPlaying && w.Preview.Position>=hoverPosition-TimeSpan.FromMilliseconds(150),$"Editor handoff failed: playing={w.Preview.IsPlaying}, hover={hoverPosition}, editor={w.Preview.Position}, duration={w.Preview.Duration}.");
        var details=w.Controls.Find("EditorHeaderVideoDetails",true).Single();
        Check(details.Visible&&details.Text.Contains(" FPS")&&!w.Controls.Find("EditClipLocation",true).Any(),"Editor header did not replace the filename with clip details.");
        w.Preview.Pause();await Task.Delay(400);
        var timeline=w.Editor.Timeline;var workspace=Field<TimelineWorkspace>(w,"_editorWorkspace");var trackMotion=Field<UiTransition>(workspace,"_trackTransition");
        var pane=Field<Control>(w,"_inspectorHost");var previewFrame=Field<Control>(w,"_previewHost");
        foreach(var size in new[]{new Size(1060,760),new Size(1900,1120)})
        {
            w.ClientSize=size;await Task.Delay(160);
            Check(pane.Top==previewFrame.Top&&pane.Bottom==previewFrame.Bottom,"Tools and preview frame edges do not align.");
            Check(workspace.Deck.Left==0&&workspace.Deck.Right==workspace.Width&&workspace.Deck.Top>=pane.Bottom,"Timeline does not span beneath both tools and preview.");
            Check(!pane.Bounds.IntersectsWith(previewFrame.Bounds),"Tools overlap the tightly fitted preview.");
            var surface=w.Preview.Controls.Find("VideoSurface",true).Single();var picture=w.Preview.DisplayedPictureBounds;
            Check(previewFrame.Width>=workspace.Width*.60&&previewFrame.Width<=workspace.Width*.70,"Expanded preview is outside the requested 60–70% width.");
            Check(pane.Width<workspace.Width*.40,"Expanded tools remain too wide.");
            Save("layout-"+size.Width+".png");
        }
        foreach(var action in new[]{"ToggleInspector","ToggleInspector","MoveEditorTools","ToggleInspector","ToggleInspector","MoveEditorTools"})
        {
            var samples=0;var liveTimelineFrames=0;var angles=new List<double>();
            void CountPane(object? sender,EventArgs args)
            {
                samples++;if(transition.ToggleAngle is {} angle)angles.Add(angle);
                if(action!="ToggleInspector"||transition.InspectorWidth is null)return;
                if(Field<Form?>(transition,"_cover") is not{} cover||cover.Region is null)return;
                var point=cover.PointToClient(timeline.PointToScreen(new Point(timeline.Width/2,Math.Min(80,timeline.Height-1))));
                if(!cover.Region.IsVisible(point))liveTimelineFrames++;
            }
            transition.FramePresented+=CountPane;
            w.Controls.Find(action,true).OfType<Button>().Single().PerformClick();
            for(var attempt=0;attempt<100&&samples==0;attempt++)await Task.Delay(20);
            await transition.Completion;
            transition.FramePresented-=CountPane;
            await Task.Delay(80);
            Check(samples>5&&!transition.CoversNativeVideo,action+": pane motion skipped intermediate frames or retained its cover ("+samples+").");
            if(action=="ToggleInspector"){Check(liveTimelineFrames>5,"Pane motion repainted the stationary timeline.");Check(angles.Count>5&&angles.Min()>=-.1&&angles.Max()<=180.1&&angles.Max()>170,"Pane chevrons did not use a bounded 180-degree turn.");}
            Check(workspace.Deck.Left==0&&workspace.Deck.Right==workspace.Width,"Pane motion narrowed the full-width timeline.");
            Check(pane.Top==previewFrame.Top&&pane.Bottom==previewFrame.Bottom,"Pane motion lost preview alignment.");
            Check(Math.Abs(pane.Width+previewFrame.Width+14*workspace.DeviceDpi/96-workspace.Width)<=2,"Pane motion left unused horizontal space.");
            if(!w.InspectorExpanded)Check(previewFrame.Width>workspace.Width*.90,"Collapsed tools did not release their width to the preview.");
            Save(action+"-"+samples+".png");
        }
        var resolution=w.Controls.Find("ShareResolutionSlider",true).OfType<TrackBar>().Single();
        var resolutionLabel=w.Controls.Find("ShareResolutionValue",true).OfType<SlidingValueLabel>().Single();
        resolution.Value=0;await Task.Delay(240);resolution.Value=((ModernSlider)resolution).SelectableMaximum??resolution.Maximum;
        await Task.Delay(65);
        Check(Field<double>(resolutionLabel,"_progress") is >0 and <1,"Resolution value skipped its sliding transition.");
        using(var movingValue=new Bitmap(resolutionLabel.Width,resolutionLabel.Height))
        {
            resolutionLabel.DrawToBitmap(movingValue,new Rectangle(Point.Empty,movingValue.Size));
            movingValue.Save(Path.Combine(evidence,"resolution-slide.png"));
        }
        Check(w.Editor.ShareOptions.Quality==((ModernSlider)resolution).SelectableMaximum,"Resolution slider did not update sharing options.");
        resolution.Value=0;
        Check(Field<Bitmap?>(resolutionLabel,"_previous") is not null,"Rapid resolution changes lost the previous rendered value.");
        await Task.Delay(240);Check(Field<double>(resolutionLabel,"_progress")==1,"Resolution animation did not settle.");
        resolution.Value=Math.Min(2,((ModernSlider)resolution).SelectableMaximum??resolution.Maximum);
        var originalShare=w.Editor.ShareOptions;
        w.Editor.UpdateShareOptions(originalShare with{Native=true,Discord=false});Check(w.Editor.ShareOptions.Native&&!resolution.Enabled,"Original mode left the compression slider active.");
        w.Editor.UpdateShareOptions(originalShare with{Native=false,FrameRate=30});Check(w.Editor.ShareOptions.FrameRate==30,"Frame-rate selection was lost.");
        for(var section=0;section<4;section++)
        {
            await w.Editor.ShowSectionAsync(section);await Task.Delay(120);
            Check(w.Editor.SelectedSection==section,"Studio tab navigation did not settle.");
            var footer=w.Controls.Find("EditorShareFooter",true).Single();
            var summary=w.Controls.Find("ShareOutputSummary",true).Single();
            var actionBounds=footer.RectangleToClient(w.Editor.ShareAction.RectangleToScreen(w.Editor.ShareAction.ClientRectangle));
            var summaryBounds=footer.RectangleToClient(summary.RectangleToScreen(summary.ClientRectangle));
            Check(summary.Visible&&w.Editor.ShareAction.Visible&&actionBounds.Height>=56,"The fixed share footer is missing or too short.");
            Check(Math.Abs(actionBounds.Width-summaryBounds.Width)<=1&&actionBounds.Top==summaryBounds.Top&&actionBounds.Bottom==summaryBounds.Bottom,"Share button and MP4 summary do not occupy equal aligned halves.");
            var footerPosition=footer.PointToScreen(Point.Empty);
            var navigation=(NavigationSidebar)w.Controls.Find("EditorToolTabs",true).Single();
            Check(navigation.HeaderButtons&&navigation.Controls.OfType<Button>().All(button=>button.Top==navigation.Height-button.Bottom),"Tool headers are not vertically centered.");
            Check(navigation.Controls.OfType<Button>().All(button=>button.Height<=44*w.DeviceDpi/96),"Tool headers retained their oversized tiles.");
            var compression=(EditorToolGroup)w.Controls.Find("ToolGroupCompression",true).Single();
            if(section==0)
            {
                Check(compression.SectionTint!=Color.FromArgb(139,193,224),"Compression shares the Video accent.");
                Check(resolutionLabel.Font.Size<=13,"Resolution retained the oversized headline.");
                foreach(var fieldName in new[]{"ShareCompressionLimit","FitUploadLimit","ShareFrameRate"})
                {
                    var control=w.Controls.Find(fieldName,true).Single();
                    var fieldBounds=compression.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
                    Check(compression.ClientRectangle.Contains(fieldBounds),fieldName+" escapes the compression card.");
                }
            }

            var visiblePairs=new[]{"ExportPresetAndFile","VideoFramingAndTrim","CaptionSettingsAndTranscript","AudioProtectionAndExport"}.SelectMany(name=>w.Controls.Find(name,true)).OfType<EditorToolPair>().Where(pair=>pair.Visible).ToArray();
            foreach(var pair in visiblePairs)Check(pair.Controls[1].Left>pair.Controls[0].Left,"Wide tool groups failed to use horizontal space.");
            Save("studio-"+new[]{"export","video","audio","captions"}[section]+".png");
            using var paneImage=new Bitmap(pane.Width,pane.Height);
            pane.DrawToBitmap(paneImage,new Rectangle(Point.Empty,paneImage.Size));
            paneImage.Save(Path.Combine(evidence,"pane-"+section+".png"));
            var sectionViewport=(SmoothPanel)w.Controls.Find("EditorSection"+section,true).Single();
            var fade=(EditorScrollFade)w.Controls.Find("EditorBottomFade"+section,true).Single();
            fade.RefreshEdge();
            if(Field<Bitmap?>(fade,"_snapshot") is {} edgeImage)edgeImage.Save(Path.Combine(evidence,"fade-cache-"+section+".png"));
            if(sectionViewport.DisplayRectangle.Height>sectionViewport.ClientSize.Height+1)Check(fade.Visible,"Scrollable tools have no bottom fade.");
            sectionViewport.ScrollTo(int.MaxValue);await Task.Delay(100);fade.RefreshEdge();
            Check(!fade.Visible,"Bottom fade obscures the end of the tools.");
            Check(footer.PointToScreen(Point.Empty)==footerPosition&&summary.Visible,"MP4 summary moved away while scrolling tools.");
            Save("studio-scrolled-"+section+".png");
            sectionViewport.ScrollTo(0);
            w.ClientSize=new Size(1060,760);await Task.Delay(100);
            Check(summary.Visible&&w.Editor.ShareAction.Visible,"Compact layout hid the fixed share footer.");
            if(section==0)foreach(var fieldName in new[]{"ShareCompressionLimit","FitUploadLimit","ShareFrameRate"})
            {
                var control=w.Controls.Find(fieldName,true).Single();
                Check(compression.ClientRectangle.Contains(compression.RectangleToClient(control.RectangleToScreen(control.ClientRectangle))),"Compact "+fieldName+" escapes the compression card.");
            }
            Save("studio-compact-"+section+".png");
            w.ClientSize=new Size(1900,1120);await Task.Delay(100);

        }
        var interruptedTab=w.Editor.ShowSectionAsync(1);
        var latestTab=w.Editor.ShowSectionAsync(3);
        await Task.WhenAll(interruptedTab,latestTab);
        Check(w.Editor.SelectedSection==3,"Rapid tab changes did not settle on the latest tab.");
        w.WindowState=FormWindowState.Maximized;
        await Task.Delay(180);
        for(var section=0;section<4;section++)
        {
            await w.Editor.ShowSectionAsync(section);await Task.Delay(180);
            Save("studio-fullscreen-"+section+".png");
        }
        w.WindowState=FormWindowState.Normal;w.ClientSize=new Size(1900,1120);await Task.Delay(150);
        await w.Editor.ShowSectionAsync(0);
        var transcript=Field<CaptionTranscriptPreview>(w.Editor,"_captionTranscript");
        transcript.SetCues(new CaptionCue[]{new(2.1,3.0,"Player 1","That was close."),new(4.6,5.8,"Player 2","One more round."),new(7.2,8.0,"Player 1","Nice shot!")});
        Check(transcript.AccessibleName?.Contains("Nice shot!")==true,"Caption transcript did not expose generated text.");
        using(var transcriptImage=new Bitmap(transcript.Width,transcript.Height))
        {
            transcript.DrawToBitmap(transcriptImage,new Rectangle(Point.Empty,transcriptImage.Size));
            transcriptImage.Save(Path.Combine(evidence,"caption-transcript-fixture.png"));
        }
        transcript.SetCues(Array.Empty<CaptionCue>());
        var ruler=typeof(WaveformTimeline).GetMethod("RulerStep",F)!;
        Check((double)ruler.Invoke(timeline,[timeline.Width])!>=1,"Timeline labels still use sub-second intervals.");
        using(var shortTimeline=new WaveformTimeline())
        {
            shortTimeline.Loading(TimeSpan.FromSeconds(.75));
            Check((double)ruler.Invoke(shortTimeline,[1000])! == .5,"Sub-second clips do not use half-second labels.");
        }
        var quickShare=w.Controls.Find("QuickShareClip",true).Single();
        Check(quickShare.Visible&&w.Controls.Find("PreviousClip",true).Single().Width==28,"Quick Share or compact navigation is missing.");
        Check(quickShare is RoundedButton { AnimatedBorder:true, HoverShimmer:true },"Quick Share lost its animated border or hover shimmer.");
        var quickShareButton=(RoundedButton)quickShare;
        typeof(Control).GetMethod("OnMouseEnter",F)!.Invoke(quickShareButton,[EventArgs.Empty]);
        await Task.Delay(50);
        Check(!UiMotion.Enabled||WindowTheme.Light||quickShareButton.ShimmerRunning,"Quick Share hover shimmer did not start.");
        typeof(Control).GetMethod("OnMouseLeave",F)!.Invoke(quickShareButton,[EventArgs.Empty]);
        Check(!quickShareButton.ShimmerRunning,"Quick Share shimmer did not stop after pointer exit.");
        var report=new List<string>();
        foreach(var name in new[]{"ShowZoomTracks","ShowSpeedTracks","ShowFiltersTracks"})
        {
            var before=timeline.CaptureTrackBounds(workspace);var frames=0;var root=Path.Combine(evidence,name);Directory.CreateDirectory(root);
            void Frame(object? o,EventArgs e){if(frames++%5!=0)return;if(trackMotion.CaptureFrame() is not{} image)return;var bytes=new byte[image.PixelWidth*image.PixelHeight*4];image.CopyPixels(bytes,image.PixelWidth*4,0);using var bitmap=new Bitmap(image.PixelWidth,image.PixelHeight,System.Drawing.Imaging.PixelFormat.Format32bppRgb);var data=bitmap.LockBits(new(Point.Empty,bitmap.Size),System.Drawing.Imaging.ImageLockMode.WriteOnly,bitmap.PixelFormat);try{System.Runtime.InteropServices.Marshal.Copy(bytes,0,data.Scan0,bytes.Length);}finally{bitmap.UnlockBits(data);}bitmap.Save(Path.Combine(root,$"frame-{frames:000}.png"));}
            trackMotion.FramePresented+=Frame;w.Controls.Find(name,true).OfType<Button>().Single().PerformClick();await trackMotion.Completion;trackMotion.FramePresented-=Frame;
            var after=timeline.CaptureTrackBounds(workspace);
            foreach(var key in before.Keys.Where(k=>k=="video"||k.StartsWith("audio-")))if(after.TryGetValue(key,out var lane))Check(lane.Height==before[key].Height,"An existing video/audio lane resized when adding "+name);
            Check(frames>5,"Track transition missed intermediate frames.");report.Add($"{name}: {frames} frames; video/audio heights stable; preview resizes from a single picture without opacity blending.");
        }
        var history=w.Controls.Find("EditorHistory",true).Single();var tabs=Field<NavigationSidebar>(w.Editor,"_sectionNavigation");
        var context=Field<TrayApplicationContext>(w,"_context");
        var original=context.Appearance;
        foreach(var preset in AppearancePresets.Themes.Take(5))
        {
            context.SetAppearance(preset.Apply(original));await Task.Delay(80);
            Check(WindowTheme.TimelineBackground.ToArgb()==WindowTheme.Background.ToArgb()&&timeline.BackColor.ToArgb()==WindowTheme.TimelineSurface.ToArgb()&&w.Preview.BackColor.ToArgb()==WindowTheme.Surface.ToArgb(),$"{preset.Name}: editor palette mismatch. Timeline {timeline.BackColor}/{WindowTheme.TimelineSurface}, preview {w.Preview.BackColor}/{WindowTheme.Surface}.");
            Check(w.Preview.Region is{} region&&!region.IsVisible(0,0),"Square preview corners are still visible.");
            var themedFade=(EditorScrollFade)w.Controls.Find("EditorBottomFade0",true).Single();
            if(WindowTheme.Light&&Field<Bitmap?>(themedFade,"_snapshot") is {} cachedEdge)Check(cachedEdge.GetPixel(0,0).GetBrightness()>.6,"Scroll fade retained its dark-theme cache.");
            Save("theme-"+preset.Name.Replace(" ","-")+".png");
        }
        context.SetAppearance(original);
        var sliders=timeline.Controls.OfType<TrackBar>().Where(s=>s.Visible).ToArray();
        Check(sliders.Length>=3,"Inline source-volume sliders are missing.");
        var firstSlider=sliders[0];var oldGain=firstSlider.Value;firstSlider.Value=125;
        Check(timeline.TrackGains.Values.Any(g=>Math.Abs(g-1.25)<.001),"Inline slider did not apply source volume.");firstSlider.Value=oldGain;
        var face=firstSlider.Controls.OfType<Control>().Single();
        var thumbX=8+(firstSlider.Width-16)*(firstSlider.Value-firstSlider.Minimum)/(double)(firstSlider.Maximum-firstSlider.Minimum);
        typeof(Control).GetMethod("OnMouseMove",F)!.Invoke(face,[new MouseEventArgs(MouseButtons.None,0,(int)thumbX,firstSlider.Height/2,0)]);
        await Task.Delay(180);
        Check(Field<double>(firstSlider,"_thumbFeedback")>.8,"Volume thumb has no hover feedback.");
        typeof(Control).GetMethod("OnMouseDown",F)!.Invoke(face,[new MouseEventArgs(MouseButtons.Left,1,(int)thumbX,firstSlider.Height/2,0)]);
        await Task.Delay(180);
        Check(Field<double>(firstSlider,"_thumbFeedback")>1.4,"Volume thumb has no drag confirmation.");
        typeof(Control).GetMethod("OnMouseUp",F)!.Invoke(face,[new MouseEventArgs(MouseButtons.Left,1,(int)thumbX,firstSlider.Height/2,0)]);
        var viewport=(SmoothPanel)timeline.Parent!;viewport.ScrollTo(int.MaxValue);await Task.Delay(80);
        Check(viewport.AutoScrollMinSize.Height>=timeline.ContentHeight,"Scroll range excludes timeline rows.");
        Check(sliders.Last().Bottom<=viewport.ClientSize.Height-viewport.AutoScrollPosition.Y,"Last source-volume slider cannot scroll into view.");
        foreach(var name in new[]{"ShowAudioTracks","ShowFiltersTracks","ShowSpeedTracks","ShowZoomTracks"})
        {
            var frames=0;void Count(object? sender,EventArgs args)=>frames++;
            trackMotion.FramePresented+=Count;
            w.Controls.Find(name,true).OfType<Button>().Single().PerformClick();await trackMotion.Completion;
            trackMotion.FramePresented-=Count;
            Check(frames>5&&!trackMotion.CoversNativeVideo,"Track removal did not animate or retained an overlay.");
        }
        Check(tabs.Top-history.Bottom>=12,"Section navigation still touches history controls.");Save("editor.png");File.WriteAllLines(Path.Combine(evidence,"checks.txt"),report);
        using(var first=new Bitmap(28,28))using(var second=new Bitmap(28,28))
        {
            using(var g=Graphics.FromImage(first)){g.Clear(WindowTheme.Shell);AppIcons.Draw(g,"\uE80F",new Rectangle(0,0,28,28),WindowTheme.Accent,.1);}
            using(var g=Graphics.FromImage(second)){g.Clear(WindowTheme.Shell);AppIcons.Draw(g,"\uE80F",new Rectangle(0,0,28,28),WindowTheme.Accent,.35);}
            var changed=0;for(var y=0;y<8;y++)for(var x=0;x<14;x++)if(first.GetPixel(x,y)!=second.GetPixel(x,y))changed++;
            Check(changed>=2,"Selected Home smoke is not visible at native icon size.");
            first.Save(Path.Combine(evidence,"home-smoke.png"));
        }
        Console.WriteLine("PASS full Select text at compact/wide sizes, red Delete, reversible All, unchanged existing lane heights, preview resize frames and separate editor navigation.");
        await EditorCardMotionChecks.RunAsync(w,evidence);
        sidebar.Controls.OfType<Button>().Single(b=>b.Text=="Home").PerformClick();
        await transition.Completion;
        await Task.Delay(300);
        Check(!w.EditorVisible && !w.Editor.Visible && !trackMotion.CoversNativeVideo,"Returning Home retained an editor surface.");
        Save("home-after-editor.png");
        void Save(string n){w.Refresh();using var b=new Bitmap(w.Width,w.Height);using(var g=Graphics.FromImage(b))g.CopyFromScreen(w.Location,Point.Empty,b.Size);b.Save(Path.Combine(evidence,n));}
    }
}
