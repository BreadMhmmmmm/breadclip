using InstantReplay.Tray;

internal static class PaneVisualChecks
{
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        var timing=new List<string>();
        window.ClientSize=new(1900,1120);window.Preview.Pause();
        var motion=window.Controls.OfType<UiTransition>().Single();
        if(!window.InspectorExpanded){window.ToggleInspector();await window.InspectorMotion;}
        await window.Editor.ShowSectionAsync(1);window.Editor.OpenTool("Filters");
        foreach(var right in new[]{false,true})
        {
            if(window.InspectorOnRight!=right){window.Controls.Find("MoveEditorTools",true).OfType<Button>().Single().PerformClick();await motion.Completion;await Task.Delay(50);}
            foreach(var opening in new[]{false,true})
            {
                var frames=new List<Bitmap>();var count=0;
                var watch=new System.Diagnostics.Stopwatch();double? response=null;var initialWidth=window.Editor.Width;
                var bounds=new Rectangle(window.Left+(right?window.Width-950:50),window.Top+65,Math.Min(900,window.Width-60),Math.Min(800,window.Height-100));
                void Frame(object? sender,EventArgs args)
                {
                    if(response is null&&motion.InspectorWidth is {} extent&&Math.Abs(extent-initialWidth)>1)response=watch.Elapsed.TotalMilliseconds;
                    if(++count%2!=0||frames.Count>=12)return;
                    var bitmap=new Bitmap(bounds.Width,bounds.Height);
                    using(var g=Graphics.FromImage(bitmap))g.CopyFromScreen(bounds.Location,Point.Empty,bounds.Size);
                    frames.Add(bitmap);
                }
                motion.FramePresented+=Frame;watch.Start();window.ToggleInspector();await window.InspectorMotion;motion.FramePresented-=Frame;
                if(response is null||response>1000)throw new InvalidDataException("Pane preparation exceeded its response budget.");
                timing.Add($"side={right} opening={opening} response={response:F1}ms before={motion.BeforeCaptureMilliseconds:F1}ms after={motion.SnapshotMilliseconds:F1}ms ready={motion.ReadyMilliseconds:F1}ms");
                if(window.InspectorExpanded!=opening)throw new InvalidDataException("Pane transition did not reach its requested state.");
                for(var i=0;i<frames.Count;i++){using var frame=frames[i];frame.Save(Path.Combine(evidence,$"pane-{(right?"right":"left")}-{(opening?"open":"close")}-{i:00}.png"));}
                await Task.Delay(180);
            }
        }
        var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
        var pageMotion=(UiTransition)typeof(PreviewEditor).GetField("_sectionMotion",flags)!.GetValue(window.Editor)!;
        await window.Editor.ShowSectionAsync((int)ClipToolSection.Audio);window.Editor.OpenTool("Sound effects");
        async Task Navigate(string name,string title)
        {
            var frames=new List<Bitmap>();var presented=0;
            void Frame(object? sender,EventArgs args)
            {
                if(++presented%2!=0||frames.Count>=10)return;
                var bounds=window.Editor.RectangleToScreen(window.Editor.ClientRectangle);
                var bitmap=new Bitmap(bounds.Width,bounds.Height);
                using(var graphics=Graphics.FromImage(bitmap))graphics.CopyFromScreen(bounds.Location,Point.Empty,bounds.Size);
                frames.Add(bitmap);
            }
            pageMotion.FramePresented+=Frame;
            var button=(RoundedButton)window.Controls.Find("Show"+name+"Tracks",true).Single();
            if(button.Emphasized){button.PerformClick();await window.TimelineTransition;}
            button.PerformClick();await window.TimelineTransition;
            await Task.Delay(30);await window.Editor.SectionTransition;
            pageMotion.FramePresented-=Frame;
            if(presented<3)throw new InvalidDataException("Tool navigation skipped its animated transition: "+name+" frames="+presented+" selected="+window.Editor.SelectedSection+" kind="+pageMotion.Kind+" cancelled="+pageMotion.LastCancellationReason);
            var card=window.Controls.Find("ToolGroup"+title,true).OfType<EditorToolGroup>().Single();
            if(!card.Expanded)throw new InvalidDataException("Destination card is collapsed: "+name);
            for(var i=0;i<frames.Count;i++){using var frame=frames[i];frame.Save(Path.Combine(evidence,$"tool-{name}-{i:00}.png"));}
        }
        await Navigate("Filters","Filters");
        var speed=window.Controls.Find("ToolGroupSpeed",true).OfType<EditorToolGroup>().Single();speed.SetExpanded(false,animate:false);
        await Navigate("Speed","Speed");
        var preview = window.Preview;
        var end = preview.Duration;
        preview.Seek(end - TimeSpan.FromMilliseconds(300));
        preview.Play();
        for (var attempt = 0; preview.IsPlaying && attempt < 100; attempt++) await Task.Delay(20);
        var timeline = window.Editor.Timeline;
        if (preview.IsPlaying || preview.Position != end || timeline.Position != end)
            throw new InvalidDataException("Playback did not settle on the end of the timeline.");
        var cursor = timeline.CursorBounds(timeline);
        if (cursor.X + 8 > cursor.Right || cursor.Right > timeline.Width)
            throw new InvalidDataException("The timeline does not reserve space for the full endpoint playhead.");
        Console.WriteLine("PASS natural playback end and trailing playhead clearance.");
        File.WriteAllLines(Path.Combine(evidence,"pane-timing.txt"),timing);
        Console.WriteLine(string.Join(Environment.NewLine,timing));
        Console.WriteLine("PASS actual-screen opening/closing on both dock sides, prepared Audio-to-Video slide and same-page Speed disclosure.");
    }
}
