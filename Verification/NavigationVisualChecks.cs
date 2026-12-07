using InstantReplay.Tray;

internal static class NavigationVisualChecks
{
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        window.ClientSize=new(1560,900);
        var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        var saved=window.Controls.Find("DashboardSavedClips",true).OfType<ClipGallery>().Single();
        await saved.PrepareVisibleThumbnailsAsync(true);await Task.Delay(300);
        using(var badge=new Bitmap(64,64))
        {
            using(var graphics=Graphics.FromImage(badge))
            {
                graphics.Clear(Color.Black);
                typeof(ClipGallery).GetMethod("DrawSelectionBadge",flags)!.Invoke(saved,[graphics,new Rectangle(0,0,64,64),false]);
            }
            if(badge.GetPixel(23,23).ToArgb()!=Color.Black.ToArgb())throw new InvalidDataException("Home retains a selection badge.");
        }
        var unread=saved.IsUnread;saved.IsUnread=_=>true;
        using(var badge=new Bitmap(64,64))
        {
            using(var graphics=Graphics.FromImage(badge))typeof(ClipGallery).GetMethod("DrawUnread",flags)!.Invoke(saved,[graphics,new Rectangle(0,16,64,48),saved.Clips.First()]);
            if(badge.GetPixel(45,16).ToArgb()!=Color.FromArgb(28,127,72).ToArgb())throw new InvalidDataException("Unread dot lost its green color.");
        }
        saved.IsUnread=unread;
        using(var icons=new Bitmap(144,48))
        {
            using(var graphics=Graphics.FromImage(icons))
            {
                graphics.Clear(Color.FromArgb(22,23,26));
                AppIcons.DrawFrameStep(graphics,new(0,0,48,48),Color.White,false);
                AppIcons.DrawPlayback(graphics,new(48,0,48,48),Color.White,false);
                AppIcons.DrawFrameStep(graphics,new(96,0,48,48),Color.White,true);
            }
            icons.Save(Path.Combine(evidence,"playback-icons.png"));
        }
        using(var icons=new Bitmap(288,96))
        {
            icons.SetResolution(192,192);
            using(var graphics=Graphics.FromImage(icons))
            {
                graphics.Clear(Color.FromArgb(22,23,26));
                AppIcons.DrawFrameStep(graphics,new(0,0,96,96),Color.White,false);
                AppIcons.DrawPlayback(graphics,new(96,0,96,96),Color.White,false);
                AppIcons.DrawFrameStep(graphics,new(192,0,96,96),Color.White,true);
            }
            if(icons.GetPixel(132,48).R<240)throw new InvalidDataException("Playback icon did not scale at 200% DPI.");
            icons.Save(Path.Combine(evidence,"playback-icons-2x.png"));
        }
        var motion=window.Controls.OfType<UiTransition>().Single();
        var toggle=window.Controls.Find("ToggleSidebar",true).OfType<Button>().Single();
        async Task Capture(string name)
        {
            var frames=new List<Bitmap>();var count=0;
            void Frame(object? sender,EventArgs args)
            {
                if(!motion.Animating||++count%3!=0||frames.Count>=10)return;
                var image=new Bitmap(window.ClientSize.Width,window.ClientSize.Height);
                using(var graphics=Graphics.FromImage(image))graphics.CopyFromScreen(window.PointToScreen(Point.Empty),Point.Empty,window.ClientSize);
                frames.Add(image);
            }
            motion.FramePresented+=Frame;toggle.PerformClick();await motion.Completion;motion.FramePresented-=Frame;
            for(var i=0;i<frames.Count;i++){using var frame=frames[i];frame.Save(Path.Combine(evidence,$"{name}-{i:00}.png"));}
        }
        await Capture("home-collapse");await Capture("home-open");
        window.OpenClip(window.Gallery.Clips.First());await window.PreviewLoad;await motion.Completion;window.Preview.Pause();
        await Capture("editor-open");await Capture("editor-collapse");
        if(!window.InspectorExpanded){window.ToggleInspector();await window.InspectorMotion;}
        await window.Editor.ShowSectionAsync(2);
        var master=window.Controls.Find("ToolGroupMastervolume",true).OfType<EditorToolGroup>().Single();
        if(!master.ShowHeader)throw new InvalidDataException("Master volume has no card title.");
        using(var image=new Bitmap(window.Editor.Width,window.Editor.Height))
        {
            using(var graphics=Graphics.FromImage(image))graphics.CopyFromScreen(window.Editor.PointToScreen(Point.Empty),Point.Empty,window.Editor.Size);
            image.Save(Path.Combine(evidence,"audio-header.png"));
        }
        await window.Editor.ShowSectionAsync(1);window.Editor.OpenTool("Filters");await Task.Delay(100);
        var viewport=window.Controls.Find("EditorSection1",true).OfType<SmoothPanel>().Single();viewport.ScrollTo(0);
        var scrollFrames=new List<Bitmap>();var positions=new List<int>();var ticks=0;
        var fade=window.Controls.Find("EditorBottomFade1",true).Single();
        var snapshot=typeof(EditorScrollFade).GetField("_snapshot",flags)!;
        var snapshots=new HashSet<Bitmap>();
        void ScrollFrame()
        {
            positions.Add(-viewport.AutoScrollPosition.Y);
            if(snapshot.GetValue(fade) is Bitmap cached)snapshots.Add(cached);
            if(++ticks%4!=0||scrollFrames.Count>=10)return;
            var image=new Bitmap(viewport.ClientSize.Width,viewport.ClientSize.Height);
            using(var graphics=Graphics.FromImage(image))graphics.CopyFromScreen(viewport.PointToScreen(Point.Empty),Point.Empty,viewport.ClientSize);
            scrollFrames.Add(image);
        }
        UiFrameClock.Current.Subscribe(ScrollFrame);
        for(var burst=0;burst<6;burst++){viewport.ScrollWheel(-120);await Task.Delay(60);}
        await Task.Delay(400);UiFrameClock.Current.Unsubscribe(ScrollFrame);
        if(snapshots.Count>2)throw new InvalidDataException("Editor scroll repeatedly rebuilt its edge snapshot.");
        if(positions.Zip(positions.Skip(1),(a,b)=>b<a).Any(backwards=>backwards))throw new InvalidDataException("Editor scroll reversed during one-direction input.");
        Console.WriteLine($"PASS scroll used {snapshots.Count} cached edge surface(s), with monotonic position.");
        for(var i=0;i<scrollFrames.Count;i++){using var frame=scrollFrames[i];frame.Save(Path.Combine(evidence,$"scroll-{i:00}.png"));}
        File.WriteAllText(Path.Combine(evidence,"scroll-positions.txt"),string.Join(",",positions));
        Console.WriteLine("PASS actual-screen sidebar and editor-scroll captures.");
    }
}
