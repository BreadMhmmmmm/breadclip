using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using InstantReplay.Poc.Audio;
using InstantReplay.Tray;

internal static class MixerTimelineChecks
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint WindowFromPoint(Point p);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint GetAncestor(nint h,uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern void mouse_event(uint flags,uint x,uint y,uint data,nuint extra);
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name,Flags)!.GetValue(owner)!;
    private static void Require(bool ok, string why) { if (!ok) throw new InvalidDataException(why); }
    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        var report = new List<string>();
        var gallery = window.Gallery; var source = gallery.Clips.First();
        var sourceHash = SHA256.HashData(File.ReadAllBytes(source.Path));
        var mainTransition = window.Controls.OfType<UiTransition>().Single();
        var sidebar = window.Controls.Find("Sidebar",true).Single();
        sidebar.Controls.OfType<Button>().Single(b=>b.Text=="Clips").PerformClick(); await mainTransition.Completion;
        var dated = Path.Combine(evidence,"dated"); Directory.CreateDirectory(dated);
        var tiny = Path.GetFullPath("gameplay-validation/20261104-100-full-range-scrub/ramp-range-visible/Clips/time-ramp.mp4");
        var clips = Enumerable.Range(0,24).Select(i=>
        {
            var path = Path.Combine(dated,$"Replay-{i:00}.mp4");File.Copy(File.Exists(tiny)?tiny:source.Path,path);
            return new SavedClip(path,Path.GetFileName(path),DateTime.Today.AddDays(-i/8),new FileInfo(path).Length);
        }).ToArray();
        gallery.SetClips(clips); await gallery.PrepareVisibleThumbnailsAsync();
        Rectangle Card(int i) => (Rectangle)typeof(ClipGallery).GetMethod("CardBounds",Flags)!.Invoke(gallery,[i])!;
        int Hit(Point p) => (int)typeof(ClipGallery).GetMethod("Hit",Flags)!.Invoke(gallery,[p])!;
        foreach (var width in new[]{1060,1560})
        {
            window.ClientSize=new(width,900);await Task.Delay(150);gallery.AutoScrollPosition=Point.Empty;
            gallery.SetSelectionMode(true);gallery.SelectAll();
            var selected=gallery.MarkedClips.Count;
            var start=Card(0);Button("ClipsGridView").PerformClick();
            Require(gallery.Reflowing && Card(0)==start,"Date/grid jumped before its first animation frame");
            var samples=new List<int>();var time=Stopwatch.StartNew();var saved=0;
            while(gallery.Reflowing&&time.ElapsedMilliseconds<2000)
            {
                var r=Card(0);samples.Add(r.Top);
                Require(Hit(new(r.Left+20,r.Top+30+gallery.AutoScrollPosition.Y))==0,"Reflow hit targets do not follow cards");
                if(saved<3&&time.ElapsedMilliseconds>=saved*120){Save($"grid-reflow-{width}-{saved++}.png");}
                await Task.Delay(16);
            }
            Require(samples.Distinct().Count()>8&&samples.Zip(samples.Skip(1),(a,b)=>b<=a).All(b=>b),"Cards did not move smoothly towards the grid");
            Require(Card(0).Top==0&&gallery.MarkedClips.Count==selected,"Grid lost cards or selections");
            Button("ClipsDateView").PerformClick();await Task.Delay(90);
            var middle=Card(0);Button("ClipsGridView").PerformClick();Require(Card(0)==middle,"Rapid view reversal jumps");
            await Task.Delay(450);Button("ClipsDateView").PerformClick();await Task.Delay(450);
            Require(!gallery.Reflowing&&Card(0).Top>0,"Date view did not settle");
            report.Add($"Date/grid {width}: {samples.Count} sampled frames, {samples.Distinct().Count()} distinct positions; moving hit targets and reversal continuity passed.");
            gallery.SetSelectionMode(false);
        }
        gallery.SetClips([source]);window.OpenClip(source);await window.PreviewLoad;
        var editor=window.Editor;var timeline=editor.Timeline;var preview=window.Preview;
        var limit=Stopwatch.StartNew();while(timeline.TrackCount<2&&limit.ElapsedMilliseconds<15000)await Task.Delay(30);
        Require(timeline.TrackCount>=2,"Fixture audio did not load");
        var workspace=All(window).OfType<TimelineWorkspace>().Single();
        var trackTransition=workspace.Controls.OfType<UiTransition>().Single();
        var original=timeline.TrackGains.ToDictionary();
        var names=Field<IReadOnlyList<InstantReplay.Poc.Diagnostics.AudioWaveform>>(timeline,"_tracks");
        Require(names.Select(t=>EditorTrackColors.Source(t.Name)).Distinct().Count()==names.Count,"Audio sources share indistinguishable colours");
        foreach(var light in new[]{false,true})
        {
            WindowTheme.Configure(new AppearancePreferences{Theme=light?AppTheme.Light:AppTheme.Dark});await Task.Delay(100);
            await editor.ShowSectionAsync(2);
            var stream=original.Keys.First();var button=(Button)timeline.Controls.Find($"TrackVolume-{stream}",false).Single();
            var beforeOpen=timeline.TrackGains[stream];
            button.PerformClick();await Task.Delay(80);
            var popup=Field<Form>(timeline,"_volumePopup");
            Require(popup.Visible&&timeline.TrackGains[stream]==beforeOpen,"Opening volume popover changed the mix");
            Require(GetAncestor(WindowFromPoint(new Point(popup.Left+popup.Width/2,popup.Top+24)),2)==popup.Handle,"Volume popover is occluded by its owner");
            report.Add($"Popup: bounds={popup.Bounds}, visible={popup.Visible}, owned={popup.Owner==window}");
            using(var popupImage=new Bitmap(popup.Width,popup.Height)){using(var g=Graphics.FromImage(popupImage))g.CopyFromScreen(popup.Location,Point.Empty,popupImage.Size);popupImage.Save(Path.Combine(evidence,$"popup-crop-{light}.png"));}
            Save($"mixer-popup-{(light?"light":"dark")}.png");
            var slider=Field<ModernSlider>(timeline,"_volumeSlider");
            var pointer=Cursor.Position;
            try
            {
                Cursor.Position=slider.PointToScreen(new(slider.Width*3/4,slider.Height/2));mouse_event(2,0,0,0,0);mouse_event(4,0,0,0,0);await Task.Delay(50);
                Require(slider.Value>130&&timeline.TrackGains[stream]>1.3,"Native volume pointer input missed its track");
            }
            finally{mouse_event(4,0,0,0,0);Cursor.Position=pointer;}
            slider.Value=65;
            Require(timeline.TrackGains[stream]==.65&&editor.CurrentEdit.TrackGains![stream]==.65,"Popup gain did not reach preview/export");
            var mute=Field<RoundedButton>(timeline,"_volumeMute");mute.PerformClick();Require(slider.Value==0,"Explicit mute failed");
            mute.PerformClick();Require(slider.Value==65,"Unmute lost last audible volume");
            timeline.SetTrackGain(stream,.72);Require(slider.Value==72,"External audio edit did not sync the popup");
            var keyMessage=Message.Create(popup.Handle,0x100,0,0);object[] keyArgs=[keyMessage,Keys.Escape];
            Require((bool)popup.GetType().GetMethod("ProcessCmdKey",Flags)!.Invoke(popup,keyArgs)!&&!popup.Visible,"Escape did not dismiss the volume card");
            button.PerformClick();popup=Field<Form>(timeline,"_volumePopup");window.Activate();await Task.Delay(50);
            Require(!popup.Visible,"Returning to editor did not dismiss the volume card");
            button.PerformClick();popup=Field<Form>(timeline,"_volumePopup");timeline.Enabled=false;Require(!popup.Visible,"Disabled timeline retained its popup");timeline.Enabled=true;
        }
        WindowTheme.Configure(new AppearancePreferences());
        window.ClientSize=new(1560,950);await Task.Delay(120);
        Save("mixer-wide.png");
        foreach(var name in new[]{"ShowZoomTracks","ShowSpeedTracks","ShowFiltersTracks","ShowFiltersTracks","ShowSpeedTracks","ShowZoomTracks","ShowAudioTracks","ShowAudioTracks"})
        {
            var frames=new List<double>();var clock=Stopwatch.StartNew();
            void Frame(object? sender,EventArgs args){if(trackTransition.Animating)frames.Add(clock.Elapsed.TotalMilliseconds);}
            trackTransition.FramePresented+=Frame;Button(name).PerformClick();await trackTransition.Completion;trackTransition.FramePresented-=Frame;
            Require(!trackTransition.CoversNativeVideo&&frames.Count>=8,$"{name}: missing resize animation frames ({frames.Count})");
            var gaps=frames.Zip(frames.Skip(1),(a,b)=>b-a).Order().ToArray();
            report.Add($"{name}: {frames.Count} paints, p95 gap {gaps[(int)((gaps.Length-1)*.95)]:F2} ms, max paint {trackTransition.MaximumPaintMilliseconds:F2} ms.");
        }
        var reset=editor.Controls.Find("ResetAllEdits",true).OfType<Button>().Single();
        var beforeReset=timeline.TrackGains.ToDictionary();
        foreach(var yes in new[]{false,true})
        {
            bool clicked=false;
            using var timer=new System.Windows.Forms.Timer{Interval=60};
            timer.Tick+=async (_,_)=>
            {
                var dialog=Application.OpenForms.OfType<ResetEditsDialog>().FirstOrDefault();if(dialog is null)return;
                timer.Stop();Require(dialog.AcceptButton==dialog.CancelButton,"Reset dialog defaults to destructive action");
                dialog.Update();await Task.Delay(100);
                Require(GetAncestor(WindowFromPoint(new Point(dialog.Left+dialog.Width/2,dialog.Top+30)),2)==dialog.Handle,"Reset card is occluded by owner");
                Save($"reset-{yes}.png");clicked=true;dialog.Controls.Find(yes?"ConfirmResetEdits":"CancelResetEdits",true).OfType<Button>().Single().PerformClick();
            };
            timer.Start();reset.PerformClick();Require(clicked,"Reset confirmation was not an app dialog");
            Require(timeline.TrackGains.All(t=>Math.Abs(t.Value-(yes?original[t.Key]:beforeReset[t.Key]))<.001),"Reset/cancel changed the wrong gains");
        }
        timeline.Focus();Require(window.TryEditorShortcut(Keys.Control|Keys.Z)&&timeline.TrackGains.All(t=>Math.Abs(t.Value-beforeReset[t.Key])<.001),"Reset is not undoable");
        window.Controls.Find("Trim start in seconds",true).OfType<NumericUpDown>().Single().Value=.2m;
        window.Controls.Find("Trim end in seconds",true).OfType<NumericUpDown>().Single().Value=2.8m;
        await editor.ShowSectionAsync(0);await editor.SaveAsync().WaitAsync(TimeSpan.FromSeconds(60));
        Require(editor.LastExportPath is not null,"No mixer export");
        var layout=ClipAudioLayout.Read(editor.LastExportPath!)!;
        Require(layout.Tracks.Count==names.Count&&layout.Tracks.Zip(names,(a,b)=>Math.Abs(a.Gain-beforeReset[b.Stream])<.001).All(x=>x),"Export did not preserve independent source gains");
        Require(SHA256.HashData(File.ReadAllBytes(source.Path)).SequenceEqual(sourceHash),"Original video changed");
        Require(((RoundedButton)window.Controls.Find("ArrangeHomeLayout",true).Single()).Borderless,"Home pen still has a box");
        report.Add("PASS themed popovers in light/dark, no click-to-mute, bidirectional gain binding, mute restore, hide/disable cleanup, custom cancel/confirm/reset undo, source gains in real exported media and original hash.");
        File.WriteAllLines(Path.Combine(evidence,"mixer-checks.txt"),report);foreach(var line in report)Console.WriteLine(line);
        Button Button(string name)=>(Button)window.Controls.Find(name,true).Single();
        void Save(string name){window.Update();using var image=new Bitmap(window.Width,window.Height);using(var g=Graphics.FromImage(image))g.CopyFromScreen(window.Location,Point.Empty,image.Size);image.Save(Path.Combine(evidence,name));}
    }
    private static IEnumerable<Control> All(Control root)=>new[]{root}.Concat(root.Controls.Cast<Control>().SelectMany(All));
}
