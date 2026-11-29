using System.Reflection;
using InstantReplay.Tray;
internal static class TrimPolishChecks
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]private static extern nint SendMessage(nint hwnd,uint msg,nint wparam,nint lparam);
    private const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    private static T Field<T>(object o,string n)=>(T)o.GetType().GetField(n,F)!.GetValue(o)!;
    private static void Check(bool b,string s){if(!b)throw new InvalidDataException(s);}
    internal static async Task RunAsync(RecorderWindow w,string evidence)
    {
        w.ClientSize=new(1312,864);w.Location=new(40,40);await Task.Delay(150);
        var transition=Field<UiTransition>(w,"_transition");var side=w.Controls.Find("Sidebar",true).Single();
        var gallery=w.Controls.Find("DashboardSavedClips",true).OfType<ClipGallery>().Single();var clip=w.Gallery.Clips.First();
        var capture=Field<Panel>(w,"_captureBar");
        var trimOnly = Environment.GetEnvironmentVariable("BREADCLIP_TRIM_ONLY") == "1";
        if (!trimOnly)
        {
        var before=gallery.VisibleClipBounds(clip);var heightBefore=capture.Height;var galleryBefore=gallery.PointToScreen(Point.Empty);
        w.Controls.Find("ToggleSidebar",true).OfType<Button>().Single().PerformClick();await transition.Completion;
        var after=gallery.VisibleClipBounds(clip);
        File.WriteAllText(Path.Combine(evidence,"home-geometry.txt"),$"before={before} after={after}; gallery {galleryBefore}->{gallery.PointToScreen(Point.Empty)}; capture {heightBefore}->{capture.Height}");
        Check(before is{} first&&after is{} last&&first.Y==last.Y&&first.Height==last.Height,"Home cards moved vertically during a horizontal sidebar resize.");
        Save("home.png");
        }
        w.OpenClip(clip);await w.PreviewLoad.WaitAsync(TimeSpan.FromSeconds(45));w.Preview.Pause();await w.Editor.ShowSectionAsync(1);
        var start=Field<NumericUpDown>(w.Editor,"_start");var end=Field<NumericUpDown>(w.Editor,"_end");start.Value=.5m;end.Value=2;
        var t=w.Editor.Timeline;w.Preview.Seek(TimeSpan.FromSeconds(1.95));
        if (t.Duration > TimeSpan.FromSeconds(30)) t.Zoom = 16;
        int X(double seconds)=>(int)Math.Round((float)typeof(WaveformTimeline).GetMethod("X",F)!.Invoke(t,[seconds])!);
        void Mouse(string method, MouseEventArgs e)
        {
            var message = method == "OnMouseDown" ? 0x201u : method == "OnMouseUp" ? 0x202u : 0x200u;
            SendMessage(t.Handle, message, method == "OnMouseUp" ? 0 : 1, (nint)((e.Y << 16) | (e.X & 65535)));
        }
        var applyDrag = typeof(WaveformTimeline).GetMethod("ApplyDrag", F)!;
        var updates = new List<double>();
        void Changed(TimeSpan _, TimeSpan rightEdge) => updates.Add(rightEdge.TotalSeconds);
        t.TrimChanged += Changed;
        var paintWidths = new List<int>();
        void RecordPaint(object? _, PaintEventArgs frame) => paintWidths.Add(frame.ClipRectangle.Width);
        t.Paint += RecordPaint;
        Mouse("OnMouseDown",new(MouseButtons.Left,1,X(2),45,0));
        for(var i=1;i<=12;i++)
        {
            for(var j=0;j<5;j++)Mouse("OnMouseMove",new(MouseButtons.Left,0,X(2+i*.06+j*.001),45,0));
            applyDrag.Invoke(t, null);
            Check(Math.Abs(t.Position.TotalSeconds - 1.95) < .01, "Playhead moved while trimming within its range.");
        }
        Mouse("OnMouseUp",new(MouseButtons.Left,1,X(2.724),45,0));await Task.Delay(120);
        t.TrimChanged -= Changed;
        t.Paint -= RecordPaint;
        File.WriteAllText(Path.Combine(evidence, "trim-paint-widths.txt"), $"Timeline {t.Width}px. Paints: {string.Join(", ", paintWidths)}");
        File.WriteAllText(Path.Combine(evidence, "trim-positions.txt"), string.Join("\n", updates));
        Check(updates.Count > 5 && updates.Zip(updates.Skip(1), (a,b) => b >= a).All(x => x), "Trim edge skipped or reversed during drag.");
        Check(Math.Abs(w.Preview.Position.TotalSeconds - 1.95) < .01, "Trim release jumped to an edge despite keeping the playhead in range.");
        Check(Math.Abs((double)end.Value - 2.724) < .08, "Trim release did not commit the final pointer position.");
        Mouse("OnMouseDown", new(MouseButtons.Left, 1, X((double)end.Value), 45, 0));
        Mouse("OnMouseMove", new(MouseButtons.Left, 0, X(1.6), 45, 0));
        applyDrag.Invoke(t, null);
        Check(Math.Abs(t.Position.TotalSeconds - 1.95) < .01, "Playhead jumped before the trim edge was released.");
        Mouse("OnMouseUp", new(MouseButtons.Left, 1, X(1.6), 45, 0));
        await Task.Delay(180);
        var media=Field<System.Windows.Controls.MediaElement>(w.Preview,"_media");
        Check(Math.Abs(w.Preview.Position.TotalSeconds-(double)end.Value)<.01 &&
            Math.Abs(t.Position.TotalSeconds-(double)end.Value)<.01 &&
            Math.Abs((media.Position-w.Preview.Position).TotalSeconds)<.12,
            "Playhead or decoder did not clamp to the new trim end.");
        Check(w.Preview.Region is{} rounded&&!rounded.IsVisible(0,0),"Composite video/transport background still has a square corner.");

        for (var trial = 0; trial < 6; trial++)
        {
            start.Value = 0.6m + trial * 0.1m;
            end.Value = start.Value + 0.7m;
            var inPoint = TimeSpan.FromSeconds((double)start.Value);
            var outPoint = TimeSpan.FromSeconds((double)end.Value);
            var positions = new List<TimeSpan>();
            void TrackPosition(TimeSpan position) => positions.Add(position);
            w.Preview.Seek(outPoint - TimeSpan.FromMilliseconds(5));
            w.Preview.Seek(outPoint);
            w.Preview.PositionChanged += TrackPosition;
            try
            {
                w.Preview.Play();
                Check(positions.Count > 0 && Math.Abs((t.Position - inPoint).TotalSeconds) < .06,
                    "Restart did not immediately report the trimmed start.");
                var deadline = DateTime.UtcNow.AddSeconds(3);
                while (DateTime.UtcNow < deadline && w.Preview.IsPlaying &&
                    w.Preview.Position < inPoint + TimeSpan.FromMilliseconds(70))
                    await Task.Delay(15);
                Check(w.Preview.IsPlaying && w.Preview.Position >= inPoint + TimeSpan.FromMilliseconds(70),
                    "Playhead did not advance from the trimmed start.");
                Check(media.Position >= inPoint - TimeSpan.FromMilliseconds(35),
                    "Decoder played before the trimmed start.");
                Check(positions.All(position => position >= inPoint && position <= outPoint),
                    "Playback reported a position outside the trim.");
                w.Preview.Pause();
                var resume = w.Preview.Position;
                w.Preview.Play();
                Check(w.Preview.Position >= resume, "Resuming within the trim moved the playhead backwards.");
                w.Preview.Pause();
            }
            finally { w.Preview.PositionChanged -= TrackPosition; }
        }
        Console.WriteLine("PASS six trimmed playback restarts and resumes, immediate playhead and decoder position.");
        if (trimOnly)
        {
            Console.WriteLine($"PASS {updates.Count} monotonic trim updates, stable playhead and final decoder clamp.");
            return;
        }
        var controls=w.Controls.Find("TimelineControls",true).Single();var tags=w.Controls.Find("ShowAudioTracks",true).Single();
        Check(tags.PointToScreen(new(0,tags.Height)).Y+2<=controls.PointToScreen(new(0,controls.Height)).Y,"Track button bottom is clipped.");
        Save("trim.png");
        for(var i=0;i<2;i++){w.Controls.Find("MoveEditorTools",true).OfType<Button>().Single().PerformClick();await transition.Completion;}
        side.Controls.OfType<Button>().Single(b=>b.Text=="Clips").PerformClick();await transition.Completion;await Task.Delay(400);
        Check(Field<Button>(w,"_capturePopoutButton").Visible,"Clips is missing the capture pop-out.");Save("clips.png");
        var root=Field<TableLayoutPanel>(w,"_root");var corner=root.PointToScreen(new(14,12));
        Color Pixel(){using var pixel=new Bitmap(1,1);using(var g=Graphics.FromImage(pixel))g.CopyFromScreen(corner,Point.Empty,new Size(1,1));return pixel.GetPixel(0,0);}
        var expected=Pixel();var cornerFrames=0;var mismatch=0;
        void Presented(object? o,EventArgs e){if(transition.Kind!=NavigationMotion.Page)return;var actual=Pixel();if(Math.Abs(actual.R-expected.R)+Math.Abs(actual.G-expected.G)+Math.Abs(actual.B-expected.B)>20)mismatch++;cornerFrames++;}
        transition.FramePresented+=Presented;
        foreach(var page in new[]{"Settings","Customisation","Home"}){side.Controls.OfType<Button>().Single(b=>b.Text==page).PerformClick();await transition.Completion;}
        transition.FramePresented-=Presented;
        Check(cornerFrames>12&&mismatch==0,$"Page corner moved: {mismatch}/{cornerFrames} displayed samples.");
        File.WriteAllText(Path.Combine(evidence,"page-corner.txt"),$"{cornerFrames} displayed page-corner samples; {mismatch} mismatches against stationary content corner.");
        Console.WriteLine("PASS monotonic trim movement across 60 pointer moves, stable playhead and clamp on release, button border clearance, docking and Clips pop-out. Home geometry recorded.");
        void Save(string n){w.Refresh();using var b=new Bitmap(w.Width,w.Height);using(var g=Graphics.FromImage(b))g.CopyFromScreen(w.Location,Point.Empty,b.Size);b.Save(Path.Combine(evidence,n));}
    }
}

