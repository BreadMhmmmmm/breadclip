using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using InstantReplay.Poc.Encoding;
using InstantReplay.Tray;

internal static class EditorWorkspaceChecks
{
    private static readonly BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static T Field<T>(object instance,string name)=>(T)instance.GetType().GetField(name,Flags)!.GetValue(instance)!;
    private static void Require(bool condition,string message){if(!condition)throw new InvalidDataException(message);}
    private static IEnumerable<Control> All(Control c)=>new[]{c}.Concat(c.Controls.Cast<Control>().SelectMany(All));
    private static void Send(Control c,string method,EventArgs e)=>typeof(Control).GetMethod(method,Flags)!.Invoke(c,[e]);
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        var source=window.Gallery.Clips.First(c=>c.Name=="source.mp4");var original=SHA256.HashData(File.ReadAllBytes(source.Path));
        window.OpenClip(source);await window.PreviewLoad;window.Preview.Pause();window.ClientSize=new(1560,950);
        var editor=window.Editor;var transition=Field<UiTransition>(editor,"_sectionMotion");var reports=new List<string>();
        foreach(var section in new[]{1,2,3})
        {
            await editor.ShowSectionAsync(section);await Task.Delay(100);
            var column=Field<FlowLayoutPanel>(editor,section==1?"_tools":section==2?"_audioTools":"_captionTools");
            var cards=column.Controls.OfType<EditorToolGroup>().ToArray();foreach(var c in cards)c.SetExpanded(false,animate:false);
            foreach(var open in new[]{true,false})
            {
                var card=cards[0];Field<Button>(card,"_title").Focus();
                var samples=new List<int>();using var presenting=new ManualResetEventSlim();
                var viewport=Field<SmoothPanel[]>(editor,"_sections")[section];var area=viewport.RectangleToScreen(viewport.ClientRectangle);
                var frames=Task.Run(()=>
                {
                    if(!presenting.Wait(TimeSpan.FromSeconds(4)))throw new InvalidDataException("No tool frames presented");
                    var captures=new List<Bitmap>();var clock=System.Diagnostics.Stopwatch.StartNew();
                    while(clock.ElapsedMilliseconds<290){var image=new Bitmap(area.Width,area.Height);using(var g=Graphics.FromImage(image))g.CopyFromScreen(area.Location,Point.Empty,area.Size);captures.Add(image);Thread.Sleep(14);}return captures;
                });
                void Sample(object? sender,EventArgs e){if(transition.ToolBounds?.GetValueOrDefault(card.Name) is{} r){samples.Add(r.Height);if(transition.Animating)presenting.Set();}}
                transition.FramePresented+=Sample;card.SetExpanded(open);
                await Field<Task>(card,"_expansion");transition.FramePresented-=Sample;
                if(!UiMotion.Enabled)presenting.Set();
                var captures=await frames;for(var i=0;i<captures.Count;i++){using var image=captures[i];image.Save(Path.Combine(evidence,$"motion-{section}-{(open?"open":"close")}-{i:00}.png"));}
                Require(card.Expanded==open&&!transition.CoversNativeVideo,"Tool disclosure did not settle");
                Require(!UiMotion.Enabled||samples.Distinct().Count()>=3,"Tool disclosure skipped intermediate frames");
                Require(samples.Zip(samples.Skip(1),(a,b)=>open?b>=a:b<=a).All(ok=>ok),"Tool disclosure reversed its motion");
                reports.Add($"section {section} {(open?"open":"close")}: {samples.Count} frames, paint <= {transition.MaximumPaintMilliseconds:F2} ms, heights {string.Join(",",samples)}");
            }
            if(cards.Length>1)
            {
                cards[0].SetExpanded(true);await Task.Delay(35);cards[1].SetExpanded(true);await Task.Delay(35);cards[^1].SetExpanded(true);
                await Task.WhenAll(cards.Select(c=>Field<Task>(c,"_expansion")));
                Require(cards[^1].Expanded&&cards.Count(c=>c.Expanded)==1&&!transition.CoversNativeVideo,"Rapid sibling changes left a stale card/cover");
            }
            else cards[0].SetExpanded(true,animate:false);
            window.Invalidate(true);window.Update();await Task.Delay(180);Capture($"section-{section}.png");
        }
        typeof(PreviewEditor).GetMethod("TryEffects",Flags)!.Invoke(editor,[new ZoomSection[]{new(.5,1.5,1.6)},new SpeedSection[]{new(1,2,.5)},new FilterSection[]{new(2,3,VideoFilter.Mono,1)}]);
        var edits=JsonSerializer.Serialize(editor.CurrentEdit);var crop=window.Preview.Crop;
        var tags=new[]{"ShowZoomTracks","ShowSpeedTracks","ShowFiltersTracks","ShowAudioTracks"};
        Require(window.Controls.Find("ShowVideoTracks",true).Length==0&&window.Controls.Find("ShowEffectsTracks",true).Length==0,"Legacy visibility controls remain");
        foreach(var name in tags){var b=window.Controls.Find(name,true).OfType<RoundedButton>().Single();Require(b.Emphasized==(name=="ShowAudioTracks"),"Unexpected default track visibility");if(!b.Emphasized)b.PerformClick();}
        foreach(var name in tags)window.Controls.Find(name,true).OfType<Button>().Single().PerformClick();
        Require(JsonSerializer.Serialize(editor.CurrentEdit)==edits&&editor.Timeline.ContentHeight>=66,"Visibility changed edits or removed Video");
        foreach(var name in tags)window.Controls.Find(name,true).OfType<Button>().Single().PerformClick();
        Require(JsonSerializer.Serialize(editor.CurrentEdit)==edits,"Restoring tracks changed edits");
        var workspace=All(window).OfType<TimelineWorkspace>().Single();var grip=window.Controls.Find("ResizeTimeline",true).Single();
        Require(!workspace.ManuallySized && workspace.TimelineHeight <= 300,
            $"The default editor timeline should stay compact and give video priority: preview={workspace.PreviewHeight}, timeline={workspace.TimelineHeight}.");
        var autoWide=workspace.TimelineHeight;window.ClientSize=new(1060,760);await Task.Delay(160);window.ClientSize=new(1560,950);await Task.Delay(160);
        Require(workspace.TimelineHeight==autoWide,"Automatic sizing did not settle after the toolbar wrapped/unwrapped");
        var start=workspace.TimelineHeight;var point=new Point(grip.Width/2,grip.Height/2);
        Send(grip,"OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,point.X,point.Y,0));Require(grip.Capture,"Resize grip did not capture the pointer");
        Send(grip,"OnMouseMove",new MouseEventArgs(MouseButtons.Left,0,point.X,point.Y-90,0));Send(grip,"OnMouseUp",new MouseEventArgs(MouseButtons.Left,1,point.X,point.Y,0));
        Require(workspace.ManuallySized&&workspace.TimelineHeight>start+30&&!grip.Capture,"Dragging up did not enlarge the timeline");var enlarged=workspace.TimelineHeight;
        foreach(var name in tags)window.Controls.Find(name,true).OfType<Button>().Single().PerformClick();
        Require(workspace.TimelineHeight==enlarged,"Track visibility overwrote manual timeline size");
        foreach(var name in tags)window.Controls.Find(name,true).OfType<Button>().Single().PerformClick();
        foreach(var size in new[]{new Size(1060,760),new Size(1560,950)})
        {
            window.ClientSize=size;await Task.Delay(250);
            var controls=All(window).OfType<TimelineControlsBar>().Single();
            foreach(var name in tags){var tag=window.Controls.Find(name,true).Single();var r=controls.RectangleToClient(tag.RectangleToScreen(tag.ClientRectangle));Require(controls.ClientRectangle.Contains(r),"Timeline tag clipped after resize: "+name);}
            Require(workspace.ClientRectangle.Contains(workspace.RectangleToClient(grip.RectangleToScreen(grip.ClientRectangle))),"Timeline divider escaped its workspace");
            var share=All(editor).OfType<Button>().Single(b=>b.Text=="Compress Clip");var reset=window.Controls.Find("ResetAllEdits",true).Single();
            Require(share.PointToScreen(Point.Empty).Y-reset.PointToScreen(new Point(0,reset.Height)).Y>=16&&reset.Width<share.Width,"Reset is too close or too similar to Share");
            Capture($"timeline-{size.Width}.png");
        }
        Send(grip,"OnDoubleClick",EventArgs.Empty);Require(!workspace.ManuallySized,"Double-click did not restore automatic sizing");
        var automatic=workspace.TimelineHeight;Send(grip,"OnKeyDown",new KeyEventArgs(Keys.Up));Require(workspace.ManuallySized&&workspace.TimelineHeight>automatic,"Keyboard timeline resizing failed");
        Send(grip,"OnKeyDown",new KeyEventArgs(Keys.Home));Require(!workspace.ManuallySized,"Keyboard reset failed");
        Require(window.Preview.Crop==crop&&JsonSerializer.Serialize(editor.CurrentEdit)==edits,"Timeline resizing changed framing or edits");
        window.ToggleInspector();await window.Controls.OfType<UiTransition>().Single().Completion;
        foreach(var c in All(editor).OfType<Button>().Where(c=>c.Visible))
        {
            if(c.Name.StartsWith("EditorTab")||c.Text=="Compress Clip")
            {Require(Math.Abs(c.Left-(editor.ClientSize.Width-c.Right))<=1,"Collapsed control is not centred: "+c.Name+" "+c.Text+" "+c.Bounds+" editor "+editor.ClientSize);Require(c.Parent!.ClientRectangle.Contains(c.Bounds),"Collapsed control clipped by its actual parent");}
        }
        Require(editor.Parent!.ClientSize.Width==PreviewEditor.CollapsedWidth,"Inspector host margins crop the collapsed rail");Capture("collapsed-centred.png");
        window.ToggleInspector();await window.Controls.OfType<UiTransition>().Single().Completion;
        Require(original.SequenceEqual(SHA256.HashData(File.ReadAllBytes(source.Path))),"Editor interactions changed the source file");
        File.WriteAllLines(Path.Combine(evidence,"tool-motion.txt"),reports);foreach(var report in reports)Console.WriteLine(report);
        Console.WriteLine("PASS all tool-section disclosures/reversal, permanent Video and four non-destructive tags, pointer/keyboard timeline resizing, reset separation, centred collapsed controls, responsive bounds and source preservation");
        void Capture(string name){using var bitmap=new Bitmap(window.Width,window.Height);using(var g=Graphics.FromImage(bitmap))g.CopyFromScreen(window.Location,Point.Empty,bitmap.Size);bitmap.Save(Path.Combine(evidence,name));}
    }
}
