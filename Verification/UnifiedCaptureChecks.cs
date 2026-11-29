using System.Diagnostics;
using System.Reflection;
using InstantReplay.Tray;

internal static class UnifiedCaptureChecks
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(nint window,uint affinity);
    private const BindingFlags Fields=BindingFlags.Instance|BindingFlags.NonPublic;
    private static void Check(bool value,string message){if(!value)throw new InvalidDataException(message);}
    private static async Task Until(Func<bool> condition)
    {
        var elapsed=Stopwatch.StartNew();
        while(!condition()){if(elapsed.Elapsed>TimeSpan.FromSeconds(20))throw new TimeoutException("Latest clip did not settle.");await Task.Delay(50);}
    }
    private static async Task CaptureAsync(Control control,string path)
    {
        var excluded=control is CaptureControlsWindow or LatestClipWindow;
        if(excluded)SetWindowDisplayAffinity(control.Handle,0);
        try{await Task.Delay(100);control.Refresh();using var frame=UiTransition.Snapshot(control,includeWindowFrame:control is Form);frame?.Image.Save(path);}
        finally{if(excluded)SetWindowDisplayAffinity(control.Handle,0x11);}
    }
    internal static async Task RunAsync(TrayApplicationContext context,RecorderWindow window,string evidence)
    {
        var screen=Screen.AllScreens.FirstOrDefault(display=>!display.Primary)??Screen.PrimaryScreen!;
        window.ClientSize=new(Math.Min(1500,screen.WorkingArea.Width-50),1000);
        window.Location=new(screen.WorkingArea.Left+20,screen.WorkingArea.Bottom-window.Height-20);
        var transition=(UiTransition)typeof(RecorderWindow).GetField("_transition",Fields)!.GetValue(window)!;
        window.Controls.Find("Sidebar",true).Single().Controls.OfType<Button>().Single(button=>button.Text=="Home").PerformClick();
        await transition.Completion;
        Check(!window.Controls.Find("DashboardRecent",true).Any(),"Latest clip remains on Home.");
        var system=window.Controls.Find("DashboardPerformance",true).Single();
        Check(system.Visible&&system.Height>=248,"Home system widget lost its usable space.");
        var plan=HomeLayoutPlan.Build(context.Appearance.Home,1400,720);
        Check(!plan.Cards.ContainsKey(HomeWidget.Latest)&&plan.Cards[HomeWidget.System].Top==12&&
            plan.Cards[HomeWidget.System].Height==(int)Math.Ceiling(DashboardTile.SummaryHeight*HomeLayoutPlan.DensityForWidth(1400))&&plan.Cards[HomeWidget.Specs].Top==plan.Cards[HomeWidget.Audio].Bottom+8,
            "Home did not reclaim Latest's space or keep Specs separate from System & Storage.");
        foreach(var width in new[]{600,1060,1440})
            Check(!HomeLayoutPlan.Build(context.Appearance.Home,width,720).Cards.ContainsKey(HomeWidget.Latest),"Latest clip returned at another Home width.");
        var dashboard=window.Controls.Find("Dashboard",true).OfType<DashboardView>().Single();
        await dashboard.PrepareVisibleAsync();await Task.Delay(250);
        await CaptureAsync(window,Path.Combine(evidence,"home.png"));
        var source=window.Gallery.Clips.First().Path;
        var first=Path.Combine(context.ClipsDirectory,"Replay-unified-first.mp4");File.Copy(source,first);File.SetLastWriteTime(first,DateTime.Now);
        window.ShowCaptureControls();
        var popout=Application.OpenForms.OfType<CaptureControlsWindow>().Single();
        popout.Location=new(screen.WorkingArea.Left+20,screen.WorkingArea.Bottom-popout.Height-20);
        await Until(()=>popout.Latest.PreviewPath==first);
        await CaptureAsync(popout,Path.Combine(evidence,"combined-loading.png"));
        await Until(()=>(bool)typeof(ClipPreview).GetField("_ready",Fields)!.GetValue(popout.Latest.Preview)!);
        var toolbar=popout.Controls.Find("CaptureToolbar",true).OfType<RecordingToolbar>().Single();
        Check(toolbar.Compact&&popout.CaptureExcluded,"Combined recording window lost live controls or capture exclusion.");
        Check(!popout.Controls.Cast<Control>().SelectMany(Descendants).OfType<CheckBox>().Any(button => button.Text is "Keep on top" or "Sound"),
            "Removed pop-out toggles remain visible.");
        var mute = popout.Controls.Find("MutePreview", true).OfType<Button>().Single();
        var transport = popout.Controls.Find("PreviewTransport", true).Single();
        var beforeMute = Descendants(transport).ToDictionary(control => control, control => control.Bounds);
        mute.PerformClick();
        Check(beforeMute.All(pair => pair.Key.Bounds == pair.Value), "Muting resized or shifted playback controls.");
        mute.PerformClick();
        Check(beforeMute.All(pair => pair.Key.Bounds == pair.Value), "Unmuting resized or shifted playback controls.");
        Check(!popout.Latest.Preview.IsPlaying,"Latest replay autoplays unexpectedly.");
        Check(toolbar.Right<popout.Latest.Parent!.Left&&popout.ClientRectangle.Contains(popout.Latest.Parent.Bounds),"Recording and preview sections overlap or clip.");
        foreach(var field in toolbar.Controls.OfType<RecordingField>())Check(toolbar.SettingsBounds.Contains(field.Bounds),"A compact recording field is clipped.");
        await CaptureAsync(popout,Path.Combine(evidence,"combined-default.png"));
        popout.Controls.Find("VideoFullscreen",true).OfType<Button>().Single().PerformClick();
        Application.OpenForms.OfType<VideoFullscreen>().Single().Close();
        Check(popout.Latest.Preview.FindForm()==popout&&popout.Latest.PreviewPath==first,"Fullscreen failed to restore the combined preview.");
        popout.Size=popout.MinimumSize;await Task.Delay(100);
        foreach(var field in toolbar.Controls.OfType<RecordingField>())Check(toolbar.SettingsBounds.Contains(field.Bounds),"A recording field is clipped at minimum size.");
        for(Control control=popout.Controls.Find("VideoFullscreen",true).Single();control.Parent is{} parent&&control!=popout.Latest.Preview;control=parent)
            Check(parent.ClientRectangle.Contains(control.Bounds),$"Latest playback control {control.Name} {control.Bounds} clips {parent.Name} {parent.ClientRectangle}.");
        await CaptureAsync(popout,Path.Combine(evidence,"combined-minimum.png"));
        window.Hide();Check(popout.Visible,"Combined window hides with the main app.");
        var second=Path.Combine(context.ClipsDirectory,"Replay-unified-second.mp4");File.Copy(source,second);File.SetLastWriteTime(second,DateTime.Now.AddSeconds(1));
        await Until(()=>popout.Latest.PreviewPath==second);
        var export=Path.Combine(context.ClipsDirectory,"Share-unified-newer.mp4");File.Copy(source,export);File.SetLastWriteTime(export,DateTime.Now.AddSeconds(2));
        await popout.Latest.RefreshLatestAsync();Check(popout.Latest.LatestPath==second,"An exported copy displaced the latest recording.");
        await Until(()=>(bool)typeof(ClipPreview).GetField("_ready",Fields)!.GetValue(popout.Latest.Preview)!);
        popout.Latest.Preview.Play();Check(popout.Latest.Preview.IsPlaying,"Latest preview cannot play.");
        var renamed=Path.Combine(context.ClipsDirectory,"Replay-unified-renamed.mp4");
        using(popout.PauseFiles([second])){Check(popout.Latest.PreviewPath is null,"File mutation did not release playback.");File.Move(second,renamed);}
        await Until(()=>popout.Latest.PreviewPath==renamed);
        var folder=Path.GetFullPath(Path.Combine(evidence,"Other clips"));Directory.CreateDirectory(folder);
        Check(await context.ChangeClipsDirectoryAsync(folder),"Isolated clip-folder change failed.");
        await Until(()=>popout.Latest.PreviewPath is null);
        var third=Path.Combine(folder,"Replay-unified-third.mp4");File.Copy(source,third);
        await Until(()=>popout.Latest.PreviewPath==third);
        var edited=false;popout.EditRequested+=clip=>edited=clip.Path==third;
        popout.Controls.Find("LatestClipView",true).Single().Controls.OfType<Control>().SelectMany(control=>control.Controls.Cast<Control>()).OfType<Button>().Single(button=>button.Text=="Edit clip").PerformClick();
        Check(edited,"Latest clip Edit action did not target the current recording.");
        await window.PreviewLoad;await transition.Completion;window.Preview.Pause();
        popout.Close();
        Check(!toolbar.Compact&&toolbar.FindForm()==window,"Closing the combined window failed to restore its live toolbar.");
        window.ShowCaptureControls();
        var reopened=Application.OpenForms.OfType<CaptureControlsWindow>().Single();await Until(()=>reopened.Latest.PreviewPath==third);reopened.Close();
        window.ShowLatestClipWindow();
        var standalone=Application.OpenForms.OfType<LatestClipWindow>().Single();await Until(()=>standalone.PreviewPath==third);
        Check(standalone.CaptureExcluded&&!standalone.Preview.IsPlaying,"Standalone latest-clip compatibility failed.");standalone.Close();
        window.Show();
        File.WriteAllText(Path.Combine(evidence,"unified-capture.txt"),"PASS Home removal/reclaimed space, live toolbar reparent/restore, default/minimum bounds, capture exclusion, hidden-main updates, export filtering, playback, rename release, folder switching, Edit action, reopen and standalone compatibility.");

        static IEnumerable<Control> Descendants(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                yield return child;
                foreach (var descendant in Descendants(child)) yield return descendant;
            }
        }
        Console.WriteLine("PASS unified recording window and latest-clip lifecycle checks.");
    }
}
