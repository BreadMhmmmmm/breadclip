using System.Diagnostics;
using System.Reflection;
using InstantReplay.Tray;
internal static class MotionRefinementChecks
{
    private const BindingFlags Fields=BindingFlags.Instance|BindingFlags.NonPublic;
    private static T Field<T>(object owner,string name)=>(T)owner.GetType().GetField(name,Fields)!.GetValue(owner)!;
    private static void Check(bool condition,string message){if(!condition)throw new InvalidDataException(message);}
    internal static async Task RunAsync(RecorderWindow window,string evidence,bool verifyHandoff=true)
    {
        var topMost=window.TopMost;
        window.TopMost=true;
        try{await RunVisibleAsync(window,evidence,verifyHandoff);}
        finally{window.TopMost=topMost;}
    }
    private static async Task RunVisibleAsync(RecorderWindow window,string evidence,bool verifyHandoff)
    {
        var screen=Screen.AllScreens.FirstOrDefault(display=>!display.Primary)??Screen.FromControl(window);
        window.ClientSize=new(Math.Min(1500,screen.WorkingArea.Width-60),Math.Min(1000,screen.WorkingArea.Height-80));
        window.Location=new(screen.WorkingArea.Left+30,screen.WorkingArea.Bottom-window.Height-30);window.Activate();await Task.Delay(200);
        var transition=Field<UiTransition>(window,"_transition");var results=new List<string>();
        await SidebarIdentityChecks.RunAsync(window,evidence);
        await Task.Delay(300); // The recreated window refits its monitor first, which cancels running motion.
        for(var run=0;run<4;run++)
        {
            var ticks=new List<long>();var gpuFrames=0;void Frame(object? sender,EventArgs args){if(transition.Animating){ticks.Add(Stopwatch.GetTimestamp());if(transition.AcceleratedExpansion)gpuFrames++;}}
            transition.FramePresented+=Frame;window.Controls.Find("ToggleSidebar",true).OfType<Button>().Single().PerformClick();await transition.Completion;transition.FramePresented-=Frame;
            var gaps=ticks.Zip(ticks.Skip(1),(a,b)=>Stopwatch.GetElapsedTime(a,b).TotalMilliseconds).Order().ToArray();
            Check(gaps.Length>5,"Insufficient sidebar animation frames.");
            results.Add($"sidebar {run}: {ticks.Count} frames ({gpuFrames} GPU), median {gaps[gaps.Length/2]:F2}ms, p95 {gaps[(int)((gaps.Length-1)*.95)]:F2}ms, paint max {transition.MaximumPaintMilliseconds:F2}ms");
        }
        File.WriteAllLines(Path.Combine(evidence,"motion-profile.txt"),results);Console.WriteLine(string.Join("\n",results));
        CheckNavigationLabels(window,evidence);
        CheckOpaqueReturn();
        await CheckWidgetAsync(window,evidence,transition);
        var timingFailures=new List<string>();
        await CheckEditorAsync(window,evidence,transition,timingFailures);
        if(verifyHandoff)await InspectorHandoffChecks.RunAsync(window,evidence,transition);
        var expanded=window.InspectorExpanded;
        window.Preview.Seek(TimeSpan.Zero);window.Preview.Play();
        Task finalToggle=Task.CompletedTask;
        for(var attempt=0;attempt<6;attempt++)
        {
            finalToggle=(Task)typeof(RecorderWindow).GetMethod("ToggleInspectorAsync",Fields)!.Invoke(window,null)!;
            await Task.Delay(45);
        }
        await finalToggle;
        await transition.Completion;
        Check(window.InspectorExpanded==expanded&&!transition.CoversNativeVideo,"Interrupted inspector toggles left a stale cover or incorrect pane state.");
        Check(window.Preview.IsPlaying,"Interrupted inspector toggles stopped video playback.");
        window.Preview.Pause();
        await CheckRouteAsync(window,evidence,transition);
        await LoadingRevealChecks.RunAsync(window,evidence);
        Check(timingFailures.Count==0,string.Join("; ",timingFailures));
        Console.WriteLine("PASS stable ruler text, prepared/animated playhead visibility, smooth cursor endpoints, antialiased preview surfaces and compact System/storage layout.");
    }
    private static void CheckNavigationLabels(RecorderWindow window,string evidence)
    {
        var sidebar=window.Controls.Find("Sidebar",true).OfType<NavigationSidebar>().Single();
        var button=sidebar.Controls.OfType<RoundedButton>().Single(item=>item.Text=="Clips");
        using var native=UiTransition.Snapshot(sidebar)!;
        using var animated=new Bitmap(sidebar.Width,sidebar.Height);
        using(var graphics=Graphics.FromImage(animated))
        {
            sidebar.PaintSidebarSurface(graphics,sidebar.ClientRectangle);
            var type=typeof(UiTransition).GetNestedType("TransitionCover",BindingFlags.NonPublic)!;
            type.GetMethod("DrawNavigation",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,[graphics,sidebar,(float)sidebar.Width]);
        }
        var label=new Rectangle(button.Left+48,button.Top,button.Width-54,button.Height);
        var changed=0;
        for(var y=label.Top;y<label.Bottom;y++)for(var x=label.Left;x<label.Right;x++)
        {
            var a=native.Image.GetPixel(x,y);var b=animated.GetPixel(x,y);
            if((a.R>110)!=(b.R>110))changed++;
        }
        native.Image.Save(Path.Combine(evidence,"native-sidebar.png"));animated.Save(Path.Combine(evidence,"animated-sidebar.png"));
        Check(changed==0,$"Sidebar label shape changed at its final frame ({changed} pixels).");
    }
    private static void CheckOpaqueReturn()
    {
        var type=typeof(UiTransition).GetNestedType("TransitionCover",BindingFlags.NonPublic)!;
        using var cover=(Form)Activator.CreateInstance(type,true)!;cover.Size=new(600,400);
        var editor=new TransitionSurface(600,400);var gallery=new TransitionSurface(600,400);
        using(var graphics=Graphics.FromImage(editor.Image))graphics.Clear(Color.Blue);
        using(var graphics=Graphics.FromImage(gallery.Image))graphics.Clear(Color.Red);
        type.GetField("_before",Fields)!.SetValue(cover,editor);type.GetField("_after",Fields)!.SetValue(cover,gallery);
        type.GetField("_kind",Fields)!.SetValue(cover,NavigationMotion.CloseClip);
        type.GetField("_origin",Fields)!.SetValue(cover,new Rectangle(40,60,180,120));
        foreach(var progress in new[]{.5,.8,.95,1d})
        {
            type.GetField("_progress",Fields)!.SetValue(cover,progress);
            var bounds=(RectangleF)type.GetProperty("ClipExpansionBounds",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(cover)!;
            using var image=(Bitmap)type.GetMethod("CaptureBitmap",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(cover,null)!;
            var pixel=image.GetPixel((int)(bounds.X+bounds.Width/2),(int)(bounds.Y+bounds.Height/2));
            Check(pixel.B>245&&pixel.R<10,$"Returning clip faded before reaching its card at {progress:P0}.");
        }
    }
    private static async Task CheckEditorAsync(RecorderWindow window,string evidence,UiTransition transition,List<string> timingFailures)
    {
        window.OpenClip(window.Gallery.Clips.First());
        await window.PreviewLoad;await transition.Completion;window.Preview.Pause();
        for(var attempt=0;attempt<100&&window.Editor.Timeline.AnalyzingAudio;attempt++)await Task.Delay(100);
        var timeline=window.Editor.Timeline;
        Check(!timeline.AnalyzingAudio,"Audio discovery did not finish.");
        for(var attempt=0;attempt<200&&(Field<Bitmap[]>(timeline,"_filmstrip").Length==0||Field<double>(timeline,"_filmOpacity")<1);attempt++)await Task.Delay(50);
        Check(Field<Bitmap[]>(timeline,"_filmstrip").Length>0&&Field<double>(timeline,"_filmOpacity")==1,"Initial filmstrip reveal did not finish before resize comparisons.");
        var size=timeline.ClientSize;
        using(var native=new Bitmap(size.Width,size.Height))
        using(var animated=new Bitmap(size.Width+20,size.Height+20))
        {
            using(var graphics=Graphics.FromImage(native))typeof(WaveformTimeline).GetMethod("OnPaint",Fields)!.Invoke(timeline,[new PaintEventArgs(graphics,new Rectangle(Point.Empty,size))]);
            using(var graphics=Graphics.FromImage(animated)){graphics.TranslateTransform(10,10);timeline.PaintAtSize(graphics,size,size.Width,size.Width,.5);}
            var changed=0;
            for(var y=2;y<24;y++)for(var x=210;x<size.Width-25;x++)if(native.GetPixel(x,y).ToArgb()!=animated.GetPixel(x+10,y+10).ToArgb())changed++;
            Check(changed==0,$"Ruler text changed rendering metrics at native handoff ({changed} pixels).");
            native.Save(Path.Combine(evidence,"native-ruler.png"));animated.Save(Path.Combine(evidence,"translated-ruler.png"));
        }
        await CheckTimelineTextAsync(window,evidence);
        var inspectorProfile=new List<string>();
        var warmedIntervals=new List<double>();
        for(var run=0;run<4;run++)
        {
            var ticks=new List<long>();var gpuFrames=0;var captured=false;
            void InspectorFrame(object? sender,EventArgs args)
            {
                if(!transition.Animating)return;
                ticks.Add(Stopwatch.GetTimestamp());if(transition.AcceleratedExpansion)gpuFrames++;
                var cover=Field<object>(transition,"_cover");var slide=Field<PanelSlide?>(cover,"_slide");
                Check(slide?.Inspector?.Video.Transport?.All(part=>part.Before.Size==part.After.Size)==true,"Playback controls changed native size during inspector animation.");
                if(!captured&&ticks.Count>12&&run<2)
                {
                    captured=true;var bounds=transition.CoveredBounds;
                    using var actual=new Bitmap(bounds.Width,bounds.Height);
                    using(var graphics=Graphics.FromImage(actual))graphics.CopyFromScreen(bounds.Location,Point.Empty,bounds.Size);
                    actual.Save(Path.Combine(evidence,$"displayed-inspector-{run}.png"));
                }
            }
            transition.FramePresented+=InspectorFrame;window.ToggleInspector();await window.InspectorMotion;transition.FramePresented-=InspectorFrame;
            var gaps=ticks.Zip(ticks.Skip(1),(a,b)=>Stopwatch.GetElapsedTime(a,b).TotalMilliseconds).Order().ToArray();
            Check(gaps.Length>8&&gpuFrames>8,"Inspector did not use the accelerated resize compositor.");
            if(run>=2)warmedIntervals.AddRange(gaps);
            inspectorProfile.Add($"inspector {run}: {ticks.Count} frames ({gpuFrames} GPU), median {gaps[gaps.Length/2]:F2}ms, p95 {gaps[(int)((gaps.Length-1)*.95)]:F2}ms, paint max {transition.MaximumPaintMilliseconds:F2}ms");
        }
        // Pool both warmed directions. A 210 ms resize has too few intervals
        // for a stable per-direction percentile.
        warmedIntervals.Sort();
        var median=warmedIntervals[warmedIntervals.Count/2];var p95=warmedIntervals[(int)((warmedIntervals.Count-1)*.95)];
        inspectorProfile.Add($"pooled warmed pacing: {warmedIntervals.Count} intervals, median {median:F2}ms, p95 {p95:F2}ms");
        if(median>=16.7||p95>=25)timingFailures.Add($"Warmed inspector pacing missed target, median {median:F2}, p95 {p95:F2} ms.");
        File.WriteAllLines(Path.Combine(evidence,"inspector-profile.txt"),inspectorProfile);Console.WriteLine(string.Join("\n",inspectorProfile));
        var suppressedPaints=0;
        void LivePaint(object? sender,PaintEventArgs args){if(timeline.SuppressCursor)suppressedPaints++;}
        timeline.Paint+=LivePaint;
        using(var snapshot=UiTransition.Snapshot(timeline,hideTimelineCursor:true))Check(snapshot is not null,"Cursor-free offscreen timeline capture failed.");
        var workspace=Field<TimelineWorkspace>(window,"_editorWorkspace");var motion=Field<UiTransition>(workspace,"_trackTransition");
        var preparationFrames=0;var checkedFrames=0;var missing=new List<string>();var endpoints=new List<CursorGeometry>();var samples=0;
        void Frame(object? sender,EventArgs args)
        {
            if(motion.TimelineCursorBounds is not{} cursor){missing.Add("cursor geometry missing");return;}
            endpoints.Add(cursor);
            if(!motion.Entering)preparationFrames++;
            if(motion.Entering&&samples++%4!=0)return;
            if(motion.CaptureFrame() is not{} image)return;
            var x=Math.Clamp((int)Math.Round(cursor.X),0,image.PixelWidth-1);
            var y=Math.Clamp(Math.Min(cursor.Bottom-8,cursor.Top+42),0,image.PixelHeight-1);
            var pixel=new byte[4];image.CopyPixels(new System.Windows.Int32Rect(x,y,1,1),pixel,4,0);
            if(pixel[2]<120||pixel[1]<60||pixel[0]>190)missing.Add($"playhead pixel absent at ({x},{y}) [{string.Join(',',pixel)}]");
            checkedFrames++;
        }
        motion.FramePresented+=Frame;
        foreach(var name in new[]{"ShowZoomTracks","ShowSpeedTracks","ShowFiltersTracks"})
        {
            var button=window.Controls.Find(name,true).OfType<Button>().Single();
            for(var state=0;state<2;state++){button.PerformClick();await motion.Completion;}
        }
        motion.FramePresented-=Frame;timeline.Paint-=LivePaint;
        Check(suppressedPaints==0,"Snapshot capture suppressed the live playhead.");
        Check(preparationFrames>=6,"Prepared frames were not checked.");
        Check(checkedFrames>12&&missing.Count==0,string.Join("; ",missing));
        Check(!timeline.SuppressCursor,"Playhead remained suppressed after snapshot capture.");
        File.WriteAllText(Path.Combine(evidence,"playhead-check.txt"),$"PASS {preparationFrames} preparation frames and {checkedFrames} sampled frames retained the playhead.");
        var frame=Field<Control>(window,"_previewHost");var host=window.Preview.Controls.Find("VideoSurface",true).Single();
        Check(frame.Region is null&&host.Region is null&&window.Preview.Region is null,"Binary HWND corner clips still mask antialiased preview edges.");
        using(var picture=UiTransition.Snapshot(frame))
        {
            picture!.Image.Save(Path.Combine(evidence,"preview-frame.png"));
            using var corner=picture.Image.Clone(new Rectangle(0,0,40,40),System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            corner.Save(Path.Combine(evidence,"preview-corner.png"));
        }
    }

    private static async Task CheckTimelineTextAsync(RecorderWindow window,string evidence)
    {
        var timeline=window.Editor.Timeline;var workspace=Field<TimelineWorkspace>(window,"_editorWorkspace");
        var track=Field<UiTransition>(workspace,"_trackTransition");var originalWidth=timeline.Width;
        foreach(var name in new[]{"ShowZoomTracks","ShowSpeedTracks","ShowFiltersTracks"})
        {
            window.Controls.Find(name,true).OfType<Button>().Single().PerformClick();await track.Completion;
            Check(timeline.Width==originalWidth,$"Scrollbar changed track width while adding {name}: {originalWidth} to {timeline.Width}.");
        }
        var size=timeline.ClientSize;
        using var native=new Bitmap(size.Width,size.Height);using var animated=new Bitmap(size.Width+20,size.Height+20);
        using(var graphics=Graphics.FromImage(native))typeof(WaveformTimeline).GetMethod("OnPaint",Fields)!.Invoke(timeline,[new PaintEventArgs(graphics,new Rectangle(Point.Empty,size))]);
        using(var graphics=Graphics.FromImage(animated)){graphics.TranslateTransform(10,10);timeline.PaintAtSize(graphics,size);}
        var changed=0;
        foreach(var pair in timeline.CaptureTrackBounds(timeline).Where(pair=>pair.Key!="ruler"))
        {
            var row=pair.Value;
            var label=pair.Key.StartsWith("effect-")?new Rectangle(200,row.Y+10,size.Width-230,Math.Min(20,row.Height-10)):new Rectangle(48,row.Y+10,95,Math.Min(42,row.Height-10));
            label=Rectangle.Intersect(label,new Rectangle(Point.Empty,size));
            for(var y=label.Top;y<label.Bottom;y++)for(var x=label.Left;x<label.Right;x++)
                if(native.GetPixel(x,y).ToArgb()!=animated.GetPixel(x+10,y+10).ToArgb())changed++;
        }
        native.Save(Path.Combine(evidence,"native-timeline-labels.png"));animated.Save(Path.Combine(evidence,"translated-timeline-labels.png"));
        Check(changed==0,$"Timeline source labels/hints changed typography during motion ({changed} pixels).");
        foreach(var name in new[]{"ShowFiltersTracks","ShowSpeedTracks","ShowZoomTracks"})
        {window.Controls.Find(name,true).OfType<Button>().Single().PerformClick();await track.Completion;Check(timeline.Width==originalWidth,"Scrollbar removal changed track width.");}
        foreach(var name in new[]{"ShowZoomTracks","ShowSpeedTracks","ShowFiltersTracks","ShowFiltersTracks","ShowSpeedTracks","ShowZoomTracks"})
        {window.Controls.Find(name,true).OfType<Button>().Single().PerformClick();await Task.Delay(45);}
        await track.Completion;
        Check(timeline.Width==originalWidth&&!track.CoversNativeVideo,"Rapid track toggles left a stale cover or changed the gutter width.");
    }
    private static async Task CheckRouteAsync(RecorderWindow window,string evidence,UiTransition transition)
    {
        var sidebar=window.Controls.Find("Sidebar",true).OfType<NavigationSidebar>().Single();
        sidebar.Controls.OfType<Button>().Single(button=>button.Text=="Clips").PerformClick();await transition.Completion;
        if(sidebar.Width<100)
        {
            window.Controls.Find("ToggleSidebar",true).OfType<Button>().Single().PerformClick();
            await transition.Completion;
        }
        await window.Gallery.PrepareVisibleThumbnailsAsync();
        var widths=new List<double>();var completed=transition.CompletedAnimations;
        void Frame(object? sender,EventArgs args)
        {
            if(transition.Kind is NavigationMotion.OpenClip or NavigationMotion.CloseClip&&transition.MovingPanelBounds is{} pane)
            {
                widths.Add(pane.Width);
                if(transition.Kind==NavigationMotion.OpenClip&&transition.ClipExpansionBounds is{} card)
                    Check(Math.Abs(pane.Width-Math.Clamp(card.Left,68,188))<1,"Sidebar moved before physical contact with the enlarging card.");
            }
        }
        transition.FramePresented+=Frame;
        var clip=window.Gallery.Clips.First();window.OpenClip(clip,window.Gallery.VisibleClipBounds(clip));await window.PreviewLoad;await transition.Completion;
        Check(widths.Distinct().Count()>8&&Math.Abs(widths.Last()-68)<1,"Navigation did not collapse during clip opening.");
        Check(transition.CompletedAnimations==completed+1,"Clip open still runs a second sidebar animation.");
        widths.Clear();completed=transition.CompletedAnimations;
        var matched=false;
        void ReturnFrame(object? sender,EventArgs args)
        {
            if(transition.Kind!=NavigationMotion.CloseClip||transition.ClipExpansionBounds is not{} card)return;
            var cover=Field<object>(transition,"_cover");
            if(Field<double>(cover,"_progress")<1)return;
            var actual=transition.CaptureFrame()!;var destination=transition.CaptureDestination()!;
            var a=new byte[actual.PixelWidth*actual.PixelHeight*4];var b=new byte[a.Length];
            actual.CopyPixels(a,actual.PixelWidth*4,0);destination.CopyPixels(b,actual.PixelWidth*4,0);
            var differences=0;
            for(var y=(int)card.Top+14;y<(int)card.Bottom-14;y+=3)for(var x=(int)card.Left+14;x<(int)card.Right-14;x+=3)
                for(var channel=0;channel<3;channel++)if(Math.Abs(a[(y*actual.PixelWidth+x)*4+channel]-b[(y*actual.PixelWidth+x)*4+channel])>2)differences++;
            Check(differences==0,$"Return frame differs from its actual destination thumbnail ({differences} samples).");matched=true;
        }
        transition.FramePresented+=ReturnFrame;
        window.Controls.Find("BackToLibrary",true).OfType<Button>().Single().PerformClick();await transition.Completion;
        transition.FramePresented-=ReturnFrame;transition.FramePresented-=Frame;
        Check(matched&&widths.Distinct().Count()>8&&Math.Abs(widths.Last()-188)<1,"Navigation did not expand during the matching thumbnail return.");
        Check(transition.CompletedAnimations==completed+1,"Clip return still runs a second sidebar animation.");
        File.WriteAllText(Path.Combine(evidence,"clip-route.txt"),"PASS concurrent navigation widths and destination-thumbnail pixels, one animation per route.");
    }
    private static async Task CheckWidgetAsync(RecorderWindow window,string evidence,UiTransition transition)
    {
        window.Controls.Find("Sidebar",true).OfType<NavigationSidebar>().Single().Controls.OfType<Button>().Single(button=>button.Text=="Home").PerformClick();
        await transition.Completion;
        var dashboard=Field<DashboardView>(window,"_dashboard");var tile=Field<DashboardTile>(dashboard,"_cpu");
        var history=Field<object>(tile,"_history");history.GetType().GetMethod("Clear")!.Invoke(history,null);
        var usage=typeof(DashboardTile).GetNestedType("Usage",BindingFlags.NonPublic)!;
        var now=Stopwatch.GetTimestamp();
        for(var index=0;index<61;index++)
        {
            var point=Activator.CreateInstance(usage,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,[now-(60-index)*Stopwatch.Frequency,2.5+Math.Sin(index*.3)*1.1,160_000_000L+(long)(Math.Sin(index*.12)*12_000_000)],null)!;
            history.GetType().GetMethod("Enqueue")!.Invoke(history,[point]);
        }
        tile.Cpu=2.8;tile.Ram=168_000_000;tile.SetDetectedGame("Design check","");
        tile.Storage=new StorageSnapshot(15_200_000_000,165_000_000_000,512_000_000_000,23);
        tile.Refresh();
        var originalSize=tile.Size;
        foreach(var sample in new[]{new Size(260,248),new Size(420,400),new Size(500,520)})
        {
            tile.Size=sample;
            using var image=new Bitmap(sample.Width,sample.Height);
            using(var graphics=Graphics.FromImage(image))typeof(DashboardTile).GetMethod("OnPaint",Fields)!.Invoke(tile,[new PaintEventArgs(graphics,new Rectangle(Point.Empty,sample))]);
            image.Save(Path.Combine(evidence,$"system-storage-{sample.Width}x{sample.Height}.png"));
        }
        tile.Size=originalSize;
        var iconPath=Path.ChangeExtension(typeof(RecorderWindow).Assembly.Location,".exe");
        if(!File.Exists(iconPath))iconPath=Environment.ProcessPath!;
        // Use an isolated tile so a live game-detection event cannot replace
        // the fixture's executable identity while Windows loads its icon.
        using var iconTile=new DashboardTile("System & storage","\uE9D9",DashboardTile.Kind.Health){SummaryOnly=true,Size=new(420,400)};
        iconTile.SetDetectedGame("Icon fixture",iconPath);
        await Field<Task>(iconTile,"_gameIconJob").WaitAsync(TimeSpan.FromSeconds(5));
        Check(Field<Bitmap?>(iconTile,"_gameIcon") is not null,"Installed executable icon did not load.");
        var iconVersion=Field<int>(iconTile,"_gameIconVersion");iconTile.SetDetectedGame("Icon fixture",iconPath);
        Check(Field<int>(iconTile,"_gameIconVersion")==iconVersion,"FPS updates reloaded the game icon.");
        await iconTile.StopGameIconAsync();
        var metrics=new AutomaticGameMetrics();
        metrics.Update(new GameTarget(Environment.ProcessId,DateTime.Now,"Icon fixture"){ExecutablePath=iconPath},false,false,"fixture",false,false);
        Check(metrics.State.ExecutablePath==iconPath,"Game icon identity was lost while FPS sampling was disabled.");await metrics.StopAsync();
        using(var picture=UiTransition.Snapshot(tile))picture!.Image.Save(Path.Combine(evidence,"system-storage.png"));
        Check(tile.Height>=248,"Home widget shrank below its supported layout.");
    }

}
