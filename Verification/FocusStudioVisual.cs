using System.Reflection;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Tray;

internal static class FocusStudioVisual
{
    internal static async Task PrepareAsync(string source,string evidence)
    {
        if(Directory.Exists(evidence))throw new IOException("Choose a new visual evidence directory.");
        var fixtures=Path.Combine(evidence,"media");Directory.CreateDirectory(fixtures);
        using var file=File.CreateText(Path.Combine(evidence,"fixture.jsonl"));
        var result=await Mp4Transcoder.EditAsync(source,Path.Combine(fixtures,"source.mp4"),new(TimeSpan.FromSeconds(10),TimeSpan.FromSeconds(40),new()),new JsonLog(file),null,CancellationToken.None);
        var notes=ClipNotes.Read(source);(notes with{Game=string.IsNullOrWhiteSpace(notes.Game)?"Gameplay":notes.Game}).Write(result.Path);
        await LibraryPreview.RunAsync(fixtures,Path.Combine(evidence,"screens"),"focus-design");
    }
    internal static async Task CaptureAsync(RecorderWindow window,string evidence)
    {
        window.OpenClip(window.Gallery.Clips.Single());await window.PreviewLoad;
        using(var initial=new Bitmap(window.Width,window.Height)){using(var g=Graphics.FromImage(initial))g.CopyFromScreen(window.Location,Point.Empty,initial.Size);initial.Save(Path.Combine(evidence,"initial.png"));}
        var editor=window.Editor;var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var applied=(bool)typeof(PreviewEditor).GetMethod("TryEffects",flags)!.Invoke(editor,[new ZoomSection[]{new(8,15,1.6)},new SpeedSection[]{new(10,15,.5)},new FilterSection[]{new(18,23,VideoFilter.Mono,1)}])!;
        if(!applied)throw new InvalidDataException($"Visual effects rejected: duration={window.Preview.Duration}, loaded={window.Preview.LoadedPath}, busy={editor.Busy}, status={((Label)typeof(PreviewEditor).GetField("_status",flags)!.GetValue(editor)!).Text}");
        editor.Timeline.AccessibilityObject.GetChild(2)!.DoDefaultAction();editor.Timeline.AccessibilityObject.GetChild(0)!.DoDefaultAction();
        // Use the actual native preview and transport, including the WPF HWND.
        var sidebar=window.Controls.Find("Sidebar",true).Single();
        if(sidebar.Width>68){window.Controls.Find("ToggleSidebar",true).OfType<Button>().Single().PerformClick();await window.Controls.OfType<UiTransition>().Single().Completion;}
        foreach(var size in new[]{new Size(1531,978),new Size(1060,760),Size.Empty})
        {
            if(size.IsEmpty)window.WindowState=FormWindowState.Maximized;else{window.WindowState=FormWindowState.Normal;window.ClientSize=size;}
            foreach(var section in new[]{0,1})
            {
                await editor.ShowSectionAsync(section);if(section==1)editor.OpenTool("Zoom");window.Preview.Seek(TimeSpan.FromSeconds(12));
                await Task.Delay(650);window.Activate();window.Update();
                if(window.WindowState==FormWindowState.Minimized)throw new InvalidDataException("Keep the visual fixture visible.");
                using var screenshot=new Bitmap(window.Width,window.Height);using(var graphics=Graphics.FromImage(screenshot))graphics.CopyFromScreen(window.Location,Point.Empty,screenshot.Size);
                screenshot.Save(Path.Combine(evidence,$"focus-game-{(size.IsEmpty?"max":size.Width.ToString())}-{section}.png"));
            }
        }
        window.WindowState=FormWindowState.Normal;window.ClientSize=new(1542,971);await Task.Delay(100);
        var share=window.Controls.Find("EditorShareAction",true).Single().Controls.OfType<RoundedButton>().Single();
        typeof(Control).GetMethod("OnMouseEnter",flags)!.Invoke(share,[EventArgs.Empty]);await Task.Delay(150);
        if(UiMotion.Enabled&&!share.ShimmerRunning)throw new InvalidDataException("Share hover shimmer did not start");
        Save("share-shimmer.png");typeof(Control).GetMethod("OnMouseLeave",flags)!.Invoke(share,[EventArgs.Empty]);
        if(share.ShimmerRunning)throw new InvalidDataException("Share hover shimmer did not stop");
        await editor.ShowSectionAsync(0);
        var advanced=window.Controls.Find("ShareAdvancedSettings",true).OfType<EditorToolGroup>().Single();
        advanced.SetExpanded(false,animate:false);
        foreach(var opening in new[]{true,false})
        {
            var region=new Rectangle(advanced.PointToScreen(Point.Empty),new Size(advanced.Width,Math.Min(300,window.Bottom-advanced.PointToScreen(Point.Empty).Y-60)));
            using var ready=new ManualResetEventSlim();using var presenting=new ManualResetEventSlim();
            var transition=(UiTransition)typeof(PreviewEditor).GetField("_sectionMotion",flags)!.GetValue(editor)!;
            void Presented(object? sender,EventArgs e){if(transition.Animating&&transition.Kind==NavigationMotion.Disclosure)presenting.Set();}
            transition.FramePresented+=Presented;
            var captures=Task.Run(()=>
            {
                var frames=new List<Bitmap>();ready.Set();if(!presenting.Wait(TimeSpan.FromSeconds(3)))throw new InvalidDataException("No disclosure frame was presented.");var timer=System.Diagnostics.Stopwatch.StartNew();
                while(timer.ElapsedMilliseconds<330){var frame=new Bitmap(region.Width,region.Height);using(var g=Graphics.FromImage(frame))g.CopyFromScreen(region.Location,Point.Empty,frame.Size);frames.Add(frame);Thread.Sleep(14);}return frames;
            });
            var geometry=new List<string>();
            var clip=(Control)typeof(EditorToolGroup).GetField("_clip",flags)!.GetValue(advanced)!;
            var body=(Control)typeof(EditorToolGroup).GetField("_body",flags)!.GetValue(advanced)!;
            void Sample()=>geometry.Add($"group={advanced.Height} clip={clip.Bounds} body={body.Bounds} visible={body.Visible} motion={advanced.MotionRunning} shown={editor.DisclosureHeight}");
            ready.Wait();UiFrameClock.Current.Subscribe(Sample);advanced.SetExpanded(opening);await editor.SectionTransition;await Task.Delay(60);UiFrameClock.Current.Unsubscribe(Sample);
            File.WriteAllLines(Path.Combine(evidence,$"advanced-{opening}-geometry.txt"),geometry);
            if(UiMotion.Enabled&&!geometry.Any(line=>line.Contains("motion=True")))throw new InvalidDataException("Advanced motion was cancelled by its scrollbar/layout change.");
            var images=await captures;transition.FramePresented-=Presented;File.WriteAllText(Path.Combine(evidence,$"advanced-{opening}-timing.txt"),$"prepare={transition.ReadyMilliseconds:F2}ms render={transition.AnimationMilliseconds:F2}ms maxPaint={transition.MaximumPaintMilliseconds:F2}ms");for(var i=0;i<images.Count;i++){using var frame=images[i];frame.Save(Path.Combine(evidence,$"advanced-{(opening?"open":"close")}-{i:00}.png"));}
        }
        var preset=window.Controls.Find("SharingPreset",true).OfType<ComboBox>().Single();
        preset.SelectedItem=preset.Items.OfType<SharingPreset>().Single(p=>p.Native);await Task.Delay(200);window.Invalidate(true);window.Update();Save("native-preset.png");
        preset.SelectedItem=preset.Items.OfType<SharingPreset>().Single(p=>p.Name=="Discord free");await Task.Delay(200);Save("export-ready.png");
        window.ToggleInspector();await window.Controls.OfType<UiTransition>().Single().Completion;Save("collapsed-sections.png");
        void Save(string name){using var capture=new Bitmap(window.Width,window.Height);using(var g=Graphics.FromImage(capture))g.CopyFromScreen(window.Location,Point.Empty,capture.Size);capture.Save(Path.Combine(evidence,name));}
        Console.WriteLine("PASS actual-display captures, compact/wide/maximized tools, Share shimmer start/stop and collapsed section rail");
    }
}
