using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using InstantReplay.Tray;

internal static class DropdownChecks
{
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Info { public int Size;public Rect Item,Button;public uint State;public nint Combo,Edit,List; }
    [DllImport("user32.dll")] private static extern bool GetComboBoxInfo(nint window,ref Info info);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool GetLayeredWindowAttributes(nint window,out uint colour,out byte alpha,out uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window,out Rect rect);
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window,uint message,nint key,nint data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern nint FindWindow(string? type,string caption);
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        window.Update();await Task.Delay(600);
        var reports=new List<string>();
        async Task Check(ComboBox combo,string name)
        {
            combo.FindForm()!.Activate();combo.Focus();await Task.Delay(80);
            var info=new Info{Size=Marshal.SizeOf<Info>()};
            if(!GetComboBoxInfo(combo.Handle,ref info))throw new InvalidDataException(name+" native list is missing");
            var list=info.List;var animate=UiMotion.Enabled;
            var capture=new Rectangle(combo.PointToScreen(Point.Empty),new Size(Math.Max(340,combo.Width),Math.Min(320,combo.Items.Count*combo.ItemHeight+combo.Height+16)));
            capture.Intersect(Screen.FromControl(combo).Bounds);
            using var started=new ManualResetEventSlim();
            var frames=Task.Run(()=>
            {
                var result=new List<Bitmap>();var opacity=new List<byte>();var positions=new List<int>();var clock=Stopwatch.StartNew();started.Set();
                while(clock.ElapsedMilliseconds<320)
                {var image=new Bitmap(capture.Width,capture.Height);using(var g=Graphics.FromImage(image))g.CopyFromScreen(capture.Location,Point.Empty,capture.Size);result.Add(image);if(IsWindowVisible(list)&&GetLayeredWindowAttributes(list,out _,out var alpha,out _)){opacity.Add(alpha);if(alpha==255&&GetWindowRect(list,out var box))positions.Add(box.Top);}Thread.Sleep(12);}
                return (Images:result,Opacity:opacity,Positions:positions);
            });
            started.Wait();var opening=Stopwatch.StartNew();combo.DroppedDown=true;var openMs=opening.Elapsed.TotalMilliseconds;
            await Task.Delay(350);
            if(!GetComboBoxInfo(combo.Handle,ref info)||!IsWindowVisible(info.List))throw new InvalidDataException(name+" popup did not open");
            var samples=await frames;for(var i=0;i<samples.Images.Count;i++){using var image=samples.Images[i];image.Save(Path.Combine(evidence,$"{name}-{i:00}.png"));}
            if(samples.Opacity.Count==0||samples.Opacity[^1]!=255||samples.Opacity.Zip(samples.Opacity.Skip(1),(a,b)=>b>=a).Any(ok=>!ok)||samples.Positions.Zip(samples.Positions.Skip(1),(a,b)=>b<=a).Any(ok=>!ok))throw new InvalidDataException(name+" popup opacity or settling motion reversed");
            var index=combo.SelectedIndex;SendMessage(combo.Handle,0x100,0x28,0);
            var closingOpacity=new List<double>();var closingTops=new List<int>();
            void SampleClosing(){var surface=FindWindow(null,"Bread Clip popup dismissal");if(surface!=0&&IsWindowVisible(surface)&&GetLayeredWindowAttributes(surface,out _,out var alpha,out _)&&GetWindowRect(surface,out var rect)){closingOpacity.Add(alpha/255d);closingTops.Add(rect.Top);}};
            var closingFrames=Task.Run(()=>
            {
                var images=new List<Bitmap>();var timer=Stopwatch.StartNew();
                while(timer.ElapsedMilliseconds<250){var frame=new Bitmap(capture.Width,capture.Height);using(var g=Graphics.FromImage(frame))g.CopyFromScreen(capture.Location,Point.Empty,capture.Size);images.Add(frame);Thread.Sleep(12);}return images;
            });
            UiFrameClock.Current.Subscribe(SampleClosing);
            try{SendMessage(combo.Handle,0x100,0x0D,0);if(animate&&!IsWindowVisible(list)&&!IsWindowVisible(FindWindow(null,"Bread Clip popup dismissal")))
                {
                    var f=BindingFlags.Instance|BindingFlags.NonPublic;var popup=typeof(ModernComboBox).GetField("_popup",f)!.GetValue(combo)!;var surface=popup.GetType().GetField("_dismiss",f)!.GetValue(popup);
                    throw new InvalidDataException(name+$" closing handoff left a blank frame: prepared={surface is not null}, handle={(surface as NativeWindow)?.Handle}, dropped={combo.DroppedDown}, state={combo.FindForm()?.WindowState}");
                }await Task.Delay(280);}
            finally{UiFrameClock.Current.Unsubscribe(SampleClosing);}
            var dismiss=await closingFrames;for(var i=0;i<dismiss.Count;i++){using var frame=dismiss[i];frame.Save(Path.Combine(evidence,$"{name}-close-{i:00}.png"));}
            if(FindWindow(null,"Bread Clip popup dismissal")!=0||closingOpacity.Zip(closingOpacity.Skip(1),(a,b)=>b<=a+.001).Any(ok=>!ok)||closingTops.Zip(closingTops.Skip(1),(a,b)=>b<=a).Any(ok=>!ok))throw new InvalidDataException(name+" closing snapshot reversed or survived dismissal");
            if(animate&&closingOpacity.Count==0)throw new InvalidDataException(name+" closing transition was not presented");
            if(combo.DroppedDown||IsWindowVisible(info.List))throw new InvalidDataException(name+" Enter did not close its native popup");
            combo.SelectedIndex=index;
            combo.DroppedDown=true;await Task.Delay(180);
            var top=(int)SendMessage(list,0x18E,0,0);var target=Math.Min(combo.Items.Count-1,top+1);var point=new nint(16|((target-top)*combo.ItemHeight+combo.ItemHeight/2)<<16);
            SendMessage(list,0x201,1,point);SendMessage(list,0x202,0,point);await Task.Delay(80);
            if(combo.DroppedDown||combo.SelectedIndex!=target)throw new InvalidDataException(name+" native pointer selection failed");
            combo.SelectedIndex=index;
            for(var i=0;i<4;i++){combo.DroppedDown=true;await Task.Delay(35);SendMessage(combo.Handle,0x100,0x1B,0);await Task.Delay(35);if(combo.DroppedDown||IsWindowVisible(info.List))throw new InvalidDataException(name+" rapid Escape left a popup");}
            combo.DroppedDown=true;await Task.Delay(25);combo.Visible=false;await Task.Delay(30);
            if(combo.DroppedDown||IsWindowVisible(list))throw new InvalidDataException(name+$" hiding its owner left a popup (visible={combo.Visible}, dropped={combo.DroppedDown}, native={IsWindowVisible(list)})");
            combo.Visible=true;
            reports.Add($"{name}: native open call {openMs:F1} ms, {samples.Images.Count} captures; opacity {string.Join(",",samples.Opacity)}; top {string.Join(",",samples.Positions)}; closing alpha {string.Join(",",closingOpacity.Select(v=>v.ToString("F2")))}; top {string.Join(",",closingTops)}; keyboard/pointer commit, rapid reopen/Escape and popup cleanup passed.");
        }
        await Check(window.Controls.Find("QuickQuality",true).OfType<ComboBox>().Single(),"quality");
        window.OpenClip(window.Gallery.Clips.First());await window.PreviewLoad;
        await window.Editor.ShowSectionAsync(0);window.Editor.OpenTool("Sharing presets");
        await Check(window.Controls.Find("SharingPreset",true).OfType<ComboBox>().Single(),"sharing");
        await window.Editor.ShowSectionAsync(1);
        await Check(window.Controls.Find("VideoMagnification",true).OfType<ComboBox>().Single(),"magnify");
        window.ClientSize=new(1060,760);await Task.Delay(100);await UiPolishChecks.CheckEditorButtonsAsync(window);
        File.WriteAllLines(Path.Combine(evidence,"dropdowns.txt"),reports);foreach(var report in reports)Console.WriteLine(report);
        Console.WriteLine("PASS native dropdown opening captures, embedded/editor selectors, keyboard commit, rapid cancellation and compact editor actions");
    }
}
