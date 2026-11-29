using System.Reflection;
using System.Security.Cryptography;
using InstantReplay.Tray;

internal static class EditorScrubRangeChecks
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static void Require(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        var clip=window.Gallery.Clips.First();var original=SHA256.HashData(File.ReadAllBytes(clip.Path));
        await Task.Delay(350);window.OpenClip(clip);await window.PreviewLoad;
        var preview=window.Preview;var timeline=window.Editor.Timeline;preview.Pause();
        Console.WriteLine($"Range fixture: state={window.WindowState}, visible={window.Visible}, path={preview.LoadedPath}, duration={preview.Duration}");
        var until=DateTime.UtcNow.AddSeconds(10);
        while(window.WindowState!=FormWindowState.Minimized&&preview.LoadedPath is not null&&timeline.Duration==TimeSpan.Zero&&DateTime.UtcNow<until)await Task.Delay(20);
        Require(window.WindowState!=FormWindowState.Minimized&&preview.Duration>TimeSpan.Zero,"Keep the scrub check visible while its video loads");
        var frames=(long[])typeof(WaveformTimeline).GetField("_frameTimes",Flags)!.GetValue(timeline)!;
        Require(frames.Length>30,"Missing source frame index");
        var wheel=typeof(WaveformTimeline).GetMethod("OnMouseWheel",Flags)!;var report=new List<string>();
        var media=(System.Windows.Controls.MediaElement)typeof(ClipPreview).GetField("_media",Flags)!.GetValue(preview)!;
        var host=window.Controls.Find("VideoSurface",true).Single();var edits=System.Text.Json.JsonSerializer.Serialize(window.Editor.CurrentEdit);
        for(var cycle=1;cycle<=2;cycle++)
        {
            preview.Seek(TimeSpan.FromTicks(frames[0]));
            foreach(var direction in new[]{1,-1})
            {
                for(var step=1;step<frames.Length;step++)
                {
                    wheel.Invoke(timeline,[new HandledMouseEventArgs(MouseButtons.None,0,350,80,-120*direction)]);
                    var expected=frames[direction>0?step:frames.Length-1-step];
                    Require(preview.Position.Ticks==expected&&timeline.Position.Ticks==expected,$"Actual editor stalled/lost precision at cycle {cycle}, direction {direction}, step {step}: preview={preview.Position.Ticks}, timeline={timeline.Position.Ticks}, expected={expected}");
                    if(step%32==0)await Task.Delay(1);
                }
                await Task.Delay(180);
                Require(Math.Abs((media.Position-preview.Position).TotalSeconds)<.12,"Decoder did not reach the scrub endpoint");
                var luma=Luma();if(clip.Name.Contains("ramp"))Require(direction>0?luma>170:luma<80,$"Displayed endpoint did not update: {luma}");
                report.Add($"Cycle {cycle}, {(direction>0?"end":"start")}: {frames.Length-1} exact wheel steps; timeline/preview {preview.Position.Ticks} ticks; decoder {media.Position.Ticks} ticks; displayed luminance {luma}.");
                for(var i=0;i<12;i++)wheel.Invoke(timeline,[new HandledMouseEventArgs(MouseButtons.None,0,350,80,-120*direction)]);
                Require(preview.Position.Ticks==(direction>0?frames[^1]:frames[0]),"Overscroll moved outside source frames");
                Save($"cycle-{cycle}-{(direction>0?"end":"start")}.png");
            }
        }
        Require(edits==System.Text.Json.JsonSerializer.Serialize(window.Editor.CurrentEdit)&&original.SequenceEqual(SHA256.HashData(File.ReadAllBytes(clip.Path))),"Scrubbing altered edits or source video");
        File.WriteAllLines(Path.Combine(evidence,"full-editor-range.txt"),report);foreach(var line in report)Console.WriteLine(line);
        Console.WriteLine("PASS complete editor wheel traversal and immediate reversal, repeated endpoints/overscroll, exact preview feedback, decoded/displayed endpoints and source/edit preservation");
        int Luma(){using var image=new Bitmap(8,8);using(var g=Graphics.FromImage(image))g.CopyFromScreen(host.PointToScreen(new(host.Width/2,host.Height/2)),Point.Empty,image.Size);return (int)Enumerable.Range(0,64).Average(i=>image.GetPixel(i%8,i/8).G);}
        void Save(string name){using var image=new Bitmap(window.Width,window.Height);using(var g=Graphics.FromImage(image))g.CopyFromScreen(window.Location,Point.Empty,image.Size);image.Save(Path.Combine(evidence,name));}
    }
}
