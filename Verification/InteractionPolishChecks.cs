using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using InstantReplay.Tray;

internal static class InteractionPolishChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    internal static async Task RunAsync(RecorderWindow window, string evidence, bool baseline)
    {
        var transition = window.Controls.OfType<UiTransition>().Single();
        using var dispatch=new UiDispatchProbe(transition,Path.Combine(evidence,"dispatch-stalls.txt"));
        var sidebar = window.Controls.Find("Sidebar", true).Single();
        var editor = (PreviewEditor)typeof(RecorderWindow).GetField("_editor", Flags)!.GetValue(window)!;
        var reports = new List<object>();
        Button Button(string name) => (Button)window.Controls.Find(name, true).Single();
        async Task Measure(string name, Action action, Func<Task>? pending = null)
        {
            var frames = new List<double>(); var bounds = new List<RectangleF>();
            var clock = Stopwatch.StartNew(); var accelerated=false;var returnPixelsMatch=false;
            EventHandler sample = (_, _) =>
            {
                frames.Add(clock.Elapsed.TotalMilliseconds); accelerated |= transition.AcceleratedExpansion;
                if (transition.ClipExpansionBounds is {} b) bounds.Add(b);
                if(!baseline && transition.Kind==NavigationMotion.CloseClip)
                {
                    var cover=typeof(UiTransition).GetField("_cover",Flags)!.GetValue(transition)!;
                    if((double)cover.GetType().GetField("_progress",Flags)!.GetValue(cover)!>=1)
                    {
                        var actual=transition.CaptureFrame()!;var expected=transition.CaptureDestination()!;
                        var stride=actual.PixelWidth*4;var a=new byte[stride*actual.PixelHeight];var z=new byte[a.Length];
                        actual.CopyPixels(a,stride,0);expected.CopyPixels(z,stride,0);returnPixelsMatch=true;
                        for(var y=0;y<actual.PixelHeight;y+=17)for(var x=0;x<actual.PixelWidth;x+=17)
                            for(var channel=0;channel<3;channel++)if(transition.ClipExpansionBounds is{} card&&!RectangleF.Inflate(card,2,2).Contains(x,y)&&a[y*stride+x*4+channel]!=z[y*stride+x*4+channel])returnPixelsMatch=false;
                    }
                }
            };
            transition.FramePresented += sample;
            try
            {
                action();
                if (pending is not null) await pending();
                await transition.Completion.WaitAsync(TimeSpan.FromSeconds(8));
            }
            finally { transition.FramePresented -= sample; }
            if (transition.CoversNativeVideo || window.WindowState == FormWindowState.Minimized) throw new InvalidDataException(name + ": stale cover or minimized test.");
            var intervals = frames.Zip(frames.Skip(1), (a,b) => b-a).Order().ToArray();
            var report = new { name, firstPaintMs = frames.FirstOrDefault(), readyMs = transition.ReadyMilliseconds,
                beforeMs = transition.BeforeCaptureMilliseconds, coverMs = transition.CoverCommitMilliseconds, snapshotMs = transition.SnapshotMilliseconds, durationMs = transition.AnimationMilliseconds,
                accelerated, frames = frames.Count, p95Ms = intervals.Length == 0 ? 0 : intervals[(int)((intervals.Length-1)*.95)],
                maxMs = intervals.DefaultIfEmpty().Max(), paintMs = transition.MaximumPaintMilliseconds,
                firstBounds = bounds.FirstOrDefault().ToString(), lastBounds = bounds.LastOrDefault().ToString() };
            reports.Add(report); Console.WriteLine(JsonSerializer.Serialize(report));
            if (!baseline && name.Contains("back") && UiMotion.Enabled)
            {
                if(!returnPixelsMatch)throw new InvalidDataException(name+": final closing frame changes pixels outside its thumbnail.");
                if (bounds.Count < 5 || bounds[0].Width*bounds[0].Height < bounds[^1].Width*bounds[^1].Height * 2) throw new InvalidDataException(name + ": no reverse expansion.");
                for(var i=1;i<bounds.Count;i++) if(bounds[i].Width > bounds[i-1].Width+.5) throw new InvalidDataException("Return expansion reversed direction.");
                var source=(Control)typeof(RecorderWindow).GetField("_clipSource",Flags)!.GetValue(window)!;
                var originClip=(SavedClip)typeof(RecorderWindow).GetField("_clipOriginClip",Flags)!.GetValue(window)!;
                var screen=source is ClipGallery cards?cards.VisibleClipBounds(originClip)!.Value:source.RectangleToScreen(source.ClientRectangle);
                var root=(Control)typeof(RecorderWindow).GetField("_routeSurface",Flags)!.GetValue(window)!;
                var expected=root.RectangleToClient(screen);var actual=Rectangle.Round(bounds[^1]);
                if(actual!=expected)throw new InvalidDataException(name+": return missed its restored thumbnail "+expected+" vs "+actual);
            }
            await Task.Delay(70);
        }
        async Task Page(string name) => await Measure(name, () => sidebar.Controls.OfType<Button>().Single(b => b.Text == name).PerformClick());
        if (Environment.GetEnvironmentVariable("BREADCLIP_MEASURE_HOME_RETURN") == "1")
        {
            var savedHome = window.Controls.Find("DashboardSavedClips", true).OfType<ClipGallery>().Single();
            window.ClientSize = new(1500, 880);
            window.Activate();
            await window.PrepareLaunchAsync();
            await Page("Home");
            await savedHome.PrepareVisibleThumbnailsAsync(waitForCompletion: true);
            var homeClip = savedHome.Clips.First();
            if (savedHome.VisibleClipBounds(homeClip) is null)
                throw new InvalidDataException("The Home fixture has no visible clip card.");
            for (var pass = 0; pass < 3; pass++)
            {
                await Measure($"home-open-{pass}", () => savedHome.SelectPath(homeClip.Path, open: true), () => window.PreviewLoad);
                await Measure($"home-return-{pass}", () => sidebar.Controls.OfType<Button>().Single(b => b.Text == "Home").PerformClick());
            }
            using var image = new Bitmap(window.Width, window.Height);
            using (var graphics = Graphics.FromImage(image))
                graphics.CopyFromScreen(window.Location, Point.Empty, image.Size);
            image.Save(Path.Combine(evidence, "home-return.png"));
            File.WriteAllText(Path.Combine(evidence, "home-return-profile.json"), JsonSerializer.Serialize(reports));
            return;
        }
        foreach (var name in new[] { "Clips", "Home", "Settings", "Customisation", "Home", "Clips" }) await Page(name);
        foreach(var width in new[]{1060,1560})
        {
            window.ClientSize = new(width,850); await Task.Delay(100);
            var clip = window.Gallery.Clips.First(); await window.Gallery.PrepareVisibleThumbnailsAsync();
            await Measure("open-"+width, () => window.Gallery.SelectPath(clip.Path, open:true), () => window.PreviewLoad);
            await Measure("back-"+width, () => Button("BackToLibrary").PerformClick());
        }
        await Page("Home");
        var saved = window.Controls.Find("DashboardSavedClips",true).OfType<ClipGallery>().Single();
        await saved.PrepareVisibleThumbnailsAsync();
        await Measure("home-open",()=>saved.SelectPath(saved.Clips.First().Path,open:true),()=>window.PreviewLoad);
        await Measure("home-back",()=>Button("BackToLibrary").PerformClick());
        if(!baseline)
        {
            var dashboard=(DashboardView)window.Controls.Find("Dashboard",true).Single();
            await Measure("latest-open",()=>typeof(DashboardView).GetMethod("OpenRecent",Flags)!.Invoke(dashboard,null),()=>window.PreviewLoad);
            window.ClientSize=new(1260,850);await Task.Delay(100);
            await Measure("latest-back-resized",()=>Button("BackToLibrary").PerformClick());
        }
        if(!baseline && !window.DashboardVisible) throw new InvalidDataException("Back lost the originating Home page.");
        await Page("Clips"); window.OpenClip(window.Gallery.Clips.First()); await window.PreviewLoad;
        foreach(var section in Enumerable.Range(0,4))
        {
            await editor.ShowSectionAsync(section); await editor.SectionTransition;
            window.Update();
            using var image = new Bitmap(window.Width,window.Height);
            using(var g=Graphics.FromImage(image)) g.CopyFromScreen(window.Location,Point.Empty,image.Size);
            image.Save(Path.Combine(evidence,$"section-{section}.png"));
        }
        if(!baseline)
        {
            await EditorShortcutChecks.RunAsync(window,evidence);
            await AuditControls();
        }
        File.WriteAllText(Path.Combine(evidence,"interactions.json"),JsonSerializer.Serialize(reports,new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine("PASS visible page/open/back interaction audit at compact and wide sizes. Timings measure UI paints, not GPU presentation.");

        async Task AuditControls()
        {
            foreach(var section in Enumerable.Range(0,4))
            {
                await editor.ShowSectionAsync(section);
                var viewport=window.Controls.Find("EditorSection"+section,true).Single();
                var groups=All(viewport).OfType<EditorToolGroup>().Where(g=>!g.HideWhenCollapsed).ToArray();
                foreach(var group in groups)
                {
                    group.SetExpanded(false);await group.Expansion;
                    group.SetExpanded(true);await group.Expansion;
                    if(!group.Expanded || group.MotionRunning)throw new InvalidDataException(group.Title+" disclosure did not settle.");
                    if(group.Width>viewport.ClientSize.Width || group.FlatSection&&group.Padding.Horizontal<12)throw new InvalidDataException(group.Title+" has clipped card bounds.");
                }
            }
            await Page("Customisation");
            var custom=(CustomisationPage)window.Controls.Find("CustomisationPage",true).Single();
            foreach(var section in new[]{1,2,3,4,5,0}) { await custom.ShowSectionAsync(section);if(custom.SelectedSection!=section)throw new InvalidDataException("Customisation tab did not settle."); }
            await Page("Home");
            foreach(var name in new[]{"Home","Clips","Settings"})
            {
                var button=(RoundedButton)sidebar.Controls.OfType<Button>().Single(b=>b.Text==name);
                button.PerformClick();await transition.Completion;await Task.Delay(220);
                using var before=new Bitmap(button.Width,button.Height);button.DrawToBitmap(before,button.ClientRectangle);
                typeof(Control).GetMethod("OnMouseEnter",Flags)!.Invoke(button,[EventArgs.Empty]);await Task.Delay(200);
                using var after=new Bitmap(button.Width,button.Height);button.DrawToBitmap(after,button.ClientRectangle);
                // Far from the animated icon/text, selected hover must be identical.
                var point=new Point(button.Width-9,button.Height/2);
                if(before.GetPixel(point.X,point.Y)!=after.GetPixel(point.X,point.Y))throw new InvalidDataException("Hover ghost on selected "+name);
                typeof(Control).GetMethod("OnMouseLeave",Flags)!.Invoke(button,[EventArgs.Empty]);
            }
            await Page("Home");
            var root=(Control)typeof(RecorderWindow).GetField("_root",Flags)!.GetValue(window)!;
            using(var visible=TransitionSurface.CaptureVisible(root))if(visible is null)throw new InvalidDataException("Visible snapshot fast path unavailable in the unobscured fixture.");
            using(var occluder=new Form{TopMost=true,ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Bounds=root.RectangleToScreen(new Rectangle(20,20,100,80))})
            {
                occluder.Show(window);await Task.Delay(60);
                using var blocked=TransitionSurface.CaptureVisible(root);
                if(blocked is not null)throw new InvalidDataException("Live capture included an overlapping window.");
                occluder.Close();
            }
            window.Activate();
            using(var hidden=new Panel{Visible=false,Bounds=new(40,40,80,60)})
            {
                window.Controls.Add(hidden);_ = hidden.Handle;
                using var invalid=TransitionSurface.CaptureVisible(hidden);
                if(invalid is not null)throw new InvalidDataException("Hidden content captured unrelated visible pixels.");
                window.Controls.Remove(hidden);
            }
            Console.WriteLine("PASS editor disclosures in all four categories, Customisation tabs, selected-hover pixel equality and occlusion-safe snapshot fallback.");
        }
        static IEnumerable<Control> All(Control parent)=>new[]{parent}.Concat(parent.Controls.Cast<Control>().SelectMany(All));
    }
}
