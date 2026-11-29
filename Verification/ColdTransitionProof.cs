using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using InstantReplay.Poc;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using InstantReplay.Tray;
using Vortice.MediaFoundation;

// Actual display evidence from a fresh process: rendering callbacks and
// RenderTargetBitmap alone cannot see a white native HWND during first Show.
internal static class ColdTransitionProof
{
    internal static async Task RunAsync(TrayApplicationContext context, RecorderWindow window, string evidence, bool sidebarFirst)
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var sidebar = window.Controls.Find("Sidebar", true).Single();
        var toggle = window.Controls.Find("ToggleSidebar", true).OfType<Button>().Single();
        var inspector = window.Controls.Find("ToggleInspector", true).OfType<Button>().Single();
        var transition = window.Controls.OfType<UiTransition>().Single();
        var wasTopmost = window.TopMost;
        if (transition.CoversNativeVideo || typeof(UiTransition).GetField("_cover", flags)!.GetValue(transition) is not null)
            throw new InvalidOperationException("Cold proof must run before the first compositor window is created.");
        var events = new List<object>();
        try
        {
            window.TopMost = true; window.Activate();
            await context.ApplySettingsAsync(Displays.Enumerate().Single(display => display.IsPrimary), 120, false,
                new AudioMixSettings(0, 0, 0), RecordingQuality.Balanced);
            var session = (RollingSession)typeof(TrayApplicationContext).GetField("_session", flags)!.GetValue(context)!;
            var capture = (ICaptureSource)typeof(RollingSession).GetField("_capture", flags)!.GetValue(session)!;
            var shell = sidebar.Parent!;
            var bounds = shell.RectangleToScreen(shell.ClientRectangle); var display = Screen.PrimaryScreen!.Bounds;
            var framing = new VideoCrop((bounds.Left-display.Left)/(double)display.Width, (bounds.Top-display.Top)/(double)display.Height,
                (bounds.Right-display.Left)/(double)display.Width, (bounds.Bottom-display.Top)/(double)display.Height);
            await Task.Delay(600);
            var start = capture.CurrentTimestamp;
            async Task Action(string name, Action action)
            {
                events.Add(new { name, seconds = capture.CurrentTimestamp.TotalSeconds }); action();
                await transition.Completion.WaitAsync(TimeSpan.FromSeconds(5)); await Task.Delay(200);
            }
            async Task Nav(string page) => await Action(page, () => sidebar.Controls.OfType<Button>().Single(button => button.Text == page).PerformClick());
            if (sidebarFirst) { await Action("cold sidebar close", toggle.PerformClick); await Action("sidebar open", toggle.PerformClick); }
            await Nav("Clips"); await Nav("Settings"); await Nav("Customisation"); await Nav("Home");
            if (!sidebarFirst) { await Action("sidebar close", toggle.PerformClick); await Action("sidebar open", toggle.PerformClick); }
            var beforeEditor = capture.CurrentTimestamp;
            window.OpenClip(window.Gallery.Clips.First()); await window.PreviewLoad; await Task.Delay(200);
            await Action("inspector close", inspector.PerformClick); await Action("inspector open", inspector.PerformClick);
            await Action("inspector close again", inspector.PerformClick); await Action("inspector open again", inspector.PerformClick);
            var end = capture.CurrentTimestamp;
            var saved = await session.SaveAsync(TimeSpan.FromSeconds(30));
            var metadata = ClipMediaAnalysis.Waveforms(saved.Path, CancellationToken.None).Metadata;
            end = end < metadata.Duration ? end : metadata.Duration;
            using var log = File.CreateText(Path.Combine(evidence, "display-export.jsonl"));
            var output = Path.Combine(evidence, "cold-transitions.mp4");
            await Mp4Transcoder.EditAsync(saved.Path, output, new VideoEdit(start, end, framing, 0), new JsonLog(log), null, CancellationToken.None);
            File.WriteAllText(Path.Combine(evidence, "display-events.json"), JsonSerializer.Serialize(new { sidebarFirst,
                start = start.TotalSeconds, end = end.TotalSeconds, beforeEditor = beforeEditor.TotalSeconds,
                uiWidth = bounds.Width, uiHeight = bounds.Height, framing, events }, new JsonSerializerOptions { WriteIndented = true }));
            var report = await Task.Run(() => Inspect(output, evidence));
            Console.WriteLine(report);
        }
        finally { window.TopMost = wasTopmost; }
    }

    internal static string Inspect(string path, string evidence)
    {
        using var runtime = new MediaFoundationRuntime();
        using var attributes = MediaFactory.MFCreateAttributes(1); attributes.Set(SourceReaderAttributeKeys.EnableAdvancedVideoProcessing, 1u).CheckError();
        using var reader = MediaFactory.MFCreateSourceReaderFromURL(path, attributes);
        using var native = reader.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0);
        var sourceSize = native.GetUInt64(MediaTypeAttributeKeys.FrameSize); var width = 960;
        var height = ((int)((uint)sourceSize * width / (double)(sourceSize >> 32))) & ~1;
        reader.SetStreamSelection(SourceReaderIndex.AllStreams, false); reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);
        using var type = MediaFactory.MFCreateMediaType(); type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError();
        type.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.Rgb32).CheckError();
        MediaFactory.MFSetAttributeSize(type, MediaTypeAttributeKeys.FrameSize, (uint)width, (uint)height).CheckError();
        reader.SetCurrentMediaType(SourceReaderIndex.FirstVideoStream, type);
        var pixels = new byte[width*height*4]; var counts = 0; var worst = 0d; var worstAt = 0d;
        var headings = new List<(double Time, byte[] Pixels)>();
        using var eventsDocument = JsonDocument.Parse(File.ReadAllText(Path.Combine(evidence, "display-events.json")));
        var eventsRoot = eventsDocument.RootElement; var recordingStart = eventsRoot.GetProperty("start").GetDouble();
        var homeEvent = eventsRoot.GetProperty("events").EnumerateArray().First(item => item.GetProperty("name").GetString() == "Home").GetProperty("seconds").GetDouble() - recordingStart;
        var afterHome = eventsRoot.GetProperty("events").EnumerateArray().First(item => item.GetProperty("seconds").GetDouble() - recordingStart > homeEvent + .01).GetProperty("seconds").GetDouble() - recordingStart;
        var minimumHomeInk = double.MaxValue;
        // Persistent dark areas: empty header center, sidebar, and footer.
        // UI regions use original desktop pixels, not the downscaled recording's
        // pixels. A 1440p desktop encoded at 1080p otherwise samples the wrong
        // label and can report a blank header even while it is fully visible.
        var uiWidth = eventsRoot.TryGetProperty("uiWidth", out var recordedWidth) ? recordedWidth.GetInt32() : (int)(sourceSize >> 32);
        if (!eventsRoot.TryGetProperty("uiWidth", out _) && File.Exists(Path.Combine(evidence, "recorder.jsonl")))
        {
            var captureWidth = 0;
            foreach (var line in File.ReadLines(Path.Combine(evidence, "recorder.jsonl")))
            {
                using var entry = JsonDocument.Parse(line);
                if (entry.RootElement.GetProperty("name").GetString() == "capture_started")
                    captureWidth = entry.RootElement.GetProperty("data").GetProperty("Width").GetInt32();
            }
            if (captureWidth > 0 && eventsRoot.TryGetProperty("framing", out var crop))
                uiWidth = (int)Math.Round(captureWidth * (crop.GetProperty("Right").GetDouble() - crop.GetProperty("Left").GetDouble()));
        }
        if (uiWidth is < 1 or > 32768) throw new InvalidDataException("Invalid original UI width in display evidence.");
        var scale = width / (double)uiWidth;
        Rectangle Region(int x, int y, int w, int h) => new((int)(x*scale), (int)(y*scale), Math.Max(1,(int)(w*scale)), Math.Max(1,(int)(h*scale)));
        var areas = new[] { new Rectangle(width/2-60, (int)(25*scale), 120, Math.Max(6,(int)(40*scale))),
            Region(5, 50, 15, 200), new Rectangle(0, height-Math.Max(8,(int)(40*scale)), width, Math.Max(6,(int)(30*scale))) };
        while (true)
        {
            using var sample = reader.ReadSample(SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None, out _, out var flags, out _);
            if (sample is not null)
            {
                using var actual = reader.GetCurrentMediaType(SourceReaderIndex.FirstVideoStream);
                var size = actual.GetUInt64(MediaTypeAttributeKeys.FrameSize);
                if ((size >> 32) != (uint)width || (uint)size != (uint)height) throw new InvalidDataException("Display-proof decoder ignored analysis dimensions.");
                var stride = width*4;
                try { stride = unchecked((int)actual.GetUInt32(MediaTypeAttributeKeys.DefaultStride)); } catch (SharpGen.Runtime.SharpGenException) { }
                using var buffer = sample.ConvertToContiguousBuffer(); buffer.Lock(out var pointer, out _, out var length);
                try
                {
                    if (Math.Abs((long)stride)*height > length) throw new InvalidDataException("Invalid decoded display-proof layout.");
                    for (var row = 0; row < height; row++) Marshal.Copy(pointer + (stride >= 0 ? row : height-1-row)*Math.Abs(stride), pixels, row*width*4, width*4);
                }
                finally { buffer.Unlock(); }
                foreach (var area in areas)
                {
                    var bright = 0; var total = 0;
                    for (var y = Math.Max(0,area.Top); y < Math.Min(height,area.Bottom); y+=2)
                        for (var x = Math.Max(0,area.Left); x < Math.Min(width,area.Right); x+=2)
                        { var offset=(y*width+x)*4; if(pixels[offset]>210 && pixels[offset+1]>210 && pixels[offset+2]>210) bright++; total++; }
                    var fraction=bright/(double)Math.Max(1,total);
                    if (fraction>worst) { worst=fraction; worstAt=sample.SampleTime/(double)TimeSpan.TicksPerSecond;
                        Save(pixels,width,height,Path.Combine(evidence,"worst-frame.png")); }
                }
                var heading = Region(212,20,200,38); var values = new List<byte>();
                for (var y=heading.Top;y<heading.Bottom;y+=2) for(var x=heading.Left;x<heading.Right;x+=2)
                { var offset=(y*width+x)*4; values.AddRange([pixels[offset],pixels[offset+1],pixels[offset+2]]); }
                headings.Add((sample.SampleTime/(double)TimeSpan.TicksPerSecond,values.ToArray()));
                var time = sample.SampleTime / (double)TimeSpan.TicksPerSecond;
                var ink = values.Sum(value => Math.Max(0, value - 35));
                if (time >= homeEvent && time < afterHome - .03 && ink < minimumHomeInk)
                { minimumHomeInk = ink; Save(pixels, width, height, Path.Combine(evidence, "home-lowest-ink.png")); File.WriteAllText(Path.Combine(evidence, "home-lowest-ink-time.txt"), time.ToString("F6")); }
                if (counts % 25 == 0) Save(pixels, width, height, Path.Combine(evidence,$"frame-{counts:D4}.png"));
                counts++;
            }
            if ((flags & SourceReaderFlag.EndOfStream) != 0) break;
            if ((flags & SourceReaderFlag.Error) != 0) throw new InvalidDataException("Display-proof decode failed.");
        }
        var report=$"Actual cold-display recording: {counts} decoded frames; worst bright-pixel fraction in persistent dark UI {worst:P2} at {worstAt:F3}s. Video: {path}";
        File.WriteAllText(Path.Combine(evidence,"display-analysis.txt"),report);
        if(counts<200 || worst>.25) throw new InvalidDataException(report+"; cold transition flash/missing display evidence detected.");
        CheckHeadingOrder(headings,evidence);
        return "PASS "+report;
    }
    private static void CheckHeadingOrder(List<(double Time,byte[] Pixels)> frames,string evidence)
    {
        using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(evidence,"display-events.json")));
        var root=document.RootElement;var start=root.GetProperty("start").GetDouble();var editor=root.GetProperty("beforeEditor").GetDouble()-start;
        var events=root.GetProperty("events").EnumerateArray().Select(item=>(Name:item.GetProperty("name").GetString(),Time:item.GetProperty("seconds").GetDouble()-start)).ToArray();
        var reports=new List<string>();
        for(var i=0;i<events.Length;i++)
        {
            if(events[i].Name is not ("Home" or "Clips" or "Settings" or "Customisation"))continue;
            var begin=events[i].Time;var end=Math.Min(editor,i+1<events.Length?events[i+1].Time:editor);
            var before=frames.LastOrDefault(frame=>frame.Time<begin-.02).Pixels??frames[0].Pixels;
            var after=frames.Last(frame=>frame.Time<end-.03).Pixels;
            var difference=before.Zip(after,(a,b)=>(double)b-a).ToArray();var norm=difference.Sum(value=>value*value);
            if(norm<1000)throw new InvalidDataException("Recorded navigation header did not change.");
            double Ink(byte[] pixels)=>pixels.Sum(value=>Math.Max(0,value-35));
            var referenceInk=Math.Min(Ink(before),Ink(after));var minimumInk=double.PositiveInfinity;
            var high=0d;var reversal=0d;var samples=0;
            foreach(var frame in frames.Where(frame=>frame.Time>=begin&&frame.Time<end-.03))
            {
                var value=0d;for(var j=0;j<difference.Length;j++)value+=(frame.Pixels[j]-before[j])*difference[j];
                var progress=Math.Clamp(value/norm,0,1);reversal=Math.Max(reversal,high-progress);high=Math.Max(high,progress);samples++;
                minimumInk=Math.Min(minimumInk,Ink(frame.Pixels)/Math.Max(1,referenceInk));
            }
            reports.Add($"{events[i].Name}: {samples} actual display frames; maximum heading fade reversal {reversal:P2}; minimum heading ink {minimumInk:P1} of reference.");
            if(reversal>.3)throw new InvalidDataException("Destination page appeared then flashed back: "+reports[^1]);
            if(minimumInk<.4)throw new InvalidDataException("Blank/dark transition handoff: "+reports[^1]);
        }
        File.WriteAllLines(Path.Combine(evidence,"heading-order.txt"),reports);
    }
    private static void Save(byte[] pixels,int width,int height,string path)
    {
        using var image=new Bitmap(width,height,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        var data=image.LockBits(new Rectangle(0,0,width,height),System.Drawing.Imaging.ImageLockMode.WriteOnly,image.PixelFormat);
        try { for(var y=0;y<height;y++) Marshal.Copy(pixels,y*width*4,data.Scan0+y*data.Stride,width*4); }
        finally { image.UnlockBits(data); }
        image.Save(path);
    }
}
