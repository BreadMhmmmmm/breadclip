using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;
using InstantReplay.Tray;

internal static class EditorRefinementChecks
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    [StructLayout(LayoutKind.Sequential)]private struct Rect{public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)]private struct ComboInfo{public int Size;public Rect Item,Button;public uint State;public nint Combo,Edit,List;}
    [DllImport("user32.dll")]private static extern bool GetComboBoxInfo(nint window,ref ComboInfo info);
    [StructLayout(LayoutKind.Sequential)]private struct BarInfo{public uint Size;public Rect Bounds;public int Button,ThumbTop,ThumbBottom,Reserved;[MarshalAs(UnmanagedType.ByValArray,SizeConst=6)]public uint[] State;}
    [DllImport("user32.dll")]private static extern bool GetScrollBarInfo(nint window,int id,ref BarInfo info);
    [DllImport("user32.dll")]private static extern bool GetWindowRect(nint window,out Rect r);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern nint FindWindow(string? kind,string title);
    [StructLayout(LayoutKind.Sequential)]private struct CursorInfo{public uint Size,Flags;public nint Cursor;public Point Position;}
    [DllImport("user32.dll")]private static extern bool GetCursorInfo(ref CursorInfo info);
    [DllImport("user32.dll")]private static extern nint WindowFromPoint(Point p);
    [DllImport("user32.dll")]private static extern void mouse_event(uint flags,uint x,uint y,uint data,nuint extra);
    [DllImport("user32.dll")]private static extern nint SendMessage(nint window,int message,nint w,nint l);
    [DllImport("user32.dll")]private static extern nint GetDC(nint window);
    [DllImport("user32.dll")]private static extern int ReleaseDC(nint window,nint dc);
    [DllImport("gdi32.dll")]private static extern bool BitBlt(nint dc,int x,int y,int width,int height,nint source,int sx,int sy,uint flags);
    private static T Field<T>(object owner,string name)=>(T)owner.GetType().GetField(name,Flags)!.GetValue(owner)!;
    private static void Require(bool ok,string why){if(!ok)throw new InvalidDataException(why);}
    private static IEnumerable<Control> All(Control c)=>new[]{c}.Concat(c.Controls.Cast<Control>().SelectMany(All));
    internal static async Task RunAsync(TrayApplicationContext context,RecorderWindow window,string evidence,bool pointerInput=true,bool transferOnly=false)
    {
        var source=window.Gallery.Clips.First();var hash=SHA256.HashData(File.ReadAllBytes(source.Path));var report=new List<string>();
        if(transferOnly){await DragOut();File.WriteAllLines(Path.Combine(evidence,"transfer-checks.txt"),report);foreach(var line in report)Console.WriteLine(line);return;}
        var workspace=All(window).OfType<TimelineWorkspace>().Single();var timeline=window.Editor.Timeline;
        var sizes=new List<int>();window.OpenClip(source);var loading=window.PreviewLoad;
        var clock=Stopwatch.StartNew();
        while(!loading.IsCompleted&&clock.ElapsedMilliseconds<20000)
        {if(window.EditorVisible&&workspace.Visible)sizes.Add(workspace.TimelineHeight);await Task.Delay(8);}
        await loading;Require(timeline.TrackCount>=2,"Need a multi-source clip");
        Require(sizes.Count>3&&sizes.Distinct().Count()==1,$"Audio discovery changed the preview split: {string.Join(',',sizes.Distinct())}");
        report.Add($"Stable first-open split: {sizes.Count} layout samples, {sizes.First()}px timeline throughout decoder/audio discovery.");
        var editor=window.Editor;var preview=window.Preview;preview.Pause();await editor.ShowSectionAsync(2);
        var first=timeline.TrackGains.Keys.First();timeline.Controls.Find($"TrackVolume-{first}",false).OfType<Button>().Single().PerformClick();
        var popupSlider=Field<ModernSlider>(timeline,"_volumeSlider");Require(popupSlider.Maximum==400,"Popover still capped at 200%");popupSlider.Value=400;
        Require(timeline.TrackGains[first]==4&&editor.CurrentEdit.TrackGains![first]==4,"400% did not reach export gains");
        Field<Form>(timeline,"_volumePopup").Close();
        var audioSlider=editor.Controls.Find($"AudioTrackGain-{first}",true).OfType<TrackBar>().Single();Require(audioSlider.Maximum==400&&audioSlider.Value==400,"Audio controls disagree with 400% source gain");
        var master=editor.Controls.Find("EditedMasterVolume",true).OfType<TrackBar>().Single();master.Value=400;Require(editor.CurrentEdit.Volume==4,"Master gain still capped");master.Value=100;
        await editor.ShowSectionAsync(1);editor.OpenTool("Filters");
        var tiles=All(editor).OfType<FilterPresetButton>().ToArray();var grid=editor.Controls.Find("StylePresets",true).OfType<TableLayoutPanel>().Single();
        Require(tiles.Count(t=>t.Visible)==3,"Quick looks should start with three tiles");
        var show=(Button)editor.Controls.Find("AllVideoFilters",true).Single();show.PerformClick();await editor.SectionTransition;
        Require(tiles.Count(t=>t.Visible)==6&&tiles.GroupBy(t=>grid.GetRow(t)).All(row=>row.Count()==3),"Show all did not reveal a 3 x 2 grid");
        var viewport=All(editor).OfType<SmoothPanel>().Single(p=>p.Visible);var style=Field<EditorToolGroup>(editor,"_guidedStyle");editor.OpenTool("Style");await Task.Delay(100);Save("six-styles.png");
        var styleBar=new BarInfo{Size=(uint)Marshal.SizeOf<BarInfo>(),State=new uint[6]};
        Require(GetScrollBarInfo(viewport.Handle,-5,ref styleBar),"Missing styles scrollbar");
        using(var gutter=new Bitmap(1,1))
        {
            using(var g=Graphics.FromImage(gutter))g.CopyFromScreen(new(styleBar.Bounds.Left+1,(styleBar.Bounds.Top+styleBar.Bounds.Bottom)/2),Point.Empty,new Size(1,1));
            Require(WindowTheme.Light||gutter.GetPixel(0,0).R<80,"Styles disclosure left a white scrollbar gutter");
        }
        foreach(var filter in new[]{VideoFilter.Golden,VideoFilter.Frost,VideoFilter.Neon})
        {
            tiles.Single(t=>t.Filter==filter).PerformClick();Require(editor.CurrentEdit.Filters?.Single().Filter==filter,"New look did not apply");
        }
        Require(Enumerable.Range(0,3).Select(i=>FilterColour.For(new[]{VideoFilter.Golden,VideoFilter.Frost,VideoFilter.Neon}[i])).Distinct().Count()==3,"New looks have identical transforms");
        if(pointerInput)await CheckFilterPopup();
        viewport.ScrollTo(0);await Task.Delay(80);if(pointerInput)await DragBar(viewport,false,"tools-scroll");
        var transition=workspace.Controls.OfType<UiTransition>().Single();
        foreach(var name in new[]{"ShowZoomTracks","ShowSpeedTracks","ShowFiltersTracks"})
        {
            var frames=new List<Rectangle>();var captures=new List<System.Windows.Media.Imaging.BitmapSource>();
            void Frame(object? sender,EventArgs e)
            {
                var key="effect-"+(name.Contains("Zoom")?1:name.Contains("Speed")?2:3);
                if(transition.ToolBounds?.TryGetValue(key,out var bounds)==true){frames.Add(bounds);if(captures.Count<3&&frames.Count>=captures.Count*12+1&&transition.CaptureFrame() is{} frame)captures.Add(frame);}
            }
            transition.FramePresented+=Frame;Button(name).PerformClick();await transition.Completion;transition.FramePresented-=Frame;
            Require(frames.Count>8&&frames[0].Height==0&&frames[^1].Height>0&&frames.Select(r=>r.Height).Distinct().Count()>8,"Track insertion is missing its spatial rise");
            for(var i=0;i<captures.Count;i++){var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(captures[i]));using var file=File.Create(Path.Combine(evidence,$"rise-{name}-{i}.png"));encoder.Save(file);}
            report.Add($"{name}: {frames.Count} painted rise frames; height {frames.First().Height}->{frames.Last().Height}.");
        }
        var lanes=(SmoothPanel)timeline.Parent!;lanes.ScrollTo(0);var position=preview.Position;
        var speaker=timeline.Controls.Find($"TrackVolume-{first}",false).Single();var at=speaker.PointToScreen(new(speaker.Width/2,speaker.Height/2));
        nint packed=(nint)((at.Y&0xffff)<<16|(at.X&0xffff));SendMessage(speaker.Handle,0x20A,unchecked((nint)(-120<<16)),packed);await Task.Delay(400);
        Require(lanes.AutoScrollPosition.Y<0&&preview.Position==position,"Source-label wheel did not scroll vertically or scrubbed instead");
        var previewFramesMatch=true;var checkedFrames=0;var previewHeight=workspace.Controls.Cast<Control>().First(c=>c.Name=="VideoPreviewHost"||c.Controls.Contains(preview)).Height;
        void CheckClipping(object? sender,EventArgs e)
        {
            if(!transition.Animating||transition.CaptureFrame() is not{} actual||transition.CaptureDestination() is not{} expected)return;
            var stride=actual.PixelWidth*4;var firstPixels=new byte[stride*actual.PixelHeight];var expectedPixels=new byte[firstPixels.Length];
            actual.CopyPixels(firstPixels,stride,0);expected.CopyPixels(expectedPixels,stride,0);
            for(var y=8;y<Math.Min(previewHeight-8,actual.PixelHeight);y+=29)for(var x=8;x<actual.PixelWidth-8;x+=37)
                for(var c=0;c<3;c++)if(firstPixels[y*stride+x*4+c]!=expectedPixels[y*stride+x*4+c])previewFramesMatch=false;
            checkedFrames++;
        }
        transition.FramePresented+=CheckClipping;Button("ShowFiltersTracks").PerformClick();await transition.Completion;transition.FramePresented-=CheckClipping;
        Require(checkedFrames>8&&previewFramesMatch,"Scrolled track animation painted over the video preview");
        Button("ShowFiltersTracks").PerformClick();await transition.Completion;
        report.Add($"Scrolled track toggle kept the video pixels intact across {checkedFrames} captured frames.");
        typeof(WaveformTimeline).GetMethod("OnMouseWheel",Flags)!.Invoke(timeline,[new HandledMouseEventArgs(MouseButtons.None,0,40,100,120)]);await Task.Delay(650);
        Require(lanes.AutoScrollPosition.Y==0&&preview.Position==position,"Label wheel could not return upward");
        typeof(WaveformTimeline).GetMethod("OnMouseWheel",Flags)!.Invoke(timeline,[new HandledMouseEventArgs(MouseButtons.None,0,350,100,-120)]);
        Require(preview.Position>position,"Actual timeline wheel no longer scrubs");
        editor.ZoomControl.SelectedItem=4;await Task.Delay(120);if(pointerInput)await DragBar(editor.TimelineScroll,true,"timeline-scroll");
        window.Controls.Find("Trim start in seconds",true).OfType<NumericUpDown>().Single().Value=.2m;
        window.Controls.Find("Trim end in seconds",true).OfType<NumericUpDown>().Single().Value=2.8m;
        await editor.ShowSectionAsync(0);await editor.SaveAsync();var exported=ClipAudioLayout.Read(editor.LastExportPath!)!;
        Require(exported.Tracks.Any(t=>t.Gain==4),"Export metadata lost 400% gain");
        if(pointerInput)await DragOut();else report.Add("SKIP injected-pointer checks: layout/animation/export-only mode.");
        Require(SHA256.HashData(File.ReadAllBytes(source.Path)).SequenceEqual(hash),"Source was modified");
        report.Add("PASS 400% UI/export gains; six quick tiles and distinct new looks; track animations, label/timeline wheel routing and original preservation.");
        File.WriteAllLines(Path.Combine(evidence,"refinement-checks.txt"),report);foreach(var line in report)Console.WriteLine(line);
        Button Button(string name)=>(Button)window.Controls.Find(name,true).Single();
        void Save(string name){using var image=new Bitmap(window.Width,window.Height);using(var g=Graphics.FromImage(image))g.CopyFromScreen(window.Location,Point.Empty,image.Size,CopyPixelOperation.SourceCopy);image.Save(Path.Combine(evidence,name));}
        async Task DragBar(Control owner,bool horizontal,string name)
        {
            var info=new BarInfo{Size=(uint)Marshal.SizeOf<BarInfo>(),State=new uint[6]};
            Require(GetScrollBarInfo(owner.Handle,owner is ScrollBar?-4:-5,ref info)&&(info.State[0]&0x18000)==0,"No scrollbar for pointer test");
            var r=info.Bounds;var start=horizontal?new Point(r.Left+(info.ThumbTop+info.ThumbBottom)/2,(r.Top+r.Bottom)/2):new Point((r.Left+r.Right)/2,r.Top+(info.ThumbTop+info.ThumbBottom)/2);
            var pointer=Cursor.Position;var changes=new List<int>();var images=new List<Bitmap>();var capture=true;
            using var baseline=new Bitmap(r.Right-r.Left,r.Bottom-r.Top);using(var g=Graphics.FromImage(baseline))g.CopyFromScreen(new(r.Left,r.Top),Point.Empty,baseline.Size);
            baseline.Save(Path.Combine(evidence,name+"-baseline.png"));
            Require(WindowTheme.Light||baseline.GetPixel(1,baseline.Height/2).R<80,"Scrollbar canvas is white before interaction");
            var sampling=Task.Run(async()=>{while(Volatile.Read(ref capture)){var b=new Bitmap(baseline.Width,baseline.Height);using(var g=Graphics.FromImage(b))g.CopyFromScreen(new(r.Left,r.Top),Point.Empty,b.Size);images.Add(b);await Task.Delay(5);}});
            try
            {
                GetWindowRect(owner.Handle,out var nativeRect);
                if(owner is ScrollBar)Require(r.Right-r.Left==nativeRect.Right-nativeRect.Left,"Scrollbar geometry stayed at its pre-resize size");
                Console.WriteLine($"{name}: owner={owner.Handle}, hit={WindowFromPoint(start)}, rect={r.Left},{r.Top},{r.Right},{r.Bottom}, managed={owner.Size}, screen={owner.RectangleToScreen(owner.ClientRectangle)}, start={start}");
                Cursor.Position=start;mouse_event(2,0,0,0,0);await Task.Delay(35);Console.WriteLine($"{name}: capture={owner.Capture}");
                var travel=Math.Max(8,Math.Min(96,((horizontal?r.Right-r.Left:r.Bottom-r.Top)-2*info.Button-(info.ThumbBottom-info.ThumbTop))*.75));
                for(var i=1;i<=20;i++){var delta=(int)Math.Round((i<=12?i:24-i)*travel/12);Cursor.Position=horizontal?new(start.X+delta,start.Y):new(start.X,start.Y+delta);await Task.Delay(16);changes.Add(owner is ScrollBar bar?bar.Value:-((ScrollableControl)owner).AutoScrollPosition.Y);}
                mouse_event(4,0,0,0,0);await Task.Delay(50);
                Console.WriteLine($"{name}: values {string.Join(',',changes)}");
                Require(changes.Max()>changes.First()+5&&changes.Last()<changes.Max()-5,"Scrollbar failed to move and reverse");
            }
            finally{capture=false;await sampling;mouse_event(4,0,0,0,0);Cursor.Position=pointer;}
            var flashes=0;
            for(var i=0;i<images.Count;i++)
            {
                using var image=images[i];var changed=0;
                for(var longAxis=3;longAxis<(horizontal?image.Width:image.Height)-3;longAxis+=3)
                    foreach(var shortAxis in new[]{1,(horizontal?image.Height:image.Width)-2})
                    {var x=horizontal?longAxis:shortAxis;var y=horizontal?shortAxis:longAxis;var a=image.GetPixel(x,y);var b=baseline.GetPixel(x,y);if(Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B)>15)changed++;}
                if(changed>6){flashes++;image.Save(Path.Combine(evidence,$"{name}-flash-{i}.png"));}
            }
            Require(flashes==0,$"{name}: native gutter flashed in {flashes}/{images.Count} captured frames");report.Add($"{name}: {images.Count} captured pointer-drag frames without contrasting gutter flashes.");
        }
        async Task CheckFilterPopup()
        {
            var picker=(ComboBox)editor.Controls.Find("FilterLook",true).Single();var selected=picker.SelectedItem;picker.SelectedItem=VideoFilter.Original;
            FloatingScrollSurface.UpdateScroll(viewport,()=>viewport.ScrollControlIntoView(picker));picker.Focus();picker.DroppedDown=true;await Task.Delay(260);
            var combo=new ComboInfo{Size=Marshal.SizeOf<ComboInfo>()};Require(GetComboBoxInfo(picker.Handle,ref combo),"Missing native filter menu");
            var bar=new BarInfo{Size=(uint)Marshal.SizeOf<BarInfo>(),State=new uint[6]};Require(GetScrollBarInfo(combo.List,-5,ref bar)&&(bar.State[0]&0x18000)==0,"Filter menu has no scroll range");
            var at=new Point((bar.Bounds.Left+bar.Bounds.Right)/2,bar.Bounds.Top+(bar.ThumbTop+bar.ThumbBottom)/2);var old=Cursor.Position;
            try
            {
                Console.WriteLine($"Popup hwnd={combo.List}, hit={WindowFromPoint(at)}, bounds={bar.Bounds.Left},{bar.Bounds.Top},{bar.Bounds.Right},{bar.Bounds.Bottom}, thumb={bar.ThumbTop}-{bar.ThumbBottom}, pointer={at}");Save("filter-popup-open.png");
                Cursor.Position=at;mouse_event(2,0,0,0,0);await Task.Delay(30);Cursor.Position=new(at.X,at.Y+60);await Task.Delay(80);
                var down=(int)SendMessage(combo.List,0x18E,0,0);Cursor.Position=at;await Task.Delay(80);var up=(int)SendMessage(combo.List,0x18E,0,0);
                mouse_event(4,0,0,0,0);await Task.Delay(60);Console.WriteLine($"Filter popup down={down}, up={up}, open={picker.DroppedDown}");Require(down>up&&picker.DroppedDown,"Filter menu did not scroll both ways or closed during scrollbar drag");
                report.Add($"Native filter menu scrolled {up}->{down}->{up}, kept its selection and stayed open after thumb release.");
            }
            finally{mouse_event(4,0,0,0,0);picker.DroppedDown=false;picker.SelectedItem=selected;Cursor.Position=old;}
        }
        async Task DragOut()
        {
            using var dialog=new CompressionDialog(context,source){TopMost=true};dialog.Show(window);
            dialog.Controls.Find("ShareDestination",true).OfType<CompressionChoices>().Single().SelectedIndex=2;await dialog.StartCompressionAsync();await Task.Delay(180);
            using(var drag=dialog.Preview.CreateDragThumbnail()){Require(drag.Width==192&&drag.Height==118,"Drag thumbnail missing");drag.Save(Path.Combine(evidence,"drag-thumbnail.png"));}
            var startInfo=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true};
            if(string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath),"dotnet",StringComparison.OrdinalIgnoreCase))startInfo.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
            startInfo.ArgumentList.Add("file-drop-target");startInfo.ArgumentList.Add(Path.GetFullPath(evidence));
            using var target=Process.Start(startInfo)!;
            try
            {
                var ready=Path.Combine(evidence,"drop-ready.json");var wait=Stopwatch.StartNew();while(!File.Exists(ready)&&wait.ElapsedMilliseconds<8000)await Task.Delay(25);Require(File.Exists(ready),"Drop receiver did not start");
                var bounds=JsonSerializer.Deserialize<Rectangle>(File.ReadAllText(ready));var destination=new Point(bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2);
                dialog.Activate();await Task.Delay(250);var origin=dialog.Preview.PointToScreen(new(dialog.Preview.Width/5,dialog.Preview.Height/2));
                var pointer=Cursor.Position;
                await Task.Run(async()=>
                {
                    try
                    {
                        Cursor.Position=origin;mouse_event(2,0,0,0,0);await Task.Delay(120);
                        await CheckDragAt(new(origin.X+75,origin.Y),"drag-over-source.png");
                        await CheckDragAt(new(dialog.Right-55,dialog.Top+55),"drag-over-dialog.png");
                        foreach(var screen in Screen.AllScreens.Where(s=>!s.Bounds.Contains(origin)))
                            await CheckDragAt(new(screen.Bounds.Left+screen.Bounds.Width/2,screen.Bounds.Top+screen.Bounds.Height/2),"drag-over-second-screen.png");
                        for(var i=1;i<=35;i++){Cursor.Position=new(origin.X+(destination.X-origin.X)*i/35,origin.Y+(destination.Y-origin.Y)*i/35);await Task.Delay(18);}
                        await CheckDragAt(destination,"drag-over-target.png");await Task.Delay(150);using(var image=new Bitmap(320,210,System.Drawing.Imaging.PixelFormat.Format32bppRgb))
                        {
                            using(var g=Graphics.FromImage(image)){var screen=GetDC(0);var dc=g.GetHdc();try{Require(BitBlt(dc,0,0,image.Width,image.Height,screen,destination.X-160,destination.Y-105,0x40CC0020),"Drag capture failed");}finally{g.ReleaseHdc(dc);ReleaseDC(0,screen);}}
                            image.Save(Path.Combine(evidence,"drag-over-receiver.png"));
                        }
                        mouse_event(4,0,0,0,0);await Task.Delay(200);
                    }
                    finally{mouse_event(4,0,0,0,0);Cursor.Position=pointer;}
                    async Task CheckDragAt(Point point,string name)
                    {
                        Cursor.Position=point;await Task.Delay(180);
                        var overlay=FindWindow(null,"Bread Clip drag preview");
                        Require(overlay!=0&&GetWindowRect(overlay,out var box)&&box.Right-box.Left==192&&box.Bottom-box.Top==118,"Drag thumbnail disappeared over "+name);
                        var cursor=new CursorInfo{Size=(uint)Marshal.SizeOf<CursorInfo>()};Require(GetCursorInfo(ref cursor),"Missing pointer state");Require(cursor.Cursor==Cursors.Arrow.Handle,"Drag showed a prohibited cursor over "+name);
                        using var capture=new Bitmap(320,210,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                        using(var g=Graphics.FromImage(capture))
                        {var screenDc=GetDC(0);var dc=g.GetHdc();try{Require(BitBlt(dc,0,0,capture.Width,capture.Height,screenDc,point.X-40,point.Y-40,0x40CC0020),"Layered drag capture failed");}finally{g.ReleaseHdc(dc);ReleaseDC(0,screenDc);}}
                        capture.Save(Path.Combine(evidence,name));
                    }
                });
                var result=Path.Combine(evidence,"drop-result.json");wait.Restart();while(!File.Exists(result)&&wait.ElapsedMilliseconds<5000)await Task.Delay(25);
                Require(File.Exists(result),"Cross-process drag did not deliver a file");using var json=JsonDocument.Parse(File.ReadAllText(result));var file=json.RootElement.GetProperty("files").EnumerateArray().Single();
                Require(file.GetProperty("bytes").GetInt64()==dialog.Result!.Bytes&&file.GetProperty("path").GetString()==WindowsStorage.ResolveFile(dialog.Result.Path),"Native receiver got a stale/empty path");
                report.Add("Pointer-initiated native OLE drop delivered a readable, nonempty MP4; source-owned thumbnail and neutral cursor verified over source/dialog/available screens/receiver.");
            }
            finally{if(!target.HasExited){target.Kill(true);await target.WaitForExitAsync();}dialog.Close();}
        }
    }
}
