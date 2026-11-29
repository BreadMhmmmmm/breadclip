using System.Reflection;
using System.Security.Cryptography;
using InstantReplay.Tray;

internal static class EditorUsabilityChecks
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static IEnumerable<Control> All(Control c)=>new[]{c}.Concat(c.Controls.Cast<Control>().SelectMany(All));
    private static void Require(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    private static T Field<T>(object value,string name)=>(T)value.GetType().GetField(name,Flags)!.GetValue(value)!;
    private static void Send(Control c,string method,EventArgs e)=>typeof(Control).GetMethod(method,Flags)!.Invoke(c,[e]);
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        var source=window.Gallery.Clips.First(c=>c.Name=="source.mp4");var original=SHA256.HashData(File.ReadAllBytes(source.Path));
        var preview=window.Preview;var editor=window.Editor;var timeline=editor.Timeline;await OpenSavedClip();
        var report=new List<string>();
        foreach(var name in new[]{"ShowZoomTracks","ShowSpeedTracks","ShowFiltersTracks","ShowAudioTracks"})
        {
            var tag=window.Controls.Find(name,true).OfType<RoundedButton>().Single();var visible=name=="ShowAudioTracks";
            Require(tag.Emphasized==visible&&tag.Glyph==(visible?"\uE890":"\uE891"),"Default visibility/icon differs: "+name);
            var edits=System.Text.Json.JsonSerializer.Serialize(editor.CurrentEdit);tag.PerformClick();
            Require(tag.Glyph==(visible?"\uE891":"\uE890")&&System.Text.Json.JsonSerializer.Serialize(editor.CurrentEdit)==edits,"Toggle changed edits or lost crossed eye");tag.PerformClick();
        }
        preview.Pause();var positions=new List<double>();void Position(TimeSpan t)=>positions.Add(t.TotalSeconds);
        preview.PositionChanged+=Position;
        foreach(var seconds in new[]{.2,.6,1d,1.4,1.8,2.2,2.6})
        {preview.Seek(TimeSpan.FromSeconds(seconds));Require(Math.Abs(preview.Position.TotalSeconds-seconds)<.001,$"Paused seek {seconds} reports {preview.Position}, duration {preview.Duration}, playing {preview.IsPlaying}");await Task.Delay(5);}
        await Task.Delay(100);Require(positions.Zip(positions.Skip(1),(a,b)=>b>=a).All(v=>v),"Forward scrub jumped backwards");
        positions.Clear();
        foreach(var seconds in new[]{2.6,2.2,1.8,1.4,1d,.6,.2}){preview.Seek(TimeSpan.FromSeconds(seconds));await Task.Delay(5);}
        await Task.Delay(100);Require(positions.Zip(positions.Skip(1),(a,b)=>b<=a).All(v=>v),"Backward scrub jumped forwards");
        preview.Seek(TimeSpan.FromSeconds(1));positions.Clear();
        for(var i=0;i<12;i++){Send(timeline,"OnMouseWheel",new HandledMouseEventArgs(MouseButtons.None,0,200,50,-120));await Task.Delay(5);}
        Require(positions.Count>=12&&positions.Zip(positions.Skip(1),(a,b)=>b>=a).All(v=>v)&&preview.Position.TotalSeconds>1.2,"Wheel scrubbing did not progress monotonically");
        positions.Clear();for(var i=0;i<12;i++){Send(timeline,"OnMouseWheel",new HandledMouseEventArgs(MouseButtons.None,0,200,50,120));await Task.Delay(5);}
        Require(positions.Zip(positions.Skip(1),(a,b)=>b<=a).All(v=>v),"Reverse wheel scrubbing jumped forwards");
        preview.PositionChanged-=Position;preview.Seek(TimeSpan.FromSeconds(2));await Task.Delay(120);
        var media=Field<System.Windows.Controls.MediaElement>(preview,"_media");Require(Math.Abs(media.Position.TotalSeconds-2)<.12,"Final requested frame did not reach decoder");
        report.Add("PASS requested paused position, rapid forward/backward seeks, both wheel directions and final decoder target.");
        var ramp=Path.Combine(evidence,"time-ramp.mp4");await Task.Run(()=>CreatorMediaChecks.FixtureVideo(ramp,320,180,false,timeRamp:true));
        await preview.OpenAsync(Path.GetFullPath(ramp),false);preview.Seek(TimeSpan.FromSeconds(.2));await Task.Delay(350);
        var host=window.Controls.Find("VideoSurface",true).Single();var luminance=new List<string>();
        foreach(var direction in new[]{1,-1})
        {
            var samples=new List<int>();
            foreach(var seconds in direction>0?new[]{.2,.6,1d,1.4,1.8,2.2,2.6,3d}:new[]{3d,2.6,2.2,1.8,1.4,1d,.6,.2})
            {
                preview.Seek(TimeSpan.FromSeconds(seconds));
                for(var i=0;i<5;i++){await Task.Delay(16);samples.Add(Luma());}
            }
            await Task.Delay(150);samples.Add(Luma());
            Require(samples.Max()-samples.Min()>40,"Video did not visibly scrub");
            Require(samples.Zip(samples.Skip(1),(a,b)=>direction*(b-a)>=-4).All(v=>v),"Displayed frames scrubbed in the wrong direction: "+string.Join(",",samples));
            luminance.Add($"{(direction>0?"forward":"backward")}: {string.Join(",",samples)}");
        }
        File.WriteAllLines(Path.Combine(evidence,"rendered-scrubbing.txt"),luminance);report.Add("PASS actual displayed time-coded frames move monotonically forward/backward.");
        await OpenSavedClip();preview.Pause();
        var preset=window.Controls.Find("SharingPreset",true).OfType<ComboBox>().Single();
        foreach(var p in preset.Items.OfType<SharingPreset>())Require(preset.GetItemText(p)==p.DisplayName&&p.DisplayName.Contains(p.Native?"(No limit)":" MB)"),"Preset lacks its real size limit: "+p.Name);
        var advanced=window.Controls.Find("ShareAdvancedSettings",true).OfType<EditorToolGroup>().Single();
        foreach(var size in new[]{new Size(1060,760),new Size(1531,978)})
        {
            window.ClientSize=size;await Task.Delay(120);await editor.ShowSectionAsync(0);
            foreach(var expanded in new[]{false,true,false})
            {
                advanced.SetExpanded(expanded);await Field<Task>(advanced,"_expansion");
                foreach(var button in new[]{"ExportVideoCopy","ExportAudio"}.Select(n=>window.Controls.Find(n,true).Single()))
                {
                    var bounds=button.RectangleToScreen(button.ClientRectangle);
                    for(var parent=button.Parent;parent is not null;parent=parent.Parent)
                    {Require(parent.RectangleToScreen(parent.ClientRectangle).Contains(bounds),$"Export action cropped: {button.Name} in {parent.Name}/{parent.GetType().Name}: {bounds}");if(parent==editor)break;}
                    Require(button.Height>=button.Font.Height+12,"Export action too short");
                }
                Save($"export-{size.Width}-{expanded}.png");
            }
        }
        foreach(var section in new[]{1,2,3}){await editor.ShowSectionAsync(section);Require(window.Controls.Find("EditorActions",true).Single().Visible,"Pinned export actions disappeared");Save($"tab-{section}.png");}
        Require(original.SequenceEqual(SHA256.HashData(File.ReadAllBytes(source.Path))),"UI interactions changed source video");
        report.Add("PASS Audio-only defaults/crossed-eye toggles, preset size labels, pinned full export actions with Advanced open/closed at compact/wide sizes, other tabs and source preservation.");
        File.WriteAllLines(Path.Combine(evidence,"usability.txt"),report);foreach(var line in report)Console.WriteLine(line);
        int Luma(){var point=host.PointToScreen(new(host.Width/2-4,host.Height/2-4));using var image=new Bitmap(8,8);using(var g=Graphics.FromImage(image))g.CopyFromScreen(point,Point.Empty,image.Size);return (int)Enumerable.Range(0,64).Average(i=>image.GetPixel(i%8,i/8).G);}
        async Task OpenSavedClip(){window.OpenClip(source);var until=DateTime.UtcNow.AddSeconds(20);while((!window.EditorVisible||preview.LoadedPath!=source.Path||preview.Duration<=TimeSpan.Zero||timeline.TrackCount==0)&&DateTime.UtcNow<until)await Task.Delay(20);await window.PreviewLoad;Require(preview.LoadedPath==source.Path&&preview.Duration>TimeSpan.Zero&&timeline.TrackCount>0,$"Preview did not finish opening: state={window.WindowState}, visible={window.Visible}, editor={window.EditorVisible}, loaded={preview.LoadedPath}, duration={preview.Duration}, tracks={timeline.TrackCount}, expected={source.Path}, pending={Field<Control>(window,"_pendingPage")?.Name}, active={Field<Control>(window,"_activePage")?.Name}");}
        void Save(string name){using var image=new Bitmap(window.Width,window.Height);using(var g=Graphics.FromImage(image))g.CopyFromScreen(window.Location,Point.Empty,image.Size);image.Save(Path.Combine(evidence,name));}
    }
}
